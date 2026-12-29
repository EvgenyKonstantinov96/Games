using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZombieSurvivalRun
{
    // Observe the active range, not the unused part of the preallocated buffer.
    sealed class Mesh
    {
        public Bounds bounds;
        List<Vector3> v;
        List<Vector4> uv;
        List<Color> colors;
        int n;
        public void Clear() => n = 0;
        public void SetVertices(List<Vector3> points) => v = points;
        public void SetColors(List<Color> values) => colors = values;
        public void SetUVs(int channel, List<Vector4> values) => uv = values;
        public void SetTriangles(int[] indices, int start, int count, int submesh, bool recalculate)
        {
            Require(start == 0 && submesh == 0 && !recalculate && count % 6 == 0);
            n = count / 6;
            Require(n <= 128 && v.Count == n * 4 && uv.Count == v.Count && colors.Count == v.Count);
            for (int i = 0; i < count; ++i) Require(indices[i] / 4 == i / 6);
            for (int i = 0; i < v.Count; ++i)
            {
                Require(colors[i].a > 0 && colors[i].a <= 1);
                Require(uv[i].z >= 0 && uv[i].z <= 3 && uv[i].w >= 0 && uv[i].w <= 1);
                Require(Math.Abs(v[i].x) < 9 && v[i].z > -9 && v[i].z < 35);
            }
        }
        static void Require(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) { if (!ok) throw new Exception($"Contact/light batch invariant failed at line {line}"); }
        static bool Near(float a, float b) => Math.Abs(a - b) < .0001f;
        Vector3 Center(int index) => (v[index*4] + v[index*4+2]) * .5f;

        static void Main()
        {
            var batch = new ZSRRoadBatch();
            var mesh = new Mesh();
            Vector3 foot = new Vector3(.31f, .09f, .17f);
            int samples = 0;
            batch.Begin();
            batch.Surge(.5f,0f);
            batch.Upload(mesh);
            Require(mesh.n==0);
            batch.Advance(.05f,.52f);
            batch.Begin();
            batch.Surge(.5f,1f);
            batch.Upload(mesh);
            Require(mesh.n==6);
            float mark=mesh.Center(1).z;
            for(int i=0;i<6;i++) Require(Near(Math.Abs(mesh.Center(i).x-.5f),1.04f));
            batch.Advance(.05f,.61f);
            batch.Begin();
            batch.Surge(.5f,1f);
            batch.Upload(mesh);
            Require(Near(mesh.Center(1).z,mark-.61f));
            batch.Reset();
            batch.DrawSteps(Color.white);
            batch.Surge(.5f,1f);
            batch.Upload(mesh);
            Require(mesh.n==5);
            Console.WriteLine("SURGE LIGHT PASS: symmetric, clear centre, pavement travel, inactive and reset.");
            foreach (float size in new[]{.7f, 1f, 2.6f})
            foreach (bool palms in new[]{false,true})
            {
                batch.Begin();
                batch.ContactPair(foot*size, Vector3.up*size, 1f, size, palms);
                batch.Upload(mesh);
                Require(mesh.n==1 && Near(mesh.Center(0).x,foot.x*size));
                float solid=mesh.colors[0].a;
                float depth=mesh.v[1].z-mesh.v[0].z;
                Require(Near(depth,.36f*size*(palms?1.12f:1.65f)));
                batch.Begin();
                batch.ContactPair(Vector3.up*(.26f*size),foot*size,7f,size,palms);
                batch.ContactPair(foot,foot,10f,size,palms);
                batch.ContactPair(foot,foot,-4f,size,palms);
                batch.Upload(mesh);
                Require(mesh.n==2 && mesh.colors[0].a<mesh.colors[4].a && mesh.colors[4].a<solid);
            }
            batch.Begin();
            for(int i=0;i<127;i++) batch.Boot(foot);
            Require(!batch.RoomForContacts);
            batch.ContactPair(foot,foot,0,1f,false);
            batch.Upload(mesh);
            Require(mesh.n==127);
            Console.WriteLine("CONTACT SHADOW PASS: grounded, lifted, distance fade, feet and palms at three scales, pair capacity guard.");
            foreach (int hz in new[] { 20, 30, 60, 90, 120 })
            {
                batch.Reset();
                batch.Strike(foot);
                float elapsed = 0, distance = 0;
                for (int i = 0; i < hz / 2; ++i)
                {
                    batch.Begin();
                    batch.DrawSteps(Color.white);
                    batch.Upload(mesh);
                    Require(mesh.n == (elapsed < .33999f ? 1 : 0));
                    if (mesh.n == 1)
                    {
                        Require(Near(mesh.Center(0).z, foot.z - distance) && Near(mesh.Center(0).x, foot.x));
                        Require(mesh.uv[0].z == 1 && Near(mesh.uv[0].w, elapsed/.34f));
                    }
                    float dt = i == 2 ? 0f : 1f/hz;
                    float travel = dt * (i % 3 == 0 ? 5 : 14);
                    batch.Advance(dt, travel);
                    elapsed += dt;
                    distance += travel;
                    samples++;
                }
            }
            batch.Strike(foot);
            batch.Reset();
            batch.DrawSteps(Color.white);
            batch.Boot(Vector3.up);
            batch.Infected(Vector3.forward*31, .37f, false);
            batch.Pylons(Vector3.zero, Color.white);
            batch.Upload(mesh);
            Require(mesh.n == 0);
            batch.Infected(foot, .37f, false);
            batch.Infected(foot + Vector3.up * .71f, .37f, false);
            batch.Upload(mesh);
            Require(mesh.n == 2 && mesh.colors[4].a < mesh.colors[0].a && mesh.v[4].x < mesh.v[0].x);
            Require(Near(mesh.Center(0).y, mesh.Center(1).y));
            batch.Begin();
            batch.Runner(Vector3.zero);
            batch.Boot(foot);
            batch.Boot(foot + Vector3.up);
            batch.Discharge(foot, Color.white, .7f);
            batch.Pickup(foot, Color.white, .5f);
            batch.Upload(mesh);
            Require(mesh.n == 7 && Near(mesh.Center(3).y, foot.y) && mesh.uv[20].z == 1 && Near(mesh.uv[20].w, .5f));
            for (int i = 0; i < 5; i++) batch.Strike(foot);
            void Crowd()
            {
                batch.Begin();
                batch.Runner(foot);
                batch.Boot(foot);
                for (int i = 0; i < 44; ++i)
                    batch.Infected(Vector3.forward*(i*.45f), i == 0 ? 1.12f : .47f, i % 4 == 0);
                for (int kind = 0; kind < 4; ++kind)
                    batch.Hazard(Vector3.forward * (kind*5+2), Vector3.right, Vector3.forward, kind, 2.5f);
                batch.Pylons(Vector3.forward * 10, Color.white);
                batch.Rail(19);
                batch.DrawSteps(Color.white);
                batch.Surge(0f,1f);
                for (int i=0;i<4;i++) batch.ContactPair(foot,foot,2f+i,1f,i==0);
                batch.Upload(mesh);
            }
            Crowd();
            int quads = mesh.n;
            Require(quads >= 68 && quads < 90);
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2048; ++i) Crowd();
            long allocations = GC.GetAllocatedBytesForCurrentThread() - start;
            Require(allocations == 0);
            for (int i = 0; i < 200; ++i) batch.Runner(foot);
            batch.Upload(mesh);
            Require(mesh.n == 128);
            Console.WriteLine($"ROAD LIGHT PASS: {samples} samples at 20–120 Hz including freeze, mixed travel, expiry and reset. " +
                $"Boot height, leaper, muzzle, gate, pickup and 4 hazards. {quads} quads with 44 infected, 128 cap. " +
                $"2048 managed replays after warm-up: {allocations} B allocated. Native mesh upload excluded.");
        }
    }
}
