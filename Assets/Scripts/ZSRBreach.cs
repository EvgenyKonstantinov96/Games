using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZombieSurvivalRun
{
    // One opening can straddle two 46 m modules. Cut their top faces once in
    // local space and let the existing street motion carry both sides along.
    internal sealed class ZSRBreach
    {
        readonly GameObject root;
        readonly Mesh surface;
        readonly Mesh[] cut = new Mesh[2];
        readonly MeshFilter[] decks = new MeshFilter[2];
        readonly ZSRFracture geometry = new();
        readonly Material strata;
        static readonly int Rupture = Shader.PropertyToID("_ZSRRupture");
        float lastOpening;
        bool active;

        internal ZSRBreach(Transform parent)
        {
            root = ZSRVisuals.Pivot("Sheared bridge deck",parent,Vector3.zero).gameObject;
            surface = new Mesh { name = "Falling asphalt and rebar" };
            surface.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = surface;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var shader = Resources.Load<Shader>("ProductionArt/ZSRRupture");
            if (shader != null && shader.isSupported)
            {
                strata = new Material(shader) { name = "Broken aggregate", mainTexture = ZSRVisuals.AsphaltDeluxe.mainTexture };
                renderer.sharedMaterial = strata;
            }
            else renderer.sharedMaterial = ZSRVisuals.ConcreteDark;
            for (int i=0;i<cut.Length;i++) cut[i] = new Mesh { name = "Fractured road" };
            root.SetActive(false);
        }

        internal bool Show(List<ZSRRoadChunk> road, float x, float z, float opening)
        {
            if (z > 20f) return false;
            if (!active)
            {
                int n=0;
                foreach (var chunk in road)
                {
                    float local = z - chunk.transform.position.z;
                    if (n==decks.Length) break;
                    if (Mathf.Abs(local) >= ZSRRoadChunk.Length*.5f + ZSRFracture.HalfLength) continue;
                    if (n==0) geometry.Build(x,local);
                    geometry.Cut(cut[n],x,local);
                    decks[n] = chunk.Deck;
                    decks[n].sharedMesh = cut[n];
                    n++;
                }
                if(n==0) return false;
                geometry.Upload(surface);
                lastOpening = 0;
                root.SetActive(true);
                active = true;
            }
            root.transform.position = new Vector3(x,-.025f,z);
            MaskReflections(opening);
            bool crack = lastOpening < .18f && opening >= .18f;
            if (opening != lastOpening)
            {
                geometry.Drop(surface,opening);
                lastOpening=opening;
            }
            return crack;
        }

        // The wet highlights and raised reflectors share a separate mesh.
        // Fade only the patch of road that is falling through it.
        void MaskReflections(float opening)
        {
            var p=root.transform.position;
            Shader.SetGlobalVector(Rupture,new Vector4(p.x,p.z,Mathf.Clamp01(opening*6f),0f));
        }

        internal void Advance(float travel)
        {
            if (!active) return;
            root.transform.position += Vector3.back * travel;
            if (root.transform.position.z < -7f) Reset();
            else if(root.transform.position.z<=0f) MaskReflections(lastOpening);
        }

        internal void Reset()
        {
            if (!active) return;
            for (int i=0;i<decks.Length;i++)
            {
                if (decks[i]!=null) decks[i].sharedMesh=ZSRTrackArt.IntactDeck;
                decks[i]=null;
            }
            Shader.SetGlobalVector(Rupture,Vector4.zero);
            root.SetActive(false);
            active=false;
        }

        internal void Dispose()
        {
            Reset();
            foreach(var mesh in cut) Object.Destroy(mesh);
            Object.Destroy(surface);
            if(strata!=null) Object.Destroy(strata);
        }
    }

    // Shared contour for the hole, the slab tops and the exposed inner wall.
    // Red = ambient light, green = exposed aggregate, blue = rusty steel.
    internal sealed class ZSRFracture
    {
        internal const float HalfLength=1.88f;
        const float HalfWidth=1.25f, HalfDeck=4.85f, HalfChunk=23f, Period=23f;
        const int Rows=16;
        const float Step=2f*HalfLength/Rows;
        readonly List<Vector3> pos=new(2048);
        readonly List<Vector2> uv=new(2048);
        readonly List<Color> tint=new(2048);
        readonly List<int> indices=new(3072);
        readonly List<Vector3> pavement=new(160);
        readonly List<Vector2> lane=new(160);
        readonly List<int> faces=new(240);
        float crossingX, centerZ;
        // Four top vertices plus four closed sides per slab. The wall,
        // exposed steel and floor stay fixed while the deck breaks away.
        const int SlabSize = 20;
        struct Slab
        {
            public int first;
            public float pivot, delay, angle, sink;
        }
        readonly Slab[] slabs = new Slab[Rows * 2];

        static float Rough(int k) => ((k*137+59)*(k*53+7)%251)/251f;
        static float Edge(int i,int side)
        {
            float taper=Mathf.Clamp01((Mathf.Abs(i-8)-5)*.33333f);
            float chip=Rough(i+(side<0?5:33));
            return side * (i==8 ? HalfWidth : HalfWidth-.27f*chip-.68f*taper*taper);
        }

        // Two banks share the same wandering seam, even across a chunk join.
        static Vector3 Seam(int i)
        {
            if(i==0 || i==Rows) return Point(0,i);
            var p=Point((Rough(i+70)-.5f)*.63f,i);
            p.z+=(Rough(i+135)-.5f)*.175f;
            return p;
        }

        static Vector2 UV(float x,float z) => new(.5f+x/(2f*HalfDeck),(z+HalfChunk)/Period);
        static Vector3 Point(float x, int row, float height=0f) => new(x,height,row*Step-HalfLength);

        internal void Cut(Mesh mesh,float x,float local)
        {
            pavement.Clear();lane.Clear();faces.Clear();
            Band(-HalfChunk,local-HalfLength,-HalfDeck,HalfDeck,-HalfDeck,HalfDeck);
            for (int i=0;i<Rows;i++)
            {
                float a=local+i*Step-HalfLength, b=local+(i+1)*Step-HalfLength;
                Band(a,b,-HalfDeck,x+Edge(i,-1),-HalfDeck,x+Edge(i+1,-1));
                Band(a,b,x+Edge(i,1),HalfDeck,x+Edge(i+1,1),HalfDeck);
            }
            Band(local+HalfLength,HalfChunk,-HalfDeck,HalfDeck,-HalfDeck,HalfDeck);
            for(int side=-1;side<=1;side+=2)
            {
                float edge=side*HalfDeck;
                float low=side<0?-.45f:0, high=side<0?0:-.45f;
                LaneFace(new Vector3(edge,low,-HalfChunk),new Vector3(edge,low,HalfChunk),
                    new Vector3(edge,high,HalfChunk),new Vector3(edge,high,-HalfChunk));
            }
            mesh.Clear();
            mesh.SetVertices(pavement); mesh.SetUVs(0,lane); mesh.SetTriangles(faces,0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents();
        }

        void Band(float a,float b,float l0,float r0,float l1,float r1)
        {
            float lo=Mathf.Max(a,-HalfChunk), hi=Mathf.Min(b,HalfChunk);
            if (hi<=lo) return;
            float m=(lo-a)/(b-a), n=(hi-a)/(b-a);
            LaneFace(new Vector3(Mathf.Lerp(l0,l1,m),0,lo),new Vector3(Mathf.Lerp(l0,l1,n),0,hi),
                new Vector3(Mathf.Lerp(r0,r1,n),0,hi),new Vector3(Mathf.Lerp(r0,r1,m),0,lo));
        }

        void LaneFace(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            int k=pavement.Count;
            pavement.Add(a);pavement.Add(b);pavement.Add(c);pavement.Add(d);
            for(int i=k;i<k+4;i++)
            {
                var p=pavement[i];
                lane.Add(UV(p.x+p.y*.2f,p.z));
            }
            Face(faces,k);
        }

        static void Face(List<int> list,int k)
        {
            list.Add(k);list.Add(k+1);list.Add(k+2);
            list.Add(k);list.Add(k+2);list.Add(k+3);
        }

        void Vertex(Vector3 p,float light,float aggregate,float rust)
        {
            uv.Add(UV(crossingX+p.x,centerZ+p.z));
            pos.Add(p); tint.Add(new Color(light,aggregate,rust,1));
        }

        // Position-based variation keeps the strata joined at every corner.
        static Vector3 Lip(Vector3 p)
        {
            float chip=.5f+.5f*Mathf.Sin(21f*p.x+35f*p.z);
            return new Vector3(p.x*(.97f-.055f*chip),-.062f-.063f*chip,p.z*.99f);
        }

        void Strip(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float upper,float lower)
        {
            int k=pos.Count;
            Vertex(a,upper,1,0); Vertex(b,upper,1,0);
            Vertex(c,lower,1,0); Vertex(d,lower,1,0);
            Face(indices,k);
        }

        void Wall(Vector3 a,Vector3 b)
        {
            var u=Lip(a);
            var v=Lip(b);
            var c=a+Vector3.down*.29f;
            var d=b+Vector3.down*.29f;
            Strip(a,b,v,u,.98f,.77f);
            Strip(u,v,d,c,.55f,.29f);
            Strip(c,d,b+Vector3.down*1.35f,a+Vector3.down*1.35f,.48f,.035f);
        }

        void Fissure(Vector3 a,Vector3 b,float w,float end)
        {
            Strip(a+Vector3.forward*w,b+Vector3.forward*end,
                  b-Vector3.forward*end,a-Vector3.forward*w,.06f,.025f);
        }

        void Branch(Vector3 a,int side,float r)
        {
            // The deck is 25 mm above the breach origin.
            a.y=.031f;
            float dir=r<.5f?-1:1;
            var fork=a+new Vector3(side*.22f,0,dir*.14f);
            var elbow=fork+new Vector3(side*(.10f+r*.17f),0,-dir*.06f);
            Fissure(a,fork,.034f,.022f);
            Fissure(fork,elbow,.022f,.016f);
            Fissure(elbow,elbow+new Vector3(.31f*side,0,.24f*dir),.016f,.001f);
            Fissure(fork,fork+new Vector3(.12f*side,0,.24f*dir),.014f,.001f);
        }

        void Rod(Vector3 start,Vector3 end)
        {
            var axis=(end-start).normalized;
            var u=Vector3.Cross(axis,Vector3.up).normalized*.016f;
            var v=Vector3.Cross(axis,u);
            for(int j=0;j<4;j++)
            {
                int k=pos.Count;
                float light=j==3?.94f:.46f;
                Vertex(start+u,light,0,1);Vertex(end+u,light,0,1);
                Vertex(end+v,light,0,1);Vertex(start+v,light,0,1);
                Face(indices,k);
                (u,v)=(v,-u);
            }
        }

        internal void Build(float x,float local)
        {
            crossingX=x;centerZ=local;
            pos.Clear();uv.Clear();tint.Clear();indices.Clear();
            // The dark bottom occludes scenery below the bridge.
            int k=pos.Count;
            for(int i=0;i<4;i++)
            {
                var p=Point(i<2?-1.31f:1.31f,i==0||i==3?0:Rows,-1.34f);
                Vertex(p,.02f,1,0);
            }
            Face(indices,k);
            BuildSide(-1);BuildSide(1);
            Wall(Point(Edge(0,-1),0),Point(Edge(0,1),0));
            Wall(Point(Edge(Rows,1),Rows),Point(Edge(Rows,-1),Rows));
            animated.Clear();
            animated.AddRange(pos);
        }

        void BuildSide(int side)
        {
            for(int i=0;i<Rows;i++)
            {
                var a=Point(Edge(i,side),i);
                var b=Point(Edge(i+1,side),i+1);
                Wall(a,b);
                float r=Rough(i+(side>0?47:78));
                if(i>1 && i<15 && (i+(side>0?1:0))%3==0) Branch(a,side,r);
                if(i%3==1)
                {
                    var anchor=a+Vector3.down*.14f;
                    var kink=anchor+new Vector3(-side*.19f,-.015f,.02f);
                    Rod(anchor,kink);
                    Rod(kink,kink+new Vector3(-side*(.10f+r*.22f),-.15f*r,.11f*(r-.5f)));
                }
                // Use the outermost corner as a hinge. The narrow end
                // pieces have to detach further to clear the runner's path.
                var c=Seam(i+1);
                var d=Seam(i);
                int k=pos.Count;
                float pivot=side*Mathf.Max(Mathf.Abs(a.x),Mathf.Abs(b.x));
                float angle=.84f+.32f*r;
                float width=Mathf.Min(Mathf.Abs(c.x-pivot),Mathf.Abs(d.x-pivot));
                slabs[i+(side>0?Rows:0)] = new Slab {
                    first=k, pivot=pivot, angle=side*angle,
                    delay=.28f*(Rows-i-1)/(Rows-1)+.095f*Rough(i/3+20)+.055f*r,
                    sink=Mathf.Max(.34f+.12f*r,1.01f-width*Mathf.Sin(angle))
                };
                Vertex(a,.96f,0,0); Vertex(b,.96f,0,0);
                Vertex(c,.96f,0,0); Vertex(d,.96f,0,0);
                Face(indices,k);
                for(int j=0;j<4;j++)
                {
                    int m=k+j,n=k+((j+1)%4),v=pos.Count;
                    var down=Vector3.down*.21f;
                    Vertex(pos[m],.72f,1,0);
                    Vertex(pos[n],.72f,1,0);
                    Vertex(pos[n]+down,.16f,1,0);
                    Vertex(pos[m]+down,.16f,1,0);
                    Face(indices,v);
                }
            }
        }

        internal void Upload(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(pos);mesh.SetColors(tint);mesh.SetUVs(0,uv);mesh.SetTriangles(indices,0);
            mesh.bounds=new Bounds(Vector3.down*.88f,new Vector3(4.5f,2.4f,4.4f));
        }

        readonly List<Vector3> animated=new(2048);
        internal void Drop(Mesh mesh,float amount)
        {
            foreach (var slab in slabs)
            {
                float t=Mathf.Clamp01((amount-slab.delay)/(1f-slab.delay));
                float fall=t*t;
                float cos=Mathf.Cos(slab.angle*fall), sin=Mathf.Sin(slab.angle*fall);
                float drop=slab.sink*fall;
                for(int i=slab.first;i<slab.first+SlabSize;i++)
                {
                    Vector3 p=pos[i];
                    float x=p.x-slab.pivot;
                    animated[i]=new Vector3(slab.pivot+x*cos-p.y*sin, p.y*cos+x*sin-drop, p.z);
                }
            }
            mesh.SetVertices(animated);
        }
    }
}
