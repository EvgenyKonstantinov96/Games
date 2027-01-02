extern alias engine;
#pragma warning disable 0649, 0414
global using Vector2=engine::UnityEngine.Vector2;
global using Vector3=engine::UnityEngine.Vector3;
global using Mathf=engine::UnityEngine.Mathf;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using N=System.Numerics;
using UnityEngine;

// Explicit scene/rotation stand-ins. Vector math and the extracted pose methods
// execute as shipped; this does not validate native Animator/Transform scheduling.
namespace UnityEngine
{
    public struct Quaternion
    {
        public N.Quaternion V;
        public static Quaternion identity=>new(){V=N.Quaternion.Identity};
        public static Quaternion Inverse(Quaternion q)=>new(){V=N.Quaternion.Inverse(q.V)};
        public static Quaternion AngleAxis(float degrees,Vector3 axis)=>new(){V=N.Quaternion.CreateFromAxisAngle(new N.Vector3(axis.x,axis.y,axis.z),degrees*MathF.PI/180f)};
        public static Quaternion operator *(Quaternion a,Quaternion b)=>new(){V=N.Quaternion.Normalize(a.V*b.V)};
        public static Vector3 operator *(Quaternion q,Vector3 p)
        {var v=N.Vector3.Transform(new N.Vector3(p.x,p.y,p.z),q.V);return new(v.X,v.Y,v.Z);}
        public static float Angle(Quaternion a,Quaternion b)=>2*MathF.Acos(Math.Clamp(MathF.Abs(N.Quaternion.Dot(a.V,b.V)),0,1))*180/MathF.PI;
        public static Quaternion Slerp(Quaternion a,Quaternion b,float t)=>new(){V=N.Quaternion.Slerp(a.V,b.V,t)};
        public static Quaternion RotateTowards(Quaternion a,Quaternion b,float maxDegrees)=>Slerp(a,b,Math.Min(1,maxDegrees/Math.Max(.00001f,Angle(a,b))));
        public static Quaternion LookRotation(Vector3 forward,Vector3 up)
        {
            var f=N.Vector3.Normalize(new N.Vector3(forward.x,forward.y,forward.z));
            var r=N.Vector3.Normalize(N.Vector3.Cross(new N.Vector3(up.x,up.y,up.z),f));var u=N.Vector3.Cross(f,r);
            var m=new N.Matrix4x4(r.X,r.Y,r.Z,0,u.X,u.Y,u.Z,0,f.X,f.Y,f.Z,0,0,0,0,1);
            return new(){V=N.Quaternion.CreateFromRotationMatrix(m)};
        }
        public static Quaternion FromToRotation(Vector3 from,Vector3 to)
        {
            var a=from.normalized;var b=to.normalized;float dot=Vector3.Dot(a,b);
            if(dot<-.999999f){var axis=Vector3.Cross(a,Vector3.up);if(axis.sqrMagnitude<.001f)axis=Vector3.Cross(a,Vector3.right);return AngleAxis(180,axis.normalized);}
            var cross=Vector3.Cross(a,b);return new(){V=N.Quaternion.Normalize(new N.Quaternion(cross.x,cross.y,cross.z,1+dot))};
        }
    }
    public sealed class Transform
    {
        public sealed class Node { public void SetActive(bool active) {} }
        public readonly Node gameObject=new();
        Transform parentValue;
        readonly List<Transform> children=new();
        public string name;
        public Transform parent
        {
            get=>parentValue;
            set { parentValue?.children.Remove(this);parentValue=value;parentValue?.children.Add(this); }
        }
        public Quaternion localRotation=Quaternion.identity;
        public Vector3 localPosition;
        public Vector3 localScale=Vector3.one;
        public Vector3 lossyScale=>parent==null?localScale:Vector3.Scale(parent.lossyScale,localScale);
        public Vector3 position=>parent==null?localPosition:parent.TransformPoint(localPosition);
        public Quaternion rotation
        {
            get=>parent==null?localRotation:parent.rotation*localRotation;
            set=>localRotation=parent==null?value:Quaternion.Inverse(parent.rotation)*value;
        }
        public Vector3 up=>rotation*Vector3.up;
        public Vector3 forward=>rotation*Vector3.forward;
        public Vector3 TransformPoint(Vector3 p)=>position+rotation*Vector3.Scale(lossyScale,p);
        public Vector3 InverseTransformPoint(Vector3 p)
        {var v=Quaternion.Inverse(rotation)*(p-position);var s=lossyScale;return new(v.x/s.x,v.y/s.y,v.z/s.z);}
        public Vector3 InverseTransformVector(Vector3 p)=>InverseTransformPoint(position+p);
        public void SetParent(Transform value,bool worldPositionStays)=>parent=value;
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T:class=>
            new[]{(T)(object)this}.Concat(children.SelectMany(child=>child.GetComponentsInChildren<T>(includeInactive))).ToArray();
    }
    public sealed class GameObject
    {
        public readonly Transform transform;
        public void SetActive(bool active) {}
        public GameObject(string name)=>transform=new(){name=name};
    }
}
namespace ZombieSurvivalRun
{
    enum WeaponType { Pistol,Rifle,Shotgun,Minigun }
    partial class AimRig
    {
        readonly Transform transform=new();
        Transform spine=new(),head=new(), chest, clavicleLeft, clavicleRight, upperRight, forearmRight, Muzzle;
        Quaternion sampledChest,sampledClavicleLeft,sampledClavicleRight,sampledUpperRight,sampledForearmRight,sampledRightHand;
        Transform weaponSocket=new();
        readonly ZSRUpperBodyAim upperAim=new();
        bool hero=true,sampledUpperBody=true,moving=true,walking;
        Motion sampledMotion, outgoingMotion;
        Motion motion=Motion.Fire;
        float aimTime=.55f,recoil=.057f,breathPhase, retractedDistance;
        float steeringRoll,steeringHeading,legWeight,walkBlend,surgeLean;
        Vector3 aimPoint;
        Vector3 socketPosition;
        Quaternion socketRest=Quaternion.identity,sampledSpine=Quaternion.identity,sampledHead=Quaternion.identity;
        Transform supportUpper,supportLower,supportHand;
        Vector3 supportPoint;
        Quaternion supportRotation,sampledSupportUpper,sampledSupportLower,sampledSupportHand;
        float supportWeight;
        bool sampledSupport;
        bool firing,shotPending,hasItemClips=true;
        float flashTime,kick,barrelSpeed,actionSpeed,age,blend,blendDuration;
        Transform barrelRotor,muzzleFlash;
        sealed class Graph { public bool IsValid()=>false; }
        sealed class Clip { public double GetTime()=>0;public void SetTime(double value) {} }
        readonly Graph graph=new();
        readonly Clip currentPose=new(),previousPose=new();
        static bool IsShooting(Motion value)=>value==Motion.Fire||value==Motion.WalkFire;
        static void Need(bool ok,string message){if(!ok)throw new Exception(message);}
        sealed class Infected
        {
            public ZombieType Kind;
            public ZSRInfectedMotion Movement;
        }
        readonly Infected infected = new();
        Transform footLeft, footRight;
        float leftSide, swingWeight, trailingArm, lastArmTarget;
        bool armSampled;

        public void CheckCrossing()
        {
            hero=false;
            spine.parent=transform;
            chest=new(){parent=spine};
            head.parent=chest;
            supportUpper=new(){parent=chest};
            upperRight=new(){parent=chest};
            footLeft=new(){parent=transform};
            footRight=new(){parent=transform};
            motion=Motion.Move;
            transform.localRotation=Quaternion.AngleAxis(173f,Vector3.up);
            transform.localScale=Vector3.one*1.3f;
            sampledChest=sampledSupportUpper=sampledUpperRight=Quaternion.identity;
            foreach(var kind in Enum.GetValues<ZombieType>())
            foreach(float side in new[]{-1f,1f})
            {
                infected.Kind=kind;
                infected.Movement.Reset(kind);
                leftSide=side;
                armSampled=false;
                swingWeight=1f;
                Quaternion start=Quaternion.identity;
                for(int i=0;i<=20;i++)
                {
                    RestoreSampledPose();
                    footLeft.localPosition=new Vector3(side*(10-i)*.01f,0,.5f);
                    ApplyInfectedPose(1f/60f);
                    if(i==0)start=chest.localRotation;
                    Need(Quaternion.Angle(start,chest.localRotation)<.1f,"Chest reversed at crossover");
                    float reach=Vector3.Dot(upperRight.forward,transform.up);
                    float opposite=Vector3.Dot(supportUpper.forward,transform.up);
                    if(kind==ZombieType.Crawler)
                        Need(Math.Abs(reach)+Math.Abs(opposite)<.001f,"Crawler support moved");
                    else Need(reach>.05f&&opposite<-.05f&&side*chest.localRotation.V.Y>0f,"Wrong arm or chest side");
                }
            }
            foreach (var kind in Enum.GetValues<ZombieType>())
            foreach (int hz in new[] {20,30,60,120})
            {
                infected.Kind=kind;
                infected.Movement.Reset(kind);
                motion=Motion.Move;
                armSampled=false;
                swingWeight=1f;
                float limit=infected.Movement.CounterSwing(.5f).y;
                float initialTurn=0f;
                for(int frame=0;frame<=hz;frame++)
                {
                    RestoreSampledPose();
                    footLeft.localPosition=new Vector3(.1f,0,frame==0 ? .5f : -.5f);
                    ApplyInfectedPose(1f/hz);
                    if(kind==ZombieType.Crawler)
                    {
                        Need(!armSampled,"Crawler hand support affected");
                        continue;
                    }
                    float turn=chest.localRotation.V.Y;
                    if(frame==0) initialTurn=turn;
                    if(frame==1) Need(Math.Abs(turn)<Math.Abs(initialTurn),"Chest snapped on reversal");
                    if(frame==hz) Need(Math.Abs(turn+initialTurn)<.0001f,"Chest failed to reverse");
                    if(frame==0) Need(Math.Abs(trailingArm-limit)<.001f,"Pooled arm impulse");
                    if(frame==1) Need(trailingArm>-limit && trailingArm<limit,"Rigid or frozen arm reversal");
                    Need(Math.Abs(trailingArm)<=limit+.001f,"Arm overshoot");
                    if(frame==hz) Need(Math.Abs(trailingArm+limit)<.01f,"Arm never settled");
                }
                motion=Motion.Attack;
                for(int i=0;i<hz/5;i++) { RestoreSampledPose(); ApplyInfectedPose(1f/hz); }
                Need(Quaternion.Angle(upperRight.localRotation,Quaternion.identity)<.1f,"Swing carried into reach");
            }
            Console.WriteLine("ARM LAG PASS: 7 kinds x 20/30/60/120 Hz, reversal, settling, reach and crawler support.");
            Console.WriteLine("CROSSOVER PASS: 7 infected, both rig orientations, 21 foot gaps each. Extracted pose and restore, stand-in joints.");
        }

        public void Check(int hz)
        {
            spine.parent=transform;head.parent=spine;
            weaponSocket.parent=new Transform{parent=spine};
            sampledHead=Quaternion.AngleAxis(5,Vector3.right);
            float dt=1f/hz;
            for(int frame=0;frame<hz*60;frame++)
            {
                RestoreSampledPose();
                Need(Quaternion.Angle(head.localRotation,sampledHead)<.08f,"Head restored before sparse sampling");
                Need(Quaternion.Angle(spine.localRotation,sampledSpine)<.08f,"Spine restored before sparse sampling");
                float time=frame/(float)hz;
                walking=(frame/(hz*2))%2==0;
                motion=walking?Motion.WalkFire:Motion.Fire;
                steeringRoll=MathF.Sin(time*3)*13;steeringHeading=MathF.Cos(time*2)*32;
                transform.localRotation=Quaternion.AngleAxis(steeringHeading,Vector3.up);
                aimPoint=new Vector3(MathF.Sin(time*7)*20,MathF.Cos(time*3)*8,15);
                recoil=frame%7==0?.105f:0f;
                ApplySteering();
                ApplyUpperBodyAim(dt);
                Need(Quaternion.Angle(head.localRotation,sampledHead)<24f,"Bounded head compensation, no accumulation");
                Need(Quaternion.Angle(spine.localRotation,sampledSpine)<65f,"Bounded combined turning/aiming pose");
            }
            aimTime=recoil=0;moving=false;
            steeringRoll=steeringHeading=0;transform.localRotation=Quaternion.identity;
            for(int i=0;i<hz*3;i++){RestoreSampledPose();ApplyUpperBodyAim(dt);}
            Need(Quaternion.Angle(head.localRotation,sampledHead)<.08f,"Head returns to authored pose after aim");
            Need(Quaternion.Angle(spine.localRotation,sampledSpine)<.30f,"Only subtle idle breathing remains");
            motion=Motion.Death;RestoreSampledPose();ApplyUpperBodyAim(dt);
            Need(Quaternion.Angle(spine.localRotation,sampledSpine)<.08f,"Death is not overridden by aiming");
            Console.WriteLine($"UPPER RIG PASS {hz} Hz: 60 s combined lane banking/heading/rapid aim/recoil, restored sparse tracks, bounded neck/shoulders, neutral recovery and untouched death. Scene/rotation stand-ins.");
        }
        public void CheckSocket(int hz)
        {
            var hand=new Transform();weaponSocket.parent=hand;
            socketPosition=new Vector3(.012f,.037f,.022f);
            socketRest=Quaternion.AngleAxis(8,Vector3.right);
            for(int frame=0;frame<hz*10;frame++)
            {
                float t=frame/(float)hz;
                hand.localRotation=Quaternion.AngleAxis(MathF.Sin(t*8)*2.4f,Vector3.forward)*
                    Quaternion.AngleAxis(MathF.Cos(t*8)*2.8f,Vector3.right);
                hand.localPosition=new Vector3(MathF.Sin(t*8)*.014f,1.4f+MathF.Cos(t*16)*.025f,0);
                weaponSocket.localPosition=socketPosition;
                var rest=hand.rotation*socketRest;
                aimPoint=weaponSocket.position+(rest*Vector3.forward)*10;aimTime=.7f;
                ApplyAim();
                Need(Quaternion.Angle(rest,weaponSocket.rotation)<.08f,"Aiming must preserve authored running roll");
                Need(weaponSocket.localPosition==socketPosition,"Keep calibrated wrist mount offset");
                aimPoint=weaponSocket.position+new Vector3(6,4,10);
                ApplyAim();
                Need(Quaternion.Angle(rest,weaponSocket.rotation)<1.08f,"Fine aim must not flatten carry motion");
                aimTime=0;ApplyAim();
                Need(Quaternion.Angle(weaponSocket.localRotation,socketRest)<.08f,"No-target wrist rotation follows animation");
            }
            Console.WriteLine($"WEAPON SOCKET PASS {hz} Hz: real ApplyAim preserves running roll, wrist mount offset, no-target motion and at most one degree of fine correction. Scene/rotation stand-ins.");
        }
        static AimRig RecoilRig(WeaponType weapon)
        {
            var rig=new AimRig();rig.spine.parent=rig.transform;rig.head.parent=rig.spine;
            rig.weaponSocket.parent=new Transform{parent=rig.spine};
            rig.recoil=rig.aimTime=0;rig.motion=Motion.Move;rig.ConfigureWeapon(weapon);
            return rig;
        }
        public static void CheckTorsoAcquisition()
        {
            var tracking = RecoilRig(WeaponType.Rifle);
            var firing = RecoilRig(WeaponType.Rifle);
            tracking.steeringRoll = firing.steeringRoll = -3f;
            Vector3 target = new Vector3(1f, 0f, 16f);
            tracking.TrackAim(target);
            firing.Fire(target);
            firing.recoil = 0f;
            tracking.ApplySteering();
            firing.ApplySteering();
            tracking.ApplyUpperBodyAim(1f / 60f);
            firing.ApplyUpperBodyAim(1f / 60f);
            Need(Quaternion.Angle(tracking.spine.rotation, firing.spine.rotation) < .24f,
                "A routine new shot must not snap the steering torso to a fresh target");
            Console.WriteLine("TORSO AIM PASS: a routine fresh shot leaves the filtered steering pose intact.");
        }
        public static void CheckLastRoundRecoil(int hz,WeaponType weapon)
        {
            float dt=1f/hz;
            var ordinary=RecoilRig(weapon);var last=RecoilRig(weapon);var neutral=RecoilRig(weapon);
            ordinary.Fire(Vector3.forward*10);last.Fire(Vector3.forward*10);last.Reload(1.35f);neutral.Reload(1.35f);
            ordinary.ApplyUpperBodyAim(dt);last.ApplyUpperBodyAim(dt);neutral.ApplyUpperBodyAim(dt);
            float shotPitch=Quaternion.Angle(neutral.spine.rotation,ordinary.spine.rotation);
            float lastPitch=Quaternion.Angle(neutral.spine.rotation,last.spine.rotation);
            Need(shotPitch>.5f,$"{weapon}/{hz}: ordinary shot applies physical spine recoil");
            Need(Math.Abs(lastPitch-shotPitch)<.08f,$"{weapon}/{hz}: last Fire+Reload applies ordinary-shot recoil ({lastPitch} vs {shotPitch} degrees)");
            foreach(bool medkit in new[]{false,true})
            {
                var item=RecoilRig(weapon);var noImpulse=RecoilRig(weapon);
                item.Fire(Vector3.forward*10);item.UseItem(medkit);noImpulse.UseItem(medkit);
                item.ApplyUpperBodyAim(dt);noImpulse.ApplyUpperBodyAim(dt);
                Need(Math.Abs(Quaternion.Angle(item.spine.rotation,noImpulse.spine.rotation)-shotPitch)<.08f,
                    $"{weapon}/{hz}: an immediate item does not erase the existing physical impulse");
                for(int frame=0;frame<hz;frame++)
                {
                    item.DecayRecoil(dt);item.RestoreSampledPose();item.ApplyUpperBodyAim(dt);
                    noImpulse.RestoreSampledPose();noImpulse.ApplyUpperBodyAim(dt);
                }
                Need(item.recoil==0&&Quaternion.Angle(item.spine.rotation,noImpulse.spine.rotation)<.08f,
                    $"{weapon}/{hz}: item recovery has no stale recoil or accumulated pose");
            }
            last.Die();last.RestoreSampledPose();last.ApplyUpperBodyAim(dt);
            Need(Quaternion.Angle(last.spine.localRotation,last.sampledSpine)<.08f&&
                Quaternion.Angle(last.head.localRotation,last.sampledHead)<.08f,$"{weapon}/{hz}: death ignores remaining impulse");
            var disabled=RecoilRig(weapon);disabled.Fire(Vector3.forward*10);disabled.hero=false;disabled.ApplyUpperBodyAim(dt);
            Need(Quaternion.Angle(disabled.spine.localRotation,disabled.sampledSpine)<.08f,$"{weapon}/{hz}: nonhero guard ignores recoil");
            var noWeapon=RecoilRig(weapon);noWeapon.Fire(Vector3.forward*10);noWeapon.weaponSocket=null;noWeapon.ApplyUpperBodyAim(dt);
            Need(Quaternion.Angle(noWeapon.spine.localRotation,noWeapon.sampledSpine)<.08f,$"{weapon}/{hz}: missing weapon guard ignores recoil");
            Console.WriteLine($"LAST ROUND RECOIL PASS {weapon} {hz} Hz: actual Fire+Reload/UseItem/Die and ApplyUpperBodyAim, ordinary/last pitch {shotPitch:F3}/{lastPitch:F3} deg, preserved impulse, item recovery, no accumulation and death/nonhero/missing-weapon guards. Scene/rotation stand-ins, not native Animator/render.");
        }
        public void CheckSupport(int hz)
        {
            supportUpper=new Transform{localPosition=new(-.20f,1.50f,.12f)};
            supportLower=new Transform{parent=supportUpper,localPosition=new(0,-.28f,0)};
            supportHand=new Transform{parent=supportLower,localPosition=new(0,-.26f,0)};
            weaponSocket.parent=null;supportRotation=Quaternion.AngleAxis(25,Vector3.forward);
            float dt=1f/hz;
            foreach(var point in new[]{new Vector3(-.045f,.030f,-.035f),new Vector3(-.080f,.045f,.215f),new Vector3(-.080f,.045f,.245f),new Vector3(-.090f,.045f,.255f)})
            {
                supportPoint=point;supportWeight=0;motion=Motion.Fire;
                for(int frame=0;frame<hz*3;frame++)
                {
                    RestoreSupportPose();
                    float t=frame/(float)hz;
                    supportUpper.localRotation=Quaternion.AngleAxis(-20,Vector3.forward);
                    supportLower.localRotation=Quaternion.AngleAxis(-105,Vector3.right);
                    supportHand.localRotation=Quaternion.identity;
                    sampledSupportUpper=supportUpper.localRotation;sampledSupportLower=supportLower.localRotation;sampledSupportHand=supportHand.localRotation;sampledSupport=true;
                    weaponSocket.localPosition=new(.08f,1.35f,.25f);
                    weaponSocket.localRotation=Quaternion.AngleAxis(MathF.Sin(t*8)*2f,Vector3.forward);
                    ApplySupportGrip(dt);
                    Need(Math.Abs((supportLower.position-supportUpper.position).magnitude-.28f)<.0001f&&Math.Abs((supportHand.position-supportLower.position).magnitude-.26f)<.0001f,"Grip IK preserves arm lengths");
                    if(frame>hz/2)Need((supportHand.position-weaponSocket.TransformPoint(point)).magnitude<.002f,"Four support targets track weapon motion");
                }
                motion=Motion.Medkit;
                for(int i=0;i<hz;i++){RestoreSupportPose();ApplySupportGrip(dt);}
                Need(supportWeight==0,"Item frees the support hand");
                Need(Quaternion.Angle(supportUpper.localRotation,sampledSupportUpper)<.08f,"Released arm returns to sampled pose");
                motion=Motion.Fire;ApplySupportGrip(dt);motion=Motion.Death;RestoreSupportPose();ApplySupportGrip(dt);
                Need(supportWeight==0&&Quaternion.Angle(supportLower.localRotation,sampledSupportLower)<.08f,"Death never constrained to gun");
            }
            Console.WriteLine($"SUPPORT GRIP PASS {hz} Hz: real ApplySupportGrip, four targets, wrist following, fixed lengths, restored pose, item release and immediate death release. Scene/rotation stand-ins, unit scale.");
        }

        static Vector3 ReadVector(JsonElement value)=>new(value[0].GetSingle(),value[1].GetSingle(),value[2].GetSingle());
        static Quaternion ReadRotation(JsonElement value)=>new(){V=new(value[0].GetSingle(),value[1].GetSingle(),value[2].GetSingle(),value[3].GetSingle())};
        void LoadPose(JsonElement pose,Dictionary<string,Transform> bones,float unitScale)
        {
            foreach(var bone in pose.GetProperty("bones").EnumerateArray())
            {
                var node=bones[bone.GetProperty("name").GetString()];
                node.localPosition=ReadVector(bone.GetProperty("position"))/unitScale;
                node.localRotation=ReadRotation(bone.GetProperty("rotation"));
                node.localScale=ReadVector(bone.GetProperty("scale"));
            }
        }
        void CheckShotRays(JsonElement[] poses, Dictionary<string,Transform> bones, WeaponType weapon, int mods,
            ref int shots, ref float maxError, ref float maxGrip, ref float maxRenderedError)
        {
            spine=bones["Spine"];chest=bones["Chest"];head=bones["Head"];
            clavicleLeft=bones["ClavicleL"];clavicleRight=bones["ClavicleR"];upperRight=bones["UpperArmR"];forearmRight=bones["ForearmR"];
            footLeft=bones["FootL"];footRight=bones["FootR"];legWeight=1f;
            leftSide=Mathf.Sign(transform.InverseTransformVector(footLeft.position-footRight.position).x);
            var tip=MuzzleOffset(weapon);
            var mount=new ZSRWorkshop(weapon,tip);
            tip.z+=mount.Extension(mods);
            ConfigureWeapon(weapon);
            if((mods&8)!=0)kick*=ZSRWorkshop.Brake;
            Muzzle=new Transform{parent=weaponSocket,localPosition=tip};
            foreach(var pose in poses)
            {
                int frame=pose.GetProperty("frame").GetInt32();
                if(frame>83&&frame<219) continue;
                foreach(float heading in new[]{-5f,0f,5f})
                foreach(float wholeBodyBank in new[]{-3.5f,0f,3.5f})
                foreach(float side in new[]{-7.3f,-2f,0f,2f,7.3f})
                foreach(float depth in new[]{.61f,2f,10f,51.9f})
                foreach(float elevation in new[]{.85f,1.55f,3.2f})
                {
                    transform.localPosition=Vector3.zero;
                    transform.localRotation=Quaternion.AngleAxis(heading,Vector3.up) * Quaternion.AngleAxis(wholeBodyBank,Vector3.forward);
                    LoadPose(pose,bones,1);
                    sampledSpine=spine.localRotation;sampledChest=chest.localRotation;sampledHead=head.localRotation;
                    sampledClavicleLeft=clavicleLeft.localRotation;sampledClavicleRight=clavicleRight.localRotation;
                    sampledUpperRight=upperRight.localRotation;sampledForearmRight=forearmRight.localRotation;
                    sampledRightHand=weaponSocket.parent.localRotation;sampledUpperBody=true;
                    sampledSupportUpper=supportUpper.localRotation;sampledSupportLower=supportLower.localRotation;
                    sampledSupportHand=supportHand.localRotation;sampledSupport=true;
                    steeringHeading=heading;steeringRoll=wholeBodyBank;motion=Motion.Fire;
                    surgeLean=frame<219 && heading>0f ? 6f : 0f;
                    moving=true;breathPhase=retractedDistance=0;upperAim.Reset();walking=frame>=219;walkBlend=walking?1f:0f;supportWeight=1f;
                    Vector3 target=new(side,elevation,depth);
                    TrackAim(target);Fire(target);
                    Vector3 offset=target-Muzzle.position;
                    float along=Vector3.Dot(offset,Muzzle.forward);
                    float miss=Vector3.Cross(offset,Muzzle.forward).magnitude;
                    float angle=MathF.Atan2(miss,along)*Mathf.Rad2Deg;
                    float grip=(supportHand.position-weaponSocket.TransformPoint(supportPoint)).magnitude;
                    Need(along>0,$"Muzzle faces target at contact distance {weapon} frame {frame}, {target}, heading {heading}, projection {along}");
                    maxError=MathF.Max(maxError,angle);
                    maxGrip=MathF.Max(maxGrip,grip);
                    Need(angle<.015f && grip<.0001f,$"Release bore and palm: {weapon}, frame {frame}, {target}, angle {angle:F3} deg, grip {grip:F6} m");
                    Need(Quaternion.Angle(weaponSocket.localRotation,socketRest)<1.09f,"Shot keeps gun in right wrist");
                    if (shots % 11 == 0)
                    {
                        // Re-evaluate the sampled body before the pending shot gets its first render.
                        // A last round may have already set Reload at this point.
                        if (shots % 2 == 0) Reload(1.35f);
                        RestoreSupportPose();RestoreSampledPose();ApplySteering();
                        ApplyUpperBodyAim(1/30f);ApplyAim();ApplySupportGrip(1/30f);
                        var offsetAfterKick=target-Muzzle.position;
                        float pitchAfterKick=MathF.Atan2(Vector3.Cross(offsetAfterKick,Muzzle.forward).magnitude,
                            Vector3.Dot(offsetAfterKick,Muzzle.forward))*Mathf.Rad2Deg;
                        maxRenderedError=MathF.Max(maxRenderedError,pitchAfterKick);
                        Need(pitchAfterKick<.02f && Vector3.Dot(offsetAfterKick,Muzzle.forward)>0f,
                            $"Rendered flash stays on the forward ray after the impulse ({pitchAfterKick:F3} deg)");
                        Need(supportWeight==1f,"Last round keeps the supporting hand on its grip through first render");
                    }
                    shots++;
                }
            }
            foreach (var action in new[]{Motion.Reload, Motion.Throw, Motion.Medkit})
            {
                motion=Motion.Move;supportWeight=1f;retractedDistance=0f;Fire(new Vector3(7.3f,.85f,.61f));
                if(action==Motion.Reload) Reload(1.2f); else UseItem(action==Motion.Medkit);
                shotPending=false; aimTime=0f;
                for(int i=0;i<120;i++)
                {
                    RestoreSupportPose();RestoreSampledPose();ApplyUpperBodyAim(1/60f);ApplyAim();ApplySupportGrip(1/60f);DecayRecoil(1/60f);
                }
                Need(supportWeight==0f && retractedDistance==0f && upperAim.Angles.sqrMagnitude<.0001f,"Freed item/reload pose");
                Need(Quaternion.Angle(clavicleRight.localRotation,sampledClavicleRight)<.1f &&
                    Quaternion.Angle(upperRight.localRotation,sampledUpperRight)<.1f &&
                    Quaternion.Angle(forearmRight.localRotation,sampledForearmRight)<.1f,"All right arm additive channels returned");
            }
            Fire(new Vector3(-7.3f,.85f,.61f));Die();RestoreSupportPose();RestoreSampledPose();ApplyUpperBodyAim(1/30f);ApplySupportGrip(1/30f);
            Need(Quaternion.Angle(chest.localRotation,sampledChest)<.1f && Quaternion.Angle(clavicleLeft.localRotation,sampledClavicleLeft)<.1f &&
                Quaternion.Angle(weaponSocket.parent.localRotation,sampledRightHand)<.1f && supportWeight==0f,"Death uses authored chest, collars and hand");
        }
        public static void CheckWorkshop()
        {
            string manifest=Environment.GetEnvironmentVariable("ZSR_WORKSHOP_JSON");
            if(!string.IsNullOrEmpty(manifest))
            {
                var layout=new List<object>();
                foreach(var weapon in Enum.GetValues<WeaponType>())
                {
                    var tip=MuzzleOffset(weapon);
                    var mount=new ZSRWorkshop(weapon,tip);
                    var pieces=new List<object>();
                    for(int i=0;i<8;i++)
                    {
                        var (p,s)=mount.Part(i,0);
                        pieces.Add(new {anchor=new[]{p.x,p.y,p.z},scale=new[]{s.x,s.y,s.z}});
                    }
                    layout.Add(new {weapon=weapon.ToString().ToLowerInvariant(),pieces,span=mount.DisplayWidth,
                        maxLength=tip.z+mount.Extension(255)});
                }
                File.WriteAllText(manifest,JsonSerializer.Serialize(layout));
            }
            foreach(var weapon in Enum.GetValues<WeaponType>())
            for(int mods=0;mods<256;mods++)
            {
                var tip=MuzzleOffset(weapon);
                var mounts=new ZSRWorkshop(weapon,tip);
                float end=tip.z-.025f;
                for(int id=4;id>=2;--id)
                {
                    if((mods&(1<<id))==0)continue;
                    var (p,scale)=mounts.Part(id,mods);
                    Need(Math.Abs(p.z-end)<.00001f && Math.Abs(p.y-tip.y)<.00001f,"Barrel seating");
                    end+=scale.z*(id==2?.145f:id==3?.044f:.084f);
                }
                Need(Math.Abs(tip.z+mounts.Extension(mods)-end-.025f)<.00001f,"Flash clearance");
            }
            foreach(int hz in new[]{20,30,60,120})
            {
                float remaining=.105f;
                for(int frame=0;frame<hz;frame++)
                {
                    float before=remaining;
                    remaining=Mathf.MoveTowards(remaining,0f,ZSRUpperBodyAim.ReturnStep(remaining,1f/hz));
                    float expected=Math.Max(0,.107f*MathF.Exp(-22f*(frame+1)/hz)-.002f);
                    Need(remaining<=before && Math.Abs(remaining-expected)<.000001f,"Monotone stock recovery");
                }
            }
            for(int i=-100;i<=100;i++)
            {
                Vector3 stride=new(0,i*.007f,i*.011f);
                var left=ZSRUpperBodyAim.StepLoad(stride,1,0);
                var right=ZSRUpperBodyAim.StepLoad(-stride,1,0);
                Need(left.y*i>=0 && Math.Abs(left.x-right.x)<.001f&&Math.Abs(left.y+right.y)<.001f&&left.magnitude<1.6f,
                    "Bounded and mirrored gait");
            }
            Console.WriteLine("WORKSHOP PASS: 4 weapons x 256 masks, stack alignment, 25 mm flash clearance, stock return, mirrored stride.");
        }
        public static void CheckFbx(string path)
        {
            using var document=JsonDocument.Parse(File.ReadAllText(path));
            foreach(var model in document.RootElement.GetProperty("models").EnumerateArray())
            {
                int samples=0,shots=0;float worst=0f,maxError=0f,maxGrip=0f,maxRenderedError=0f;
                var poses=model.GetProperty("poses").EnumerateArray().ToArray();
                foreach(var weapon in Enum.GetValues<WeaponType>())
                foreach(float actorScale in new[]{.1f,1f,3f})
                foreach(float unitScale in new[]{.01f,1f,100f})
                {
                    var rig=new AimRig();
                    rig.transform.localPosition=new(8,2,-4);
                    rig.transform.localRotation=Quaternion.AngleAxis(37,Vector3.up);
                    rig.transform.localScale=Vector3.one*actorScale;
                    var instance=new Transform{name="FBX root",parent=rig.transform,localScale=Vector3.one*unitScale};
                    var bones=poses[0].GetProperty("bones").EnumerateArray().ToDictionary(
                        bone=>bone.GetProperty("name").GetString(),bone=>new Transform{name=bone.GetProperty("name").GetString()});
                    foreach(var bone in poses[0].GetProperty("bones").EnumerateArray())
                    {
                        var parent=bone.GetProperty("parent");
                        bones[bone.GetProperty("name").GetString()].parent=parent.ValueKind==JsonValueKind.Null?instance:bones[parent.GetString()];
                    }
                    rig.LoadPose(poses[0],bones,unitScale);
                    var grip=bones["WeaponGrip"];var barrel=bones["WeaponForward"];var hand=bones["HandR"];
                    var duplicate = new Transform { name = "HandL", parent = instance };
                    var index = IndexBones(instance.GetComponentsInChildren<Transform>(true));
                    Need(index["HandL"] == bones["HandL"] && index["HandL"] != duplicate,
                        "A later duplicate bone cannot replace the original support hand");
                    rig.AttachWeapon(grip,barrel,hand,weapon,index);
                    rig.ConfigureWeapon(weapon);
                    Need((rig.weaponSocket.position-grip.position).magnitude/actorScale<.0001f,"First authored pose calibrates wrist mount at marker");
                    Need(Vector3.Dot(rig.weaponSocket.forward,(barrel.position-grip.position).normalized)>.99999f,"First-pose barrel direction preserved");
                    Need((rig.weaponSocket.lossyScale-Vector3.one*actorScale).magnitude/actorScale<.0001f,"Imported FBX units cancelled by socket scale");
                    var mount=rig.socketPosition;
                    foreach(var pose in poses)
                    {
                        rig.RestoreSupportPose();rig.LoadPose(pose,bones,unitScale);
                        rig.sampledSupportUpper=rig.supportUpper.localRotation;
                        rig.sampledSupportLower=rig.supportLower.localRotation;
                        rig.sampledSupportHand=rig.supportHand.localRotation;rig.sampledSupport=true;
                        float upper=(rig.supportLower.position-rig.supportUpper.position).magnitude;
                        float lower=(rig.supportHand.position-rig.supportLower.position).magnitude;
                        rig.aimTime=0;rig.ApplyAim();
                        Need((rig.weaponSocket.localPosition-mount).magnitude<.0001f,"Authored wrist mount does not drift between samples");
                        Need(Quaternion.Angle(rig.weaponSocket.localRotation,rig.socketRest)<.08f,"Socket follows sampled hand orientation");
                        rig.motion=Motion.Fire;rig.supportWeight=1;
                        var target=rig.weaponSocket.TransformPoint(rig.supportPoint);
                        var shoulder=rig.supportUpper.position;
                        bool reachable=(target-shoulder).magnitude<upper+lower-Math.Min(upper,lower)*.0201f&&
                            (target-shoulder).magnitude>Math.Abs(upper-lower)+Math.Min(upper,lower)*.0201f;
                        rig.ApplySupportGrip(1f/60);
                        float error=(rig.supportHand.position-target).magnitude/actorScale;
                        Need(Math.Abs((rig.supportLower.position-shoulder).magnitude-upper)/actorScale<.0001f&&
                            Math.Abs((rig.supportHand.position-rig.supportLower.position).magnitude-lower)/actorScale<.0001f,"FBX arm segment lengths preserved under imported/actor scales");
                        if(reachable){Need(error<.0003f,$"Reachable FBX support target reached: {model.GetProperty("name").GetString()} {weapon} frame {pose.GetProperty("frame").GetInt32()}, actor {actorScale}, units {unitScale}, error {error}, upper/lower {upper}/{lower}");worst=Math.Max(worst,error);}
                        rig.motion=Motion.Death;rig.RestoreSupportPose();rig.ApplySupportGrip(1f/60);
                        Need(rig.supportWeight==0&&Quaternion.Angle(rig.supportUpper.localRotation,rig.sampledSupportUpper)<.08f,"FBX sampled arm restored and released on death");
                        int frame=pose.GetProperty("frame").GetInt32();
                        Motion action=frame>=199&&frame<=216?Motion.Throw:frame>=171&&frame<=194?Motion.Medkit:
                            frame>=85&&frame<=114?Motion.Reload:Motion.Fire;
                        if(action!=Motion.Fire)
                        {
                            rig.motion=action;rig.supportWeight=1f;
                            for(int tick=0;tick<8;tick++){rig.RestoreSupportPose();rig.ApplySupportGrip(1f/60);}
                            Need(rig.supportWeight==0&&Quaternion.Angle(rig.supportHand.localRotation,rig.sampledSupportHand)<.08f,"FBX item/reload hand returns to authored sample after grip release");
                        }
                        samples++;
                    }
                    if(actorScale==1f && unitScale==1f)
                        foreach(int mods in new[]{0,255})
                            rig.CheckShotRays(poses,bones,weapon,mods,ref shots,ref maxError,ref maxGrip,ref maxRenderedError);
                }
                Console.WriteLine($"FBX AIM {model.GetProperty("name").GetString()}: {shots} releases, positive muzzle-to-target projection for all, release ray <= {maxError:F4} deg, support palm <= {maxGrip*1000:F3} mm, first recoil pose muzzle-to-center angle <= {maxRenderedError:F2} deg.");
                Console.WriteLine($"FBX GRIP PASS {model.GetProperty("name").GetString()}: {samples} pose/weapon/actor/import-unit cases; first-pose marker and barrel calibration, wrist following, fixed segments, reachable target error <= {worst*1000:F3} mm, item/reload/death restore. SHA256 {model.GetProperty("sha256").GetString()}. Blender FBX poses with scene/rotation stand-ins; no native Unity import/Animator/render validation.");
            }
        }
    }
}
static class UpperRigProbe
{
    static void Main(string[] args){ZombieSurvivalRun.AimRig.CheckWorkshop();new ZombieSurvivalRun.AimRig().CheckCrossing();ZombieSurvivalRun.AimRig.CheckTorsoAcquisition();foreach(int hz in new[]{20,30,60,120}){new ZombieSurvivalRun.AimRig().Check(hz);new ZombieSurvivalRun.AimRig().CheckSocket(hz);new ZombieSurvivalRun.AimRig().CheckSupport(hz);foreach(var weapon in Enum.GetValues<ZombieSurvivalRun.WeaponType>())ZombieSurvivalRun.AimRig.CheckLastRoundRecoil(hz,weapon);}if(args.Length>0)ZombieSurvivalRun.AimRig.CheckFbx(args[0]);}
}
