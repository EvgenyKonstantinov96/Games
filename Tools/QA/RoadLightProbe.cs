using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZombieSurvivalRun
{
    // Minimal observers for renderer state; the cut, swap, scrolling and
    // restoration logic come from the production ZSRBreach implementation.
    sealed class Transform
    {
        public Vector3 position;
        public GameObject gameObject;
    }
    sealed class GameObject
    {
        public Transform transform=new();
        public bool visible;
        public void SetActive(bool value)=>visible=value;
        public T AddComponent<T>() where T:new()=>new T();
    }
    sealed class Shader
    {
        public static Vector4 mask;
        public static int PropertyToID(string key)=>1;
        public bool isSupported=>true;
        public static void SetGlobalVector(int id, Vector4 data)=>mask=data;
    }
    static class Resources { public static T Load<T>(string name) where T:new()=>new T(); }
    static class Object { public static void Destroy(object value){} }
    sealed class Material
    {
        public Material(Shader shader){}
        public string name;
        public object mainTexture;
    }
    enum ShadowCastingMode { Off }
    sealed class MeshRenderer
    {
        public ShadowCastingMode shadowCastingMode;
        public Material sharedMaterial;
    }
    sealed class MeshFilter { public Mesh sharedMesh=ZSRTrackArt.IntactDeck; }
    static partial class ZSRTrackArt { public static readonly Mesh IntactDeck=new(); }
    sealed partial class ZSRRoadChunk
    {
        public Transform transform=new();
        public MeshFilter Deck=new();
    }
    static class ZSRVisuals
    {
        public static readonly Material AsphaltDeluxe=new(null),ConcreteDark=new(null);
        public static Transform Pivot(string name,Transform parent,Vector3 position)=>new() { gameObject=new() };
    }
    // Observe the active range, not the unused part of the preallocated buffer.
    sealed class Mesh
    {
        public Bounds bounds;
        public string name;
        public void MarkDynamic() {}
        List<Vector3> v;
        List<Vector4> uv;
        List<Color> colors;
        int n;
        List<int> triangles;
        List<Vector2> lane;
        public void SetUVs(int channel,List<Vector2> values) => lane=values;
        public void RecalculateNormals() {}
        public void RecalculateTangents() {}
        public void SetTriangles(List<int> list,int submesh)
        {
            Require(list.Count%6==0 && lane.Count==v.Count);
            foreach(int i in list) Require(i>=0 && i<v.Count);
            triangles=list;
        }
        float MissingArea(ZSRFracture shape,float x,float z)
        {
            shape.Cut(this,x,z);
            double area=0;
            for(int i=0;i<triangles.Count;i+=3)
            {
                var a=v[triangles[i]];
                var b=v[triangles[i+1]];
                var c=v[triangles[i+2]];
                float face=Vector3.Cross(b-a,c-a).y*.5f;
                Require(face>=0);
                area+=face;
            }
            for(int i=0;i<v.Count;i++)
            {
                Require(Math.Abs(v[i].x)<=4.851f && Math.Abs(v[i].z)<=23.001f);
                Require(Near(lane[i].y,(23+v[i].z)/23f));
            }
            return (float)(9.7*46-area);
        }
        static void CheckRestoration()
        {
            var opening=new ZSRBreach(new Transform());
            var road=new List<ZSRRoadChunk> { new(), new() };
            for(int i=0;i<200;i++)
            {
                bool split=i%2==0;
                var intact=ZSRTrackArt.IntactDeck;
                road[0].transform.position=Vector3.forward*(split?-6f:10f);
                road[1].transform.position=road[0].transform.position+Vector3.forward*46f;
                Require(!opening.Show(road,2.45f,22f,0f) && road[0].Deck.sharedMesh==intact);
                Require(!opening.Show(road,2.45f,17f,.08f));
                Require(road[0].Deck.sharedMesh!=intact && (road[1].Deck.sharedMesh!=intact)==split);
                Require(opening.Show(road,2.45f,16f,.19f));
                Require(!opening.Show(road,2.45f,5f,1f));
                Require(Near(Shader.mask.x,2.45f) && Shader.mask.z==1f);
                opening.Advance(0f);
                Require(Near(Shader.mask.y,5f));
                if(i%4<2) opening.Reset();
                else
                {
                    opening.Advance(7f);
                    Require(Near(Shader.mask.y,-2f) && road[0].Deck.sharedMesh!=intact);
                    opening.Advance(5.1f);
                }
                Require(Shader.mask==Vector4.zero && road[0].Deck.sharedMesh==intact && road[1].Deck.sharedMesh==intact);
            }
            opening.Dispose();
            Console.WriteLine("DECK RESTORE PASS: 200 single and double cuts, one crumble trigger, mask freeze, restart and post-contact restoration.");
        }
        static void CheckPursuit()
        {
            foreach(int hz in new[]{20,30,60,120})
            foreach(float edge in new[]{-4.3f,4.3f})
            {
                var chase=new ZSRPursuit[3];
                float dt=1f/hz;
                for(int f=0;f<=hz*4;f++)
                {
                    float clock=f*dt;
                    float gap=f>=hz*3?21:f>=hz*2?0:6;
                    float x=edge*Mathf.Cos(clock*3f);
                    var last=Vector3.zero;
                    for(int i=0;i<3;i++)
                    {
                        bool shown=chase[i].Step(i,gap,x,clock,dt,out var p,out float yaw);
                        Require(shown==chase[i].Step(i,30,-x,clock,0,out var paused,out float angle));
                        Require(paused.Equals(p) && angle==yaw && Math.Abs(yaw)<=23);
                        Require(Math.Abs(p.x)<=4.6f && p.z<-.96f);
                        if(f==0) Require(p.z<-5);
                        if(f<hz*3) Require(shown);
                        if(f==hz*4) Require(!shown);
                        if(i>0) Require(Math.Abs(p.x-last.x)>.95f);
                        last=p;
                    }
                }
            }
            Console.WriteLine("PURSUIT PASS: entry from below frame, lateral separation, pause, retreat at 20/30/60/120 Hz.");
        }

        static void CheckRupture()
        {
            var mesh=new Mesh();
            var shape=new ZSRFracture();
            foreach(float x in new[]{-2.45f,2.45f})
            {
                float missing=mesh.MissingArea(shape,x,0);
                Require(missing>6f && missing<9f);
                for(int offset=-200;offset<=200;offset++)
                {
                    float z=23+offset*.01f;
                    float a=mesh.MissingArea(shape,x,z);
                    float b=mesh.MissingArea(shape,x,z-46);
                    Require(Math.Abs(missing-a-b)<.001f);
                }
                shape.Build(x,23);
                shape.Upload(mesh);
                int count=mesh.v.Count, lips=0, detached=0;
                var start=mesh.v.ToArray();
                var previous=mesh.v.ToArray();
                Require(count>900);
                for(int frame=0;frame<=60;frame++)
                {
                    shape.Drop(mesh,frame/60f);
                    Require(mesh.v.Count==count);
                    int slabs=0;
                    for(int i=0;i<count;i++)
                    {
                        if (start[i].y!=0 || mesh.colors[i].g!=0 || mesh.colors[i].b!=0) continue;
                        // Lengths of all top edges, diagonals and one vertical side.
                        for (int j=i;j<i+4;j++)
                        for (int k=j+1;k<i+4;k++)
                            Require(Near((start[j]-start[k]).magnitude,(mesh.v[j]-mesh.v[k]).magnitude));
                        Require(Near((mesh.v[i+4]-mesh.v[i+7]).magnitude,.21f));
                        if(frame==60)
                        {
                            Require(mesh.v[i+2].y<=-.97f && mesh.v[i+3].y<=-.97f);
                            lips+=2;
                            if(mesh.v[i].y < -1.34f && mesh.v[i+1].y < -1.34f) detached++;
                        }
                        slabs++;
                        i+=19;
                    }
                    Require(slabs==32);
                    for(int i=0;i<count;i++)
                    {
                        var p=mesh.v[i];
                        if(start[i].y>0 || start[i].y==-.004f)
                        {
                            Require(p.Equals(start[i]) && Math.Abs(p.x)<2.2f && Math.Abs(p.z)<2.2f);
                            continue;
                        }
                        Require(p.y<=previous[i].y+.00001f && p.y>=-2.08f && Math.Abs(p.x)<=1.5f && Math.Abs(p.z)<=2.2f);
                        previous[i]=p;
                    }
                }
                Require(lips==64 && detached==25 && count<=2560);
            }
            Console.WriteLine("RUPTURE PASS: 802 deck seam offsets, positive winding, UV continuity, 32 rigid slabs, 25 detached and 7 caught, 61 phases, monotone descent and bounds.");
        }
        static void CheckBurns()
        {
            var mesh=new Mesh();
            var batch=new ZSRRoadBatch();
            batch.Begin();batch.Link(Vector3.zero,Color.white,.3f);batch.Upload(mesh);
            Require(mesh.n==4 && Near(mesh.Center(0).x,-mesh.Center(2).x));
            batch.Begin();batch.Link(Vector3.zero,Color.white,.76f);batch.Upload(mesh);
            Require(mesh.n==0);
            foreach(bool economy in new[]{false,true})
            foreach(int hz in new[]{20,30,60,90,120})
            {
                batch.Reset();
                batch.Blast(new Vector3(1f,2f,10f),4f,.7f);
                batch.Begin();batch.DrawBlasts(economy);batch.Upload(mesh);
                Require(mesh.n==(economy?10:19) && mesh.uv[0].z==4 && mesh.uv[12].z==5);
                for(int i=0;i<hz*3;i++)
                {
                    batch.Advance(1f/hz,3f/hz);
                    batch.Begin();batch.DrawBlasts(economy);batch.Upload(mesh);
                    if(i<hz*2) Require(mesh.n>0 && Near(mesh.Center(0).z,10f-3f*(i+1)/hz));
                    if(i==hz-1)
                    {
                        batch.Advance(0f,0f);
                        batch.Begin();batch.DrawBlasts(economy);batch.Upload(mesh);
                        Require(Near(mesh.Center(0).z,7f));
                    }
                }
                Require(mesh.n==0);
            }
            foreach (int hz in new[]{20,30,60,120})
            {
                bool bounce=false, settled=false;
                float lastX=0f;
                for(int i=0;i<=hz*2;i++)
                {
                    if(!ZSRRoadBatch.Fragment(new Vector3(4,3,-2),i/(float)hz,out var p,out var v))
                    { settled=true;continue; }
                    Require(!settled && p.y>=-.00001f && p.x>=lastX && Near(p.z,-.5f*p.x));
                    if(v.x<4f && v.y>0f) bounce=true;
                    lastX=p.x;
                }
                Require(bounce && settled);
            }
            Console.WriteLine("DEBRIS PASS: one rebound, ground clearance and rest at 20/30/60/120 Hz.");
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<2048;i++)
            {
                batch.Blast(Vector3.forward*10f,4f,.7f);
                batch.Begin();batch.DrawBlasts(false);batch.Upload(mesh);
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            Require(mesh.n==76 && bytes==0);
            batch.Reset();batch.DrawBlasts(false);batch.Upload(mesh);
            Require(mesh.n==0);
            Console.WriteLine("BLAST BATCH PASS: 20-120 Hz, both budgets, scroll, freeze, expiry, reset, four simultaneous burns, 2048 loops 0 B managed.");
        }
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
                Require(uv[i].z >= 0 && uv[i].z <= 5 && uv[i].w >= 0 && uv[i].w <= 1);
                Require(Math.Abs(v[i].x) < 9 && v[i].z > -9 && v[i].z < 35);
            }
        }
        static void Require(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) { if (!ok) throw new Exception($"Contact/light batch invariant failed at line {line}"); }
        static bool Near(float a, float b) => Math.Abs(a - b) < .0001f;
        Vector3 Center(int index) => (v[index*4] + v[index*4+2]) * .5f;

        static void Main()
        {
            CheckRupture();
            CheckPursuit();
            CheckRestoration();
            CheckBurns();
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
