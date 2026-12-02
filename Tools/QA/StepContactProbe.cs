using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using ZombieSurvivalRun;
using N = System.Numerics;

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
        public void Measure(bool contact, float pavement)
        {
            var a = ankle.TransformPoint(heel); var b = ankle.TransformPoint(ball);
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
            prevHeel = a; prevBall = b;
        }
    }

    static (float drift,int contacts,float dodge,float low,float high) Replay(Model model, int hero, float courseSpeed, int hz, string scenario, float phase)
    {
        var root = new Transform();
        var bones = new Transform[7];
        int[] parent = {-1,0,1,2,0,4,5};
        for (int i=0; i<bones.Length; i++)
        {
            bones[i] = new Transform {parent=parent[i]<0 ? root : bones[parent[i]]};
            new Pose(model.bind[i]).Set(bones[i]);
        }
        var feet = new[]{new Foot(bones[3],root), new Foot(bones[6],root)};
        var contacts = new ZSRStrideContacts(bones[3],bones[6],bones[0],root);
        float dt = 1f/hz, walkBlend = scenario=="walk" ? 1f : 0f;
        float heading = 0, velocity = 0, x = 0, dodge = 0;
        var pace = new ZSRRunPace();
        for (int tick=0; tick<hz*5; tick++)
        {
            if (scenario=="changes" && tick==hz) pace.TryChange(ZSRPace.Walk);
            pace.Advance(dt);
            float scale = scenario switch { "walk"=>ZSRRunPace.WalkScale, "surge"=>ZSRRunPace.SurgeScale,
                "changes"=>pace.Scale,_=>1f };
            float pavement = ZSRHeroGait.SurfaceSpeed(courseSpeed)*scale;
            float target = scenario=="changes" ? (tick<hz ? 0f : tick<2*hz ? 2.9f : tick<3*hz ? -2.9f : 0f) : 0f;
            float previousX=x;
            x = ZSRHeroGait.MoveLaterally(x,target,ref velocity,ZSRHeroGait.LateralLimit(hero,pavement),dt);
            float lateral = (x-previousX)/dt;
            if (scenario=="changes" && tick>=hz && x>=1.61f && dodge==0f) dodge=(tick-hz+1)*dt;
            heading = Mathf.Lerp(heading,ZSRHeroGait.Heading(lateral,pavement),1f-Mathf.Exp(-dt*12f));
            root.localPosition=Vector3.right*x;
            root.localRotation=Quaternion.AngleAxis(heading,Vector3.up);
            walkBlend=Mathf.MoveTowards(walkBlend,ZSRHeroGait.WalkBlend(pavement,lateral,
                scenario=="walk" || scenario=="changes" && pace.Mode==ZSRPace.Walk),dt/.14f);
            phase=Mathf.Repeat(phase+ZSRHeroGait.PhaseAdvance(hero,pavement,lateral,walkBlend,dt),1f);
            contacts.Restore();
            for(int i=0; i<bones.Length; i++)
                Pose.Mix(Sample(model.run,phase,i),Sample(model.walk,phase,i),walkBlend).Set(bones[i]);
            float stance=Mathf.Lerp(hero==1?.41f:.40f,.65f,walkBlend);
            float[] length = new float[4];
            for (int side=0;side<2;side++)
            {
                float a=(bones[side*3+2].position-bones[side*3+1].position).magnitude;
                float b=(bones[side*3+3].position-bones[side*3+2].position).magnitude;
                length[side*2]=a; length[side*2+1]=b;
            }
            contacts.Apply(phase,stance,pavement,lateral,dt);
            for (int side=0;side<2;side++)
            {
                float a=length[side*2],b=length[side*2+1];
                var foot=feet[side];
                float legPhase=Mathf.Repeat(phase+side*.5f,1f);
                if (Math.Abs(a-(bones[side*3+2].position-bones[side*3+1].position).magnitude)>.0001f ||
                    Math.Abs(b-(bones[side*3+3].position-bones[side*3+2].position).magnitude)>.0001f)
                    throw new Exception("Stretched leg");
                foot.Measure(legPhase<contacts.Stance,pavement*dt);
            }
        }
        return(feet.Max(f=>f.Worst),feet.Sum(f=>f.Contacts),dodge,feet.Min(f=>f.MinHeight),feet.Max(f=>f.MaxHeight));
    }

    static void Main(string[] args)
    {
        var models=JsonSerializer.Deserialize<Model[]>(File.ReadAllText(args[0]));
        foreach(var model in models)
        foreach(string scenario in new[]{"run","walk","surge","changes"})
        {
            float worst=0, dodge=0, low=float.PositiveInfinity, high=float.NegativeInfinity; int contacts=0;
            foreach(float road in new[]{11.7f,17.08f,21.68f})
            foreach(int hz in new[]{20,30,60,120})
            foreach(float phase in scenario=="changes" ? new[]{.02f,.14f,.26f,.38f,.50f,.62f,.74f,.86f,.98f} : new[]{.07f})
            {
                var trace=Replay(model,model.name=="Eva"?1:0,road,hz,scenario,phase);
                worst=Math.Max(worst,trace.drift);dodge=Math.Max(dodge,trace.dodge);contacts+=trace.contacts;
                low=Math.Min(low,trace.low); high=Math.Max(high,trace.high);
            }
            Console.WriteLine($"SOLE REPLAY {model.name} {scenario}: {contacts} plant entries; max accumulated horizontal slip {worst*1000:F1} mm; support height {low*1000:F1}..{high*1000:F1} mm; dodge {dodge:F3}s; fixed bone lengths.");
            if (!float.IsFinite(worst) || contacts==0 || dodge>1.3f || worst>.050f) throw new Exception("Foot replay bounds");
        }
    }
}
