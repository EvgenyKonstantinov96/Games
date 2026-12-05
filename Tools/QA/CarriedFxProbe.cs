extern alias engine;
global using Vector3 = engine::UnityEngine.Vector3;
global using Color = engine::UnityEngine.Color;
global using Mathf = engine::UnityEngine.Mathf;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using ZombieSurvivalRun;
using Numerics = System.Numerics;

namespace UnityEngine
{
    public class Transform
    {
        public readonly GameObject gameObject;
        public Transform knuckle;
        public Vector3 position, localScale = Vector3.one;
        public Quaternion rotation = Quaternion.identity;
        public Vector3 forward => rotation * Vector3.forward;
        public Transform(GameObject owner) { gameObject = owner; }
        public Transform Find(string name) => name == "Finger3L" ? knuckle : null;
        public void SetPositionAndRotation(Vector3 p, Quaternion r) { position=p; rotation=r; }
    }
    public class GameObject
    {
        public bool activeInHierarchy = true;
        public readonly Transform transform;
        public GameObject() { transform = new Transform(this); }
        public void SetActive(bool active) => activeInHierarchy=active;
    }
    public class Material {}
    public class Camera { public readonly Transform transform=new GameObject().transform;public float fieldOfView=56f; }
    public class LineRenderer
    {
        public readonly GameObject gameObject = new();
        public Transform transform => gameObject.transform;
        public bool enabled, loop, useWorldSpace;
        public float startWidth, endWidth, widthMultiplier;
        public Material sharedMaterial;
        public Color startColor, endColor;
        public Vector3[] points;
        public LineRenderer(int count) { points=new Vector3[count]; }
        public void SetPosition(int i, Vector3 point) => points[i]=point;
        public void SetPositions(Vector3[] values) => values.CopyTo(points,0);
    }
    public enum ParticleSystemStopBehavior { StopEmittingAndClear }
    public class ParticleSystem
    {
        public class Flow { public float z; }
        public Flow velocityOverLifetime = new();
        public bool isPaused;
        public void Pause() => isPaused=true;
        public void Play() => isPaused=false;
        public void Stop(bool children, ParticleSystemStopBehavior mode) {}
    }
}

namespace ZombieSurvivalRun
{
    class ZSRGame { public static readonly ZSRGame Instance = new(); public bool IsRunning=true; }
    static class ZSRCombatArt { public static Material Surface => null; }
    static class ZSRVisuals
    {
        public static GameObject MeshPart(string mesh,string name,Transform parent,Vector3 pos,Vector3 scale,Material mat) => new();
    }
    partial class ProbeEffects
    {
        readonly Transform transform = new GameObject().transform;
        static LineRenderer MakeLine(string name,int points) => new(points);

        internal static void CheckBlastReuse()
        {
            var fx = new ProbeEffects { lineMaterial = new Material() };
            fx.Explode(Vector3.zero, 4f, .4f);
            var first = fx.blasts[0].Line;
            fx.Tick(.5f, 4f, Vector3.zero);
            if (first.enabled) throw new Exception("Expired blast is visible");
            fx.Explode(Vector3.right, 2f, .8f);
            if (fx.blasts[0].Line != first || !first.enabled || first.transform.position.x != 1f ||
                fx.blasts[0].Age != 0f || fx.blasts[0].Radius != 2f)
                throw new Exception("Reusable blast did not reset its state");
            var lines = new HashSet<LineRenderer>();
            for (int i = 0; i < 50; i++)
            {
                fx.Explode(Vector3.forward, 3f, .6f);
                foreach (var blast in fx.blasts) lines.Add(blast.Line);
            }
            if (lines.Count != 4 || fx.blasts.Count != 4) throw new Exception("Blast pool did not cap live renderers");
            fx.Clear();
            if (fx.blasts.Count != 0 || lines.Any(line => line.enabled)) throw new Exception("Blast clear left a live ring");
            Console.WriteLine("BLAST POOL PASS: state reset, 52 releases use four renderer observers, clear hides every ring.");
        }
        static void Burst(Vector3 pos, Color color, int count, float size, float speed, float life) {}
        static void UpdateShield(float dt,float seconds,Vector3 pos) {}
        static void ClearBossWarning() {}
        static void Destroy(GameObject go) => go.SetActive(false);
        void RenderPose() {
#if FINAL_POSE
            LateUpdate();
#endif
        }
        static float[] ReadComponents(JsonElement row,string field) =>
            row.GetProperty(field).EnumerateArray().Select(value=>value.GetSingle()).ToArray();
        static void PlacePose(JsonElement pose,float actorScale,Quaternion turn,Vector3 strafe,Transform hand=null,Transform barrel=null)
        {
            // Row-vector matrix composition of the existing Blender FBX export, in metres.
            var world = new Dictionary<string,Numerics.Matrix4x4>();
            foreach (var bone in pose.GetProperty("bones").EnumerateArray())
            {
                var p=ReadComponents(bone,"position");var r=ReadComponents(bone,"rotation");var s=ReadComponents(bone,"scale");
                var local=Numerics.Matrix4x4.CreateScale(s[0],s[1],s[2]) *
                    Numerics.Matrix4x4.CreateFromQuaternion(new Numerics.Quaternion(r[0],r[1],r[2],r[3])) *
                    Numerics.Matrix4x4.CreateTranslation(p[0],p[1],p[2]);
                var parent=bone.GetProperty("parent").GetString();
                world[bone.GetProperty("name").GetString()]=parent==null?local:local*world[parent];
            }
            void Place(string name, Transform bone)
            {
                Numerics.Matrix4x4.Decompose(world[name],out var scale,out var rotation,out var position);
                bone.rotation=turn*new Quaternion{V=rotation};
                bone.position=strafe+turn*(new Vector3(position.X,position.Y,position.Z)*actorScale);
                bone.localScale=new Vector3(scale.X,scale.Y,scale.Z)*actorScale;
            }
            if (hand!=null)
            {
                Place("HandL",hand);
                Place("Finger3L",hand.knuckle);
            }
            if (barrel!=null) Place("WeaponForward",barrel);
        }
        public static bool Run(JsonElement model, int hz, float scale, float handleHeight)
        {
            var fx=new ProbeEffects {lineMaterial=new Material(),particles=new ParticleSystem()};
            var hand=new GameObject().transform;hand.knuckle=new GameObject().transform;
            var muzzle=new GameObject().transform;
            var poses=model.GetProperty("poses").EnumerateArray().ToDictionary(p=>p.GetProperty("frame").GetInt32());
            PlacePose(poses[171],scale,Quaternion.identity,Vector3.zero,hand:hand);
            PlacePose(poses[59],scale,Quaternion.identity,Vector3.zero,barrel:muzzle);
            var from=muzzle.position;
            var end=from+Vector3.forward*9f;
            float dt=1f/hz;
            // Game.Update advances existing effects before Shoot creates a new tracer.
            fx.Tick(dt,3.2f,hand.position);
            void ShowKit()
            {
#if FINAL_POSE
                fx.Heal(hand.position,Vector3.up,true,hand);
#else
                fx.Heal(hand.position,Vector3.up,true);
#endif
            }
            void Fire()
            {
#if FINAL_POSE
                fx.Streak(from,end,Color.white,.04f,muzzle);
#else
                fx.Streak(from,end,Color.white,.04f);
#endif
            }
            ShowKit();Fire();
#if FINAL_POSE
            fx.Explode(Vector3.zero,4.6f,.42f);
#else
            fx.Explode(Vector3.zero,4.6f);
#endif
            var previousRotation=Quaternion.Inverse(hand.rotation)*fx.medkit.transform.rotation;
            float blastError=Mathf.Abs(fx.blasts[0].Line.transform.localScale.z/fx.blasts[0].Line.transform.localScale.x-.42f);
            var heading=Quaternion.AngleAxis(23f,Vector3.up);
            var strafe=Vector3.right*.16f;
            PlacePose(poses[183],scale,heading,strafe,hand:hand);
            PlacePose(poses[65],scale,heading,strafe,barrel:muzzle);
            fx.RenderPose();
            var kit=fx.medkit.transform;
            var grip=Vector3.Lerp(hand.position,hand.knuckle.position,.84f);
            float gripError=Vector3.Distance(kit.position+kit.rotation*(Vector3.up*handleHeight),grip);
            float turnError=Quaternion.Angle(kit.rotation,hand.rotation*previousRotation);
            var finalMuzzle=muzzle.position;
            float tracerError=Vector3.Distance(fx.traces[0].Line.points[0],finalMuzzle);
            var previousKit=kit.position;
            ZSRGame.Instance.IsRunning=false;fx.SetPaused(true);
            PlacePose(poses[194],scale,Quaternion.identity,Vector3.left*.24f,hand:hand);
            fx.RenderPose();
            bool frozen=fx.particles.isPaused && Vector3.Distance(previousKit,kit.position)<.00001f;
            ZSRGame.Instance.IsRunning=true;fx.SetPaused(false);
            fx.RenderPose();
            muzzle.position+=Vector3.right*2;
            fx.Tick(dt,3.2f,hand.position);fx.RenderPose();
            // The optical segment changed shape; test the anchor contract, not the old .095s beam formula.
            // Moving the live barrel after release must not move this shot's frozen origin.
            var fired=fx.traces[0];
            var ray=(end-finalMuzzle).normalized;
            bool detached=fired.Muzzle==null && Vector3.Distance(fired.Start,finalMuzzle)<.0001f &&
                Vector3.Cross(fired.Line.points[0]-finalMuzzle,ray).magnitude<.0001f &&
                Vector3.Dot(fired.Line.points[0]-finalMuzzle,ray)>=-.0001f &&
                Vector3.Dot(fired.Line.points[1]-finalMuzzle,ray)<=Vector3.Distance(finalMuzzle,end)+.0001f;
            var ring=fx.blasts[0].Line.transform;
            blastError=Mathf.Max(blastError,Mathf.Abs(ring.localScale.z/ring.localScale.x-.42f));
            bool scroll=Mathf.Abs(ring.position.z+3.2f*dt)<.00001f && fx.particles.velocityOverLifetime.z==-3.2f;
            bool size=kit.localScale==Vector3.one;
            for(int i=0;i<hz;i++){fx.Tick(dt,3.2f,hand.position);fx.RenderPose();}
            bool expired=!fx.medkit.activeInHierarchy && !fx.traces[0].Line.enabled && fx.blasts.Count==0;
            fx.Heal(hand.position,Vector3.up,false);
            bool gateLeavesKitHidden=!fx.medkit.activeInHierarchy;
            ShowKit();
            hand.gameObject.SetActive(false);
            fx.RenderPose();
            bool lostHandReleased=!fx.medkit.activeInHierarchy;
            hand.gameObject.SetActive(true);
            ShowKit();Fire();
            // The death and restart paths both call ClearCombat -> Clear while the effects are live.
            fx.Clear();fx.RenderPose();
            bool clean=!fx.medkit.activeInHierarchy && fx.traces.All(trace=>trace.Line==null || !trace.Line.enabled);
            fx.Heal(hand.position,Vector3.up,true);
            var unrigged=hand.position+Vector3.right*.13f;
            fx.Tick(dt,0f,unrigged);fx.RenderPose();
            bool fallback=Vector3.Distance(kit.position,unrigged)<.00001f;
            fx.Clear();
            bool ok=gripError<.0001f && turnError<.08f && tracerError<.0001f && blastError<.0001f &&
                frozen&&detached&&size&&scroll&&expired&&gateLeavesKitHidden&&clean&&lostHandReleased&&fallback;
            Console.WriteLine($"{(ok?"PASS":"FAIL")} {model.GetProperty("name").GetString()} {hz}Hz scale {scale:F2}: " +
                $"handle {gripError:F5}m, wrist {turnError:F3}°, muzzle {tracerError:F5}m, depth ratio error {blastError:F5}; " +
                $"pause={frozen}, detached={detached}, scroll={scroll}, expiry={expired}, gate={gateLeavesKitHidden}, " +
                $"lost anchor={lostHandReleased}, clear={clean}, fallback={fallback}.");
            return ok;
        }
    }
}
class CarriedFxProbe
{
    static int Main(string[] args)
    {
        ProbeEffects.CheckBlastReuse();
        using var dataset=JsonDocument.Parse(File.ReadAllText(args[0]));
        bool ok=true;
        foreach(var model in dataset.RootElement.GetProperty("models").EnumerateArray())
            foreach(float scale in new[]{.78f,1.20f}) foreach(int hz in new[]{20,30,60,120})
                ok &= ProbeEffects.Run(model,hz,scale,float.Parse(args[1],System.Globalization.CultureInfo.InvariantCulture));
        return ok?0:1;
    }
}
