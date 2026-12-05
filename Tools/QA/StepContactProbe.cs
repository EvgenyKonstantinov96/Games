using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using ZombieSurvivalRun;
using N = System.Numerics;

partial class BodySteering
{
    public Transform transform;
    readonly bool dead = false;
    float strideHeading, lateralLean;
    readonly HeadObserver bundled = new();
    sealed class HeadObserver { public void SetSteering(float roll) { } }
}

class StepContactProbe
{
    class Model
    {
        public string name { get; set; }
        public string sha256 { get; set; }
        public float[][] bind { get; set; }
        public float[][][] run { get; set; }
        public float[][][] walk { get; set; }
    }

    readonly struct Pose
    {
        public readonly Vector3 pos;
        public readonly Quaternion rot;
        public Pose(float[] f) { pos = new(f[0], f[1], f[2]); rot = new(){ V = new N.Quaternion(f[3], f[4], f[5], f[6]) }; }
        Pose(Vector3 position, Quaternion rotation) { pos = position; rot = rotation; }
        public static Pose Mix(Pose a, Pose b, float t) =>
            new(Vector3.Lerp(a.pos, b.pos, t), Quaternion.Slerp(a.rot, b.rot, t));
        public void Set(Transform target) { target.localPosition = pos; target.localRotation = rot; }
    }

    static Pose Sample(float[][][] clip, float phase, int index)
    {
        float frame = phase * (clip.Length - 1);
        int start = Math.Min(clip.Length - 2, (int)frame);
        return Pose.Mix(new(clip[start][index]), new(clip[start+1][index]), frame - start);
    }

    sealed class Foot
    {
        readonly Transform ankle;
        readonly Vector3 heel, ball;
        Vector3 prevHeel, prevBall, drift;
        float previousPhase;
        bool planted;
        public float Worst { get; private set; }
        public int Contacts { get; private set; }
        public float MinHeight { get; private set; } = float.PositiveInfinity;
        public float MaxHeight { get; private set; } = float.NegativeInfinity;
        public Foot(Transform bone, Transform root)
        {
            ankle = bone;
            float scale = (bone.position - root.position).y / .095f;
            heel = bone.InverseTransformPoint(bone.position - (root.forward * .073f + root.up * .085f) * scale);
            ball = bone.InverseTransformPoint(bone.position + (root.forward * .163f - root.up * .085f) * scale);
        }
        public void Measure(bool contact, float pavement, float phase)
        {
            var a = ankle.TransformPoint(heel); var b = ankle.TransformPoint(ball);
            if(Math.Min(a.y,b.y)<-.010f)throw new Exception($"A virtual sole passed below the road, including its airborne phase: {Math.Min(a.y,b.y):F4}m at phase{phase:F3}");
            if(contact&&!planted&&Contacts>0&&phase>=previousPhase)
                throw new Exception("A released foot was replanted before its next heel cycle");
            if (contact)
            {
                float height = Math.Min(a.y, b.y);
                MinHeight = Math.Min(MinHeight, height);
                MaxHeight = Math.Max(MaxHeight, height);
            }
            if (contact && planted)
            {
                var delta = (a.y + prevHeel.y < b.y + prevBall.y ? a - prevHeel : b - prevBall) + Vector3.forward * pavement;
                delta.y = 0f;
                drift += delta;
                Worst = Math.Max(Worst, drift.magnitude);
            }
            else { drift = Vector3.zero; if (contact) Contacts++; }
            planted = contact;
            previousPhase=phase;
            prevHeel = a; prevBall = b;
        }
    }

    static (float drift,int contacts,float dodge,float low,float high,float drop,float dropSpeed,FootSpacingProbe.Summary spacing) Replay(Model model, int hero, float courseSpeed, int hz, string scenario, float phase)
    {
        var root = new Transform();
        var bones = new Transform[7];
        int[] parent = {-1,0,1,2,0,4,5};
        for (int i=0; i<bones.Length; i++)
        {
            bones[i] = new Transform {parent=parent[i]<0 ? root : bones[parent[i]]};
            new Pose(model.bind[i]).Set(bones[i]);
        }
        var presentation = new BodySteering {transform=root};
        var gap = new FootSpacingProbe(root,bones[2],bones[3],bones[5],bones[6]);
        var feet = new[]{new Foot(bones[3],root), new Foot(bones[6],root)};
        var contacts = new ZSRStrideContacts(bones[3],bones[6],bones[0],root);
        bool rapid=scenario is "rapidCut" or "walkReverse" or "surgeReverse" or "releaseReverse";
        bool slowMode=scenario is "walk" or "walkReverse";
        float dt = 1f/hz, walkBlend = slowMode
            ? ZSRHeroGait.WalkBlend(ZSRHeroGait.SurfaceSpeed(courseSpeed)*ZSRRunPace.WalkScale,0f,true) : 0f;
        bool steering = scenario=="changes" || scenario=="surgeCut" || scenario=="steadyCut";
        float startX=scenario=="steadyCut" ? -2.9f : 0f;
        float velocity = 0, x = startX, dodge = 0, previousLateral = 0;
        float commandedTarget=startX, commandedDirection=0f;
        float lowestHip = 0, priorDrop = 0, maxDropSpeed = 0;
        var pace = new ZSRRunPace();
        for (int tick=0; tick<hz*5; tick++)
        {
            if (steering && scenario!="steadyCut" && tick==hz) pace.TryChange(scenario=="changes" ? ZSRPace.Walk : ZSRPace.Surge);
            pace.Advance(dt);
            float scale = scenario switch { "walk" or "walkReverse"=>ZSRRunPace.WalkScale, "surge" or "surgeReverse"=>ZSRRunPace.SurgeScale,
                "changes" or "surgeCut"=>pace.Scale,_=>1f };
            float pavement = ZSRHeroGait.SurfaceSpeed(courseSpeed)*scale;
            float target = scenario=="steadyCut" ? (tick<hz ? startX : tick<13*hz/4 ? 2.9f : startX) :
                steering ? (tick<hz ? 0f : tick<5*hz/2 ? 2.9f : tick<4*hz ? -2.9f : 0f) : 0f;
            float previousX=x;
            // A recorded hold is released on reaching its requested side; it
            // does not generate alternating key presses around an overshoot.
            if(target!=commandedTarget) {commandedTarget=target;commandedDirection=Math.Sign(target-x);}
            if((target-x)*commandedDirection<=0f)commandedDirection=0f;
            if(rapid)
            {
                float seconds=tick*dt;
                int beat=(int)MathF.Floor(seconds/.25f);
                commandedDirection=(beat%2==0?1f:-1f);
                if(scenario=="releaseReverse"&&seconds-beat*.25f>=.20f)commandedDirection=0f;
            }
            x = ZSRHeroGait.MoveHeldLaterally(x,commandedDirection,ref velocity,ZSRHeroGait.LateralLimit(hero,pavement),dt,4.3f);
            float lateral = (x-previousX)/dt;
            if (steering && tick>=hz && x>=startX+2.121f && dodge==0f) dodge=(tick-hz+1)*dt;
            root.localPosition = Vector3.right*x;
            presentation.SetLateralLean(lateral,(lateral-previousLateral)/dt,pavement,dt);
            previousLateral=lateral;
            float yaw=MathF.Atan2(root.forward.x,root.forward.z)*Mathf.Rad2Deg;
            float roll=MathF.Asin(Vector3.Dot(root.rotation*Vector3.right,Vector3.up))*Mathf.Rad2Deg;
            if (Math.Abs(yaw)>5.001f || Math.Abs(roll)>3.501f) throw new Exception("Excess root swivel or bank");
            walkBlend=Mathf.MoveTowards(walkBlend,ZSRHeroGait.WalkBlend(pavement,lateral,
                slowMode || steering && (pace.Mode==ZSRPace.Walk || pace.Scale<.999f)),dt/.14f);
            float phaseTravel=ZSRHeroGait.PhaseAdvance(hero,pavement,lateral,walkBlend,dt);
            phase=Mathf.Repeat(phase+phaseTravel,1f);
            contacts.Restore();
            for(int i=0; i<bones.Length; i++)
                Pose.Mix(Sample(model.run,phase,i),Sample(model.walk,phase,i),walkBlend).Set(bones[i]);
            float stance=ZSRHeroGait.ContactStance(hero,walkBlend);
            float[] length = new float[4];
            for (int side=0;side<2;side++)
            {
                float a=(bones[side*3+2].position-bones[side*3+1].position).magnitude;
                float b=(bones[side*3+3].position-bones[side*3+2].position).magnitude;
                length[side*2]=a; length[side*2+1]=b;
            }
            float sampledHip = bones[0].position.y;
            contacts.Apply(phase,stance,pavement,lateral,phaseTravel,dt);
            gap.Measure(dt);
            float drop = sampledHip - bones[0].position.y;
            lowestHip = Math.Max(lowestHip,drop);
            if (tick>0) maxDropSpeed = Math.Max(maxDropSpeed,Math.Abs(drop-priorDrop)*hz);
            priorDrop=drop;
            for (int side=0;side<2;side++)
            {
                float a=length[side*2],b=length[side*2+1];
                var foot=feet[side];
                float legPhase=Mathf.Repeat(phase+side*.5f,1f);
                if (Math.Abs(a-(bones[side*3+2].position-bones[side*3+1].position).magnitude)>.0001f ||
                    Math.Abs(b-(bones[side*3+3].position-bones[side*3+2].position).magnitude)>.0001f)
                    throw new Exception("Stretched leg");
                foot.Measure(side==0?contacts.LeftSupported:contacts.RightSupported,pavement*dt,legPhase);
            }
        }
        return(feet.Max(f=>f.Worst),feet.Sum(f=>f.Contacts),dodge,feet.Min(f=>f.MinHeight),feet.Max(f=>f.MaxHeight),lowestHip,maxDropSpeed,gap.Result);
    }

    static void Main(string[] args)
    {
        foreach (int hz in new[] {20, 30, 60, 120})
        foreach (int direction in new[] {-1, 1})
        foreach (float heldSeconds in new[] {.05f, .35f})
        {
            float dt = 1f / hz;
            var steer = new BodySteering {transform=new Transform()};
            const float pavement = 4.86f;
            float x = 0f, lateral = 0f, velocity = 0f;
            for (int i = 0; i < Math.Max(1, (int)MathF.Round(hz * heldSeconds)); i++)
            {
                float previous = x;
                x = ZSRHeroGait.MoveHeldLaterally(x, direction, ref velocity, 2.8f, dt, 4.3f);
                float stepVelocity = (x - previous) / dt;
                steer.SetLateralLean(stepVelocity, (stepVelocity - lateral) / dt, pavement, dt);
                lateral = stepVelocity;
            }
            float before = -direction * (steer.transform.rotation * Vector3.right).y;
            steer.SetLateralLean(0f, -lateral / dt, pavement, dt);
            for (int i = 0; i < hz; i++)
            {
                float after = -direction * (steer.transform.rotation * Vector3.right).y;
                if (after < -1e-6f || after > before + 1e-6f)
                    throw new Exception("Recovery after release banked away from the input or increased the tilt");
                before = after;
                steer.SetLateralLean(0f, 0f, pavement, dt);
            }
            if (Math.Abs((steer.transform.rotation * Vector3.right).y) > 1e-5f)
                throw new Exception("Pose failed to settle upright");
        }
        Console.WriteLine("POSE PASS: sixteen mirrored short and long holds return upright after release without an opposite tilt.");
        var models=JsonSerializer.Deserialize<Model[]>(File.ReadAllText(args[0]));
        foreach(var model in models)
        foreach(string scenario in new[]{"run","walk","surge","changes","surgeCut","steadyCut","rapidCut","walkReverse","surgeReverse","releaseReverse"})
        {
            var gap = new FootSpacingProbe.Summary();
            string worstCase="";
            float worst=0, dodge=0, drop=0, dropSpeed=0, low=float.PositiveInfinity, high=float.NegativeInfinity; int contacts=0;
            foreach(float road in new[]{11.7f,17.08f,21.68f})
            foreach(int hz in new[]{20,30,60,120})
            foreach(float phase in scenario is "run" or "walk" or "surge" ? new[]{.07f} : new[]{.02f,.14f,.26f,.38f,.50f,.62f,.74f,.86f,.98f})
            {
                var trace=Replay(model,model.name=="Eva"?1:0,road,hz,scenario,phase);
                gap.Include(trace.spacing);
                if(trace.drift>worst) {worst=trace.drift;worstCase=$"course {road}, {hz}Hz, initial phase {phase}";}
                dodge=Math.Max(dodge,trace.dodge);contacts+=trace.contacts;
                low=Math.Min(low,trace.low); high=Math.Max(high,trace.high);
                drop=Math.Max(drop,trace.drop);dropSpeed=Math.Max(dropSpeed,trace.dropSpeed);
            }
            Console.WriteLine($"SOLE REPLAY {model.name} {scenario}: {contacts} plant entries; max accumulated horizontal slip {worst*1000:F3} mm; support height {low*1000:F1}..{high*1000:F1} mm; dodge {dodge:F3}s; hip lowering up to {drop*1000:F1} mm (peak {dropSpeed:F2} m/s); fixed bone lengths.");
            Console.WriteLine("WORST CONTACT INPUT: "+worstCase);
            Console.WriteLine($"FOOTWORK {model.name} {scenario}: ankle width {gap.MinAnkleWidth:F3}..{gap.MaxAnkleWidth:F3}m, knee width ≥{gap.MinKneeWidth:F3}m, sole/shin axes ≥{gap.MinSoleDistance:F3}/{gap.MinShinDistance:F3}m, maximum crossing {gap.LongestCrossSeconds:F3}s, core overlap {gap.LongestCoreOverlapSeconds:F3}s.");
            if (gap.LongestCrossSeconds > 0f || gap.LongestCoreOverlapSeconds > 0f ||
                gap.MinShinDistance < .06f || gap.MaxWidthHipRatio > 1.82f)
                throw new Exception("Crossing, overlapping, or excessively wide shuffle");
            if (!float.IsFinite(worst) || contacts==0 || ((scenario=="changes" || scenario=="surgeCut" || scenario=="steadyCut") && dodge<=0f) || dodge>1.3f || worst>.050f || low<-.010f || high>.020f || drop>.26f || dropSpeed>1.16f) throw new Exception("Foot replay bounds");
        }
    }
}
