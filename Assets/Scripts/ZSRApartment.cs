using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace ZombieSurvivalRun
{
    // Owned by the current UI page. No gameplay character, weapon, world light
    // or player save is touched. Retiring the page disables the camera immediately.
    internal sealed class ZSRApartment : MonoBehaviour
    {
        const int Layer = 31;
        static readonly string[] RequiredBones =
        {
            "Pelvis", "ForwardMarker", "Spine", "Head", "FootL", "FootR",
            "UpperArmL", "UpperArmR", "ForearmL", "ForearmR", "HandL", "HandR"
        };
        static readonly Vector3 Origin = new Vector3(0, -600, 0);
        GameObject flat;
        Camera overhead;
        RenderTexture target;
        Material roomMaterial, clothing, interior;
        Mesh structure, backdrop;
        readonly Mesh[] marks = new Mesh[2];
        PlayableGraph graph;
        readonly Resident[] people = new Resident[4];
        float clock;

        internal void Open(int hero, int cleared, bool economy)
        {
            var shader = Resources.Load<Shader>("ProductionArt/ZSRApartment");
            if (shader == null || !shader.isSupported)
            {
                Debug.LogError("[ZSR] Apartment shader unavailable");
                return;
            }
            flat = new GameObject("17 / cutaway");
            flat.transform.position = Origin;
            flat.layer = Layer;
            roomMaterial = new Material(shader);
            clothing = new Material(shader);
            clothing.SetTexture("_MainTex", Resources.Load<Texture2D>("ProductionArt/CharacterAtlas"));
            clothing.SetFloat("_Actor", 1f);
            var floor = Resources.Load<Texture2D>("ProductionArt/Floor17");
            var access = new Vector4(ZSRApartmentPlan.Present(2,cleared)?1:0,
                ZSRApartmentPlan.Present(3,cleared)?1:0, ZSRApartmentPlan.Partition, ZSRApartmentPlan.Divider);
            roomMaterial.SetVector("_Rooms",access);
            if(floor!=null)
            {
                // Both materials must distinguish the radio in the open hall
                // from the two locked desks above it.
                var projection=new Vector4(ZSRApartmentPlan.Width,1f/ZSRApartmentPlan.FloorScale,1,0);
                roomMaterial.SetVector("_Metres",projection);
                clothing.SetVector("_Metres",projection);
                clothing.SetVector("_Rooms",access);
                structure = Batch("Apartment / souvenirs", box => ZSRApartmentPlan.Keepsakes(box,cleared), 40);
            }
            else
            {
                Debug.LogError("[ZSR] Missing Floor17 art. Using the simplified apartment.");
                structure = Batch("Apartment / static batch", box => ZSRApartmentPlan.Build(box,cleared),600);
            }
            flat.AddComponent<MeshFilter>().sharedMesh = structure;
            var shell = flat.AddComponent<MeshRenderer>();
            shell.sharedMaterial = roomMaterial;
            shell.shadowCastingMode = ShadowCastingMode.Off;
            shell.receiveShadows = false;

            var mount = new GameObject("Apartment / orthographic");
            mount.transform.SetParent(flat.transform, false);
            overhead = mount.AddComponent<Camera>();
            overhead.orthographic = true;
            var view=mount.transform;
            // Keep the entire apartment registered to the same fixed projection.
            // A moving camera would make shoes slide against the floor painting.
            view.localRotation=Quaternion.Euler(floor!=null?ZSRApartmentPlan.Pitch:55f,0,0);
            view.localPosition=Vector3.up*(floor!=null?0:.60f)-view.localRotation*Vector3.forward*17f;
            overhead.orthographicSize = (floor!=null?ZSRApartmentPlan.Height:11.4f*ZSRApartmentPlan.ViewHeight/ZSRApartmentPlan.ViewWidth)*.5f;
            if(floor!=null)
            {
                interior = new Material(shader);
                interior.SetTexture("_MainTex",floor);
                interior.SetFloat("_Backdrop",1);
                interior.SetVector("_Rooms",access);
                interior.SetVector("_Metres",new Vector4(ZSRApartmentPlan.Width,1f/ZSRApartmentPlan.FloorScale,0,0));
                var wall=new GameObject("Apartment / interior");
                wall.layer=Layer;
                wall.transform.SetParent(view,false);
                float w=ZSRApartmentPlan.Width*.5f, h=ZSRApartmentPlan.Height*.5f;
                backdrop=new Mesh {name="Apartment / full frame",
                    vertices=new[]{new Vector3(-w,-h,26),new Vector3(-w,h,26),new Vector3(w,h,26),new Vector3(w,-h,26)},
                    uv=new[]{Vector2.zero, Vector2.up, Vector2.one, Vector2.right},
                    triangles=new[]{0,1,2,0,2,3}};
                backdrop.RecalculateNormals();
                backdrop.UploadMeshData(true);
                wall.AddComponent<MeshFilter>().sharedMesh=backdrop;
                var environment=wall.AddComponent<MeshRenderer>();
                environment.sharedMaterial=interior;
                environment.shadowCastingMode=ShadowCastingMode.Off;
                environment.receiveShadows=false;
            }
            overhead.nearClipPlane = .3f;
            overhead.farClipPlane = 32;
            overhead.cullingMask = 1 << Layer;
            overhead.clearFlags = CameraClearFlags.SolidColor;
            overhead.backgroundColor = new Color(.034f,.060f,.094f);
            overhead.allowHDR = overhead.allowMSAA = false;
            overhead.useOcclusionCulling = false;
            var data = overhead.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Base;
            data.renderShadows = data.renderPostProcessing = false;
            data.requiresColorTexture = data.requiresDepthTexture = false;
            int k = economy ? 1 : 2;
            target = new RenderTexture(ZSRApartmentPlan.ViewWidth*k, ZSRApartmentPlan.ViewHeight*k,
                16,RenderTextureFormat.ARGB32) { name="Floor 17",filterMode=FilterMode.Bilinear };
            overhead.targetTexture = target;
            overhead.aspect = (float)target.width/target.height;
            GetComponent<RawImage>().texture = target;

            graph = PlayableGraph.Create("Apartment occupants");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            for (int i=0;i<people.Length;i++)
                if (ZSRApartmentPlan.Present(i,cleared))
                    people[i] = CreateResident(i, i<2 ? (hero^i)==1 : i==2);
            graph.Play();
            Pose();
        }

        Resident CreateResident(int room, bool female)
        {
            string key = female ? "Eva" : "Max";
            string path = "ProductionArt/"+key;
            var prefab = Resources.Load<GameObject>(path);
            AnimationClip take = null;
            foreach (var clip in Resources.LoadAll<AnimationClip>(path))
                if (!clip.legacy && !clip.name.StartsWith("__preview__") && clip.length>=9.59f)
                { take=clip; break; }
            if (prefab==null || take==null)
            {
                Debug.LogError("[ZSR] Missing apartment model or walk take: "+key);
                return null;
            }
            var actor = new GameObject(room==2?"Лида":room==3?"Семён":key).transform;
            actor.SetParent(flat.transform,false);
            var align = new GameObject("Rig alignment").transform;
            align.SetParent(actor,false);
            var model = Instantiate(prefab,align,false);
            var bones = new Dictionary<string,Transform>();
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                bones.TryAdd(t.name,t);
                t.gameObject.layer=Layer;
            }
            foreach (var name in RequiredBones)
            {
                if (bones.ContainsKey(name)) continue;
                Debug.LogError("[ZSR] Apartment rig " + key + " needs bone " + name);
                Destroy(actor.gameObject);
                return null;
            }
            if (!ZSRBundledCharacter.AlignRig(align,key,bones["Pelvis"],bones["ForwardMarker"],
                    bones["Head"],bones["FootL"],bones["FootR"]))
            {
                Debug.LogError("[ZSR] Apartment alignment failed: "+key);
                Destroy(actor.gameObject);
                return null;
            }
            foreach (var lod in model.GetComponentsInChildren<LODGroup>(true)) lod.enabled=false;
            var palette = new MaterialPropertyBlock();
            palette.SetFloat("_Role",room);
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var visible = System.Array.Find(skins, skin => skin.name.EndsWith("_LOD1"));
            if (visible == null)
            {
                if (skins.Length == 0)
                {
                    Debug.LogError("[ZSR] No apartment mesh for " + key);
                    Destroy(actor.gameObject);
                    return null;
                }
                Debug.LogWarning("[ZSR] Missing LOD1 for " + key + ", using " + skins[0].name);
                visible = skins[0];
            }
            foreach (var skin in skins)
            {
                skin.enabled = skin == visible;
                if (!skin.enabled) continue;
                skin.gameObject.SetActive(true);
                skin.sharedMaterial=clothing;
                skin.SetPropertyBlock(palette);
                skin.shadowCastingMode=ShadowCastingMode.Off;
                skin.receiveShadows=false;
                skin.updateWhenOffscreen=true;
            }
            if (room >= 2 && bones.TryGetValue("Pack",out var pack) && bones.TryGetValue("Chest",out var chest))
            {
                var forward = pack.InverseTransformVector(bones["ForwardMarker"].position-bones["Pelvis"].position);
                var up = pack.InverseTransformVector(bones["Head"].position-chest.position);
                var badge = new GameObject(room == 2 ? "Field kit" : "Tool roll");
                badge.layer = Layer;
                badge.transform.SetParent(pack,false);
                badge.transform.localRotation = Quaternion.LookRotation(forward,up);
                badge.transform.localScale = Vector3.one * (forward.magnitude / .40f);
                marks[room-2] = Batch(badge.name, box => ZSRApartmentPlan.Insignia(box,room));
                badge.AddComponent<MeshFilter>().sharedMesh = marks[room-2];
                var gear = badge.AddComponent<MeshRenderer>();
                gear.sharedMaterial = roomMaterial;
                gear.shadowCastingMode = ShadowCastingMode.Off;
                gear.receiveShadows = false;
            }
            var animator=model.GetComponent<Animator>();
            if (animator==null) animator=model.AddComponent<Animator>();
            animator.applyRootMotion=false;
            animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            var person=new Resident(actor,bones,graph,take,interior!=null);
            var output=AnimationPlayableOutput.Create(graph,actor.name,animator);
            output.SetSourcePlayable(person.Mix);
            return person;
        }

        sealed class Resident
        {
            internal readonly AnimationMixerPlayable Mix;
            readonly AnimationClipPlayable idle,walk;
            readonly Transform root,head,spine;
            readonly Transform[] upper,lower,hands;
            readonly Transform[] adjusted;
            readonly Quaternion[] sampled;
            bool hasSample;
            readonly bool detailed;
            ZSRApartmentPlan.Pose pose;
            internal Resident(Transform root, Dictionary<string,Transform> bones,PlayableGraph graph,AnimationClip clip,bool detailed=true)
            {
                this.root=root;
                this.detailed=detailed;
                head=bones["Head"]; spine=bones["Spine"];
                upper=new[]{bones["UpperArmL"],bones["UpperArmR"]};
                lower=new[]{bones["ForearmL"],bones["ForearmR"]};
                hands=new[]{bones["HandL"],bones["HandR"]};
                adjusted = new[] { spine, head, upper[0], lower[0], upper[1], lower[1] };
                sampled = new Quaternion[adjusted.Length];
                Mix=AnimationMixerPlayable.Create(graph,2);
                idle=AnimationClipPlayable.Create(graph,clip);
                walk=AnimationClipPlayable.Create(graph,clip);
                idle.SetApplyFootIK(false);walk.SetApplyFootIK(false);
                graph.Connect(idle,0,Mix,0);graph.Connect(walk,0,Mix,1);
            }
            internal Vector4 Step(int room,float t)
            {
                // A constant track can be stripped by the importer. Never feed last
                // frame's procedural reach back into an unkeyed joint.
                if (hasSample)
                    for (int i=0; i<adjusted.Length; i++) adjusted[i].localRotation = sampled[i];
                pose=ZSRApartmentPlan.Activity(room,t,detailed);
                root.localPosition=new Vector3(pose.X,0,pose.Z);
                root.localRotation=Quaternion.Euler(0,pose.Yaw,0);
                idle.SetTime(.5f-.47f*Mathf.Cos(2.4f*t+room));
                walk.SetTime((218f+Mathf.Repeat(pose.Stride,1f)*34f)/30f);
                Mix.SetInputWeight(0,1-pose.Walk);Mix.SetInputWeight(1,pose.Walk);
                return new Vector4(pose.X,pose.Z,0,0);
            }
            internal void Work(int room,float t)
            {
                for (int i=0; i<adjusted.Length; i++) sampled[i] = adjusted[i].localRotation;
                hasSample = true;
                // Reach over the bench, scan the radio, mix medicine or turn a tool.
                // Reapply only after sampling the graph. Arm segments retain their lengths.
                float beat=Mathf.Sin(t*(2.5f+.63f*room)+room);
                float breathe=Mathf.Sin(t*1.72f+room);
                float transfer=Mathf.Sin(pose.Stride*Mathf.PI*2)*pose.Walk;
                float inspect=.5f+.5f*Mathf.Sin(t*(1.07f+.13f*room)+room);
                float work=pose.Work;
                bool firstStation = pose.X < (detailed ? ZSRApartmentPlan.CentreX(room) : (room%2==0 ? -2.69f : 2.69f));
                // The worker is turned away in transit. Only reach for objects at
                // the occupied desk, fading the gesture to zero before turning.
                float glance = room == 1 && firstStation ? 14f : -7f;
                if(detailed && room==0) glance=firstStation?12f:-15f;
                if(detailed && room==3) glance=firstStation?7f:-11f;
                spine.rotation=Quaternion.AngleAxis(.30f*pose.Look+work*4f*beat,root.up)*
                    Quaternion.AngleAxis(-2.2f*transfer+1.6f*breathe*work,root.forward)*
                    Quaternion.AngleAxis(work*(11f+2.2f*beat),root.right)*spine.rotation;
                head.rotation=Quaternion.AngleAxis(glance*work+.70f*pose.Look+3f*breathe,root.up)*
                    Quaternion.AngleAxis(work*(5f+6f*inspect),root.right)*head.rotation;
                for(int i=0;i<2;i++)
                {
                    float sign=i==0?-1f:1f;
                    Vector3 rest=new Vector3(.26f*sign,.88f,.11f+sign*.16f*Mathf.Sin(pose.Stride*Mathf.PI*2)*pose.Walk);
                    Vector3 task=new Vector3(sign*.19f+(i==1?.11f*beat:0),.91f,.52f);
                    if (i==1)
                    {
                        if(room==0) task=firstStation
                            ? new Vector3(.16f+.15f*beat,.90f,.55f+.06f*beat)
                            : new Vector3(.05f+.12f*beat,.90f+.045f*inspect,.42f+.18f*inspect);
                        if(room==1 && firstStation) task=new Vector3(.19f,1.52f,.13f);
                        if(room==2) task.y+=(firstStation?.14f:.05f)*(1+beat);
                        if(room==3 && firstStation) task.z+=.13f*beat;
                        if(room==3 && !firstStation) task.y+=.19f*(1+beat);
                    }
                    // The free hand stabilises what the working hand is using.
                    else if(room==0) task=new Vector3(-.14f,.95f+.04f*inspect,.44f);
                    else if(room==1) task=new Vector3(-.22f+.08f*beat,.92f,.51f);
                    else if(room==2) task=new Vector3(-.09f,1.02f+.10f*inspect,.40f);
                    else task=new Vector3(-.10f,.94f,.49f+.025f*beat);
                    var target=root.TransformPoint(Vector3.Lerp(rest,task,work));
                    var a=upper[i];var b=lower[i];var c=hands[i];
                    Vector3 pole=a.position+root.TransformVector(new Vector3(.34f*sign,-.33f,-.23f));
                    // Use the real chain lengths. Guide the elbow outward around the reach axis.
                    if(!ZSRArmReach.Solve(a.position,b.position,c.position,target,out var joint,out var end))continue;
                    var axis=(end-a.position).normalized;
                    float turn=Vector3.SignedAngle(Vector3.ProjectOnPlane(joint-a.position,axis),
                        Vector3.ProjectOnPlane(pole-a.position,axis),axis);
                    joint=a.position+Quaternion.AngleAxis(turn,axis)*(joint-a.position);
                    a.rotation=Quaternion.FromToRotation(b.position-a.position,joint-a.position)*a.rotation;
                    b.rotation=Quaternion.FromToRotation(c.position-b.position,end-b.position)*b.rotation;
                }
            }
        }

        static readonly int[] Footprints={Shader.PropertyToID("_P0"),Shader.PropertyToID("_P1"),
            Shader.PropertyToID("_P2"),Shader.PropertyToID("_P3")};
        void Update()
        {
            if (flat==null || !graph.IsValid()) return;
            clock+=Mathf.Min(.05f,Time.unscaledDeltaTime);
            Pose();
        }
        void Pose()
        {
            var ground=interior!=null ? interior : roomMaterial;
            for(int i=0;i<people.Length;i++)
                if(people[i]!=null)ground.SetVector(Footprints[i],people[i].Step(i,clock));
            graph.Evaluate(0);
            for(int i=0;i<people.Length;i++)people[i]?.Work(i,clock);
        }
        void OnDisable()
        {
            if(flat!=null)flat.SetActive(false);
        }
        void OnEnable()
        {
            if(flat!=null)flat.SetActive(true);
        }
        void OnDestroy()
        {
            if(graph.IsValid())graph.Destroy();
            if(overhead!=null)overhead.targetTexture=null;
            if(target!=null){target.Release();Destroy(target);}
            if(flat!=null)Destroy(flat);
            if(structure!=null)Destroy(structure);
            if(backdrop!=null)Destroy(backdrop);
            if(interior!=null)Destroy(interior);
            foreach(var mark in marks) if(mark!=null)Destroy(mark);
            if(roomMaterial!=null)Destroy(roomMaterial);
            if(clothing!=null)Destroy(clothing);
        }

        static Mesh Batch(string label, System.Action<ZSRApartmentPlan.Part> build, int budget=16)
        {
            var vertices=new List<Vector3>(budget*24);
            var colors=new List<Color32>(budget*24);
            var triangles=new List<int>(budget*36);
            var corners=new Vector3[8];
            void Face(int a,int b,int c,int d,Color32 paint)
            {
                int i=vertices.Count;
                vertices.Add(corners[a]);vertices.Add(corners[b]);vertices.Add(corners[c]);vertices.Add(corners[d]);
                for(int n=0;n<4;n++)colors.Add(paint);
                triangles.Add(i);triangles.Add(i+1);triangles.Add(i+2);
                triangles.Add(i);triangles.Add(i+2);triangles.Add(i+3);
            }
            void Box(float x,float y,float z,float w,float h,float depth,int rgb,float yaw)
            {
                var shade=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
                var rotation=Quaternion.Euler(0,yaw,0);
                for(int i=0;i<8;i++)
                    corners[i]=new Vector3(x,y,z)+rotation*new Vector3((i%2-.5f)*w,((i>>1)&1)*h,((i>>2)-.5f)*depth);
                Face(0,2,3,1,shade);Face(4,5,7,6,shade);Face(0,4,6,2,shade);
                Face(1,3,7,5,shade);Face(2,6,7,3,shade);Face(0,1,5,4,shade);
            }
            build(Box);
            var mesh=new Mesh{name=label};
            mesh.SetVertices(vertices);mesh.SetColors(colors);mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
