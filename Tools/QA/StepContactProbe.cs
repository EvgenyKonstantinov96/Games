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
    ZSRSteeringPose steeringPose;
    readonly HeadObserver bundled = new();
    enum Motion { Run, Death }
    public int SteeringWrites => bundled.Writes;
    sealed partial class HeadObserver
    {
        Motion motion = Motion.Run;
        float steeringRoll;
        Transform transform, spine, head;
        public int Writes;
        public void SetSteering(float roll) { steeringRoll = roll; Writes++; }
        public (float, float, float) Measure(Transform root, float height)
        {
            transform = root;
            spine = new Transform { parent=root, localPosition = Vector3.up*(height*.55f) };
            head = new Transform { parent=spine, localPosition = Vector3.up*(height*.31f) };
            ApplySteering();
            return (spine.position.x, spine.TransformPoint(Vector3.up*(height*.22f)).x, head.position.x);
        }
    }
    public (float hip, float shoulder, float head) Markers(float height) => bundled.Measure(transform,height);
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
        readonly Transform ankle, root;
        Vector3 previousKnee;
        float previousBend;
        bool havePose;
        readonly Vector3 heel, ball;
        Vector3 prevHeel, prevBall, drift;
        float previousPhase;
        bool planted;
        public float LongitudinalSlip { get; private set; }
        public float LateralSlip { get; private set; }
        public int Contacts { get; private set; }
        public int SupportedIntervals { get; private set; }
        public float KneeSpeed { get; private set; }
        Vector3 authoredNormal, previousHinge;
        public float HingeError { get; private set; }
        public float HingeRate { get; private set; }

        public void SampleKnee()
        {
            Vector3 hip = ankle.parent.parent.position;
            authoredNormal = Vector3.Cross(ankle.position - hip, ankle.parent.position - hip);
        }

        public float BendRate { get; private set; }
        public float MaxBend { get; private set; }
        public float AnkleLift { get; private set; }
        public float MinHeight { get; private set; } = float.PositiveInfinity;
        public float MaxHeight { get; private set; } = float.NegativeInfinity;
        public Foot(Transform bone, Transform root)
        {
            ankle = bone;
            this.root = root;
            float scale = (bone.position - root.position).y / .095f;
            heel = bone.InverseTransformPoint(bone.position - (root.forward * .073f + root.up * .085f) * scale);
            ball = bone.InverseTransformPoint(bone.position + (root.forward * .163f - root.up * .085f) * scale);
        }
        public float SwingBendRate { get; private set; }
        public void Measure(bool contact, float pavement, float phase, float frame)
        {
            // A stable contact alone can conceal a knee snap at toe-off. Work
            // in the displayed body's frame and use actual presentation time.
            var knee = root.InverseTransformPoint(ankle.parent.position);
            var hip = root.InverseTransformPoint(ankle.parent.parent.position);
            var foot = root.InverseTransformPoint(ankle.position);
            float bend = Vector3.Angle(knee - hip, foot - knee);
            // Compare the solved knee hinge with the sampled one in the
            // plane normal to the new hip-to-ankle line.
            var axis = foot - hip;
            var hinge = Vector3.Cross(axis, knee - hip);
            var expected = Vector3.ProjectOnPlane(Quaternion.Inverse(root.rotation) * authoredNormal, axis);
            HingeError = Math.Max(HingeError, Vector3.Angle(expected, hinge));
            if (havePose)
            {
                HingeRate = Math.Max(HingeRate, Vector3.Angle(previousHinge, hinge) / frame);
                KneeSpeed = Math.Max(KneeSpeed, (knee - previousKnee).magnitude / frame);
                float rate = Math.Abs(bend - previousBend) / frame;
                BendRate = Math.Max(BendRate, rate);
                // Catch the free knee snapping forward as the other leg lands.
                if (!contact && !planted && previousPhase >= .40f && phase >= previousPhase && phase <= .80f)
                    SwingBendRate = Math.Max(SwingBendRate, rate);
            }
            previousHinge = hinge;
            previousBend = bend;
            previousKnee = knee;
            havePose = true;
            if (!contact)
            {
                MaxBend = Math.Max(MaxBend, bend);
                AnkleLift = Math.Max(AnkleLift, foot.y);
            }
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
                SupportedIntervals++;
                var delta = (a.y + prevHeel.y < b.y + prevBall.y ? a - prevHeel : b - prevBall) + Vector3.forward * pavement;
                delta.y = 0f;
                drift += delta;
                LongitudinalSlip = Math.Max(LongitudinalSlip, Math.Abs(drift.z));
                LateralSlip = Math.Max(LateralSlip, Math.Abs(drift.x));
            }
            else { drift = Vector3.zero; if (contact) Contacts++; }
            planted = contact;
            previousPhase=phase;
            prevHeel = a; prevBall = b;
        }
    }

    readonly record struct ReplayMetrics(float LongitudinalSlip, float LateralSlip, int Contacts, float Dodge,
        float Low, float High, float Drop, float DropSpeed, float HipSideSpeed, float AnkleSideSpeed,
        float SwitchAnkleSideSpeed, float KneeSpeed, float HingeError, float HingeRate, float BendRate, float PeakBend, float PeakAnkle,
        FootSpacingProbe.Summary Spacing);

    static readonly float[] FramePattern = { .61f, 1.26f, .83f, 1.37f, .96f, .72f, 1.25f };

    // Only measure free swing. The grounded ankle moves across the hero's
    // local frame at road speed during a cut even when the sole is stationary.
    sealed class SwingStats
    {
        double squaredSpeed, squaredAcceleration, rawSpeed, carriedSpeed;
        int loadSamples;
        public void AddLoad(float raw, float carried)
        {
            rawSpeed += raw * raw;
            carriedSpeed += carried * carried;
            loadSamples++;
        }
        int samples;
        public void Add(float speed, float previous, float frame)
        {
            float acceleration = (speed - previous) / frame;
            squaredSpeed += speed * speed;
            squaredAcceleration += acceleration * acceleration;
            samples++;
        }
        public float PeakFlex;
        public void Report(string name, string scenario)
        {
            if (scenario is "run" or "surge")
            {
                Console.WriteLine($"SWING FLEX {name} {scenario}: peak {PeakFlex:F1} deg/s during phases 0.40..0.80");
                if (!(PeakFlex > 100 && PeakFlex < 960))
                    throw new Exception($"Frozen or snapping knee on {name} {scenario}");
            }
            double source = Math.Sqrt(rawSpeed / loadSamples);
            double result = Math.Sqrt(carriedSpeed / loadSamples);
            if (!(result > .50 * source && result < source))
                throw new Exception($"Frozen or undamped torso load on {name} {scenario}");
            Console.WriteLine($"TORSO {name} {scenario} n={loadSamples}: RMS step rotation {source:F3} -> {result:F3} deg/s");
            double rmsSpeed = Math.Sqrt(squaredSpeed / samples);
            double rmsAcceleration = Math.Sqrt(squaredAcceleration / samples);
            if (samples == 0 || !double.IsFinite(rmsSpeed + rmsAcceleration))
                throw new Exception("Missing or invalid free-swing samples");
            if ((scenario == "run" && rmsAcceleration > 12) || (scenario == "surge" && rmsAcceleration > 22))
                throw new Exception($"Uneven lateral swing on {name} {scenario}");
            Console.WriteLine($"SWING {name} {scenario} n={samples} lateral rms speed={rmsSpeed:F3} m/s, accel={rmsAcceleration:F1} m/s2");
        }
    }

    static void CheckBounce(Model model)
    {
        int hero = model.name == "Eva" ? 1 : 0;
        float maxOriginal=0, maxFinal=0, worstRatio=0;
        foreach(float speed in new[]{9.72f,11.11f,13.61f,15.56f})
        foreach(int hz in new[]{20,30,60,120})
        {
            float support=ZSRHeroGait.ContactStance(hero,0,speed);
            float advance=ZSRHeroGait.PhaseAdvance(hero,speed,0,1f/hz);
            float prev=0, prevAdjusted=0, before=0, after=0;
            var hip=new Transform();
            for(int tick=0;tick<=hz*3;tick++)
            {
                float phase=Mathf.Repeat(tick*advance,1);
                Sample(model.run,phase,0).Set(hip);
                float y=hip.localPosition.y;
                float adjusted=y+ZSRStrideContacts.Cushion(hero,phase,support,ZSRHeroGait.SprintBlend(speed));
                if(tick>0)
                {
                    before=Math.Max(before,Math.Abs(y-prev)*hz);
                    after=Math.Max(after,Math.Abs(adjusted-prevAdjusted)*hz);
                }
                prev=y;prevAdjusted=adjusted;
            }
            worstRatio=Math.Max(worstRatio,after/before);
            maxOriginal=Math.Max(maxOriginal,before); maxFinal=Math.Max(maxFinal,after);
        }
        Console.WriteLine($"CUSHION {model.name}: 16 FBX run/surge cases, vertical hip peak {maxOriginal:F3} -> {maxFinal:F3} m/s before IK, worst ratio {worstRatio:F3}");
        if (!(worstRatio>0 && worstRatio<.8f)) throw new Exception("Run impact not softened on this rig");
    }

    static ReplayMetrics Replay(Model model, int hero, float courseSpeed, int hz, string scenario, float phase, bool irregular, SwingStats swing = null)
    {
        var path = new Transform();
        var root = new Transform {parent=path};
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
        float nominal = 1f/hz, walkBlend = slowMode
            ? ZSRHeroGait.WalkBlend(ZSRHeroGait.SurfaceSpeed(courseSpeed)*ZSRRunPace.WalkScale,true) : 0f;
        bool steering = scenario=="changes" || scenario=="surgeCut" || scenario=="steadyCut";
        var loadResponse = new ZSRUpperBodyAim();
        Vector2 priorInput = default, priorLoad = default;
        float startX=scenario=="steadyCut" ? -2.9f : 0f;
        var visible = new ZSRRunnerPresentation();
        visible.Reset(startX);
        float velocity = 0, x = startX, dodge = 0, previousDirection = 0;
        float commandedTarget=startX, commandedDirection=0f;
        float lowestHip = 0, priorDrop = 0, maxDropSpeed = 0;
        float hipSideSpeed = 0, ankleSideSpeed = 0, switchAnkleSideSpeed = 0;
        float previousHipSide = 0, previousLeftSide = 0, previousRightSide = 0;
        var pace = new ZSRRunPace();
        var clock = new ZSRFrameClock();
        float previousLeftSpeed = 0f, previousRightSpeed = 0f;
        bool freeLeft = false, freeRight = false;
        float wall = 0f, pressTime = -1f;
        for (int tick=0; (irregular ? wall < 5f : tick < hz*5); tick++)
        {
            float frame = nominal;
            if (irregular)
                frame = tick == hz+1 || tick == 3*hz+1 ? .140f : nominal * FramePattern[tick % FramePattern.Length];
            float dt = clock.Advance(frame);
            float inputStep = Math.Min(dt, frame);
            float seconds = irregular ? wall : tick * nominal;
            if (seconds >= 1f && pressTime < 0f)
            {
                pressTime = seconds;
                if (steering && scenario!="steadyCut")
                    pace.TryChange(scenario=="changes" ? ZSRPace.Walk : ZSRPace.Surge);
            }
            pace.Advance(dt);
            float scale = scenario switch { "walk" or "walkReverse"=>ZSRRunPace.WalkScale, "surge" or "surgeReverse"=>ZSRRunPace.SurgeScale,
                "changes" or "surgeCut"=>pace.Scale,_=>1f };
            float pavement = ZSRHeroGait.SurfaceSpeed(courseSpeed)*scale;
            float target = scenario=="steadyCut" ? (seconds<1f ? startX : seconds<3.25f ? 2.9f : startX) :
                steering ? (seconds<1f ? 0f : seconds<2.5f ? 2.9f : seconds<4f ? -2.9f : 0f) : 0f;
            float previousX=x;
            // A recorded hold is released on reaching its requested side; it
            // does not generate alternating key presses around an overshoot.
            if(target!=commandedTarget) {commandedTarget=target;commandedDirection=Math.Sign(target-x);}
            if((target-x)*commandedDirection<=0f)commandedDirection=0f;
            if(rapid)
            {
                int beat=(int)MathF.Floor(seconds/.25f);
                commandedDirection=(beat%2==0?1f:-1f);
                if(scenario=="releaseReverse"&&seconds-beat*.25f>=.20f)commandedDirection=0f;
            }
            x = ZSRHeroGait.MoveHeldLaterally(x,commandedDirection,ref velocity,ZSRHeroGait.LateralLimit(scale) * ZSRHeroGait.SideScale(hero),inputStep,4.3f);
            if (commandedDirection == 0f && x != previousX)
                throw new Exception("Hero root moved sideways after release");
            if (steering && pressTime>=0f && x>=startX+2.9f && dodge==0f) dodge=seconds+frame-pressTime;
            float previousVisible = visible.X;
            path.localPosition = Vector3.right * visible.Advance(x, inputStep);
            float lateralTravel = visible.X - previousVisible;
            presentation.SetLateralLean(lateralTravel/inputStep,pavement,inputStep);
            float yaw=MathF.Atan2(root.forward.x,root.forward.z)*Mathf.Rad2Deg;
            float roll=MathF.Asin(Vector3.Dot(root.rotation*Vector3.right,Vector3.up))*Mathf.Rad2Deg;
            if (Math.Abs(yaw)>5.501f || Math.Abs(roll)>3.501f) throw new Exception("Excess root swivel or bank");
            walkBlend=Mathf.MoveTowards(walkBlend,ZSRHeroGait.WalkBlend(pavement,
                slowMode || steering && (pace.Mode==ZSRPace.Walk || pace.Scale<.999f)),dt/.14f);
            float phaseTravel=ZSRHeroGait.PhaseAdvance(hero,pavement,walkBlend,dt);
            phase=Mathf.Repeat(phase+phaseTravel,1f);
            contacts.Restore();
            float runPosePhase=ZSRHeroGait.RunPosePhase(hero,phase,pavement);
            float rightPosePhase=ZSRHeroGait.RightPosePhase(hero,phase,pavement);
            for(int i=0; i<bones.Length; i++)
                Pose.Mix(Sample(model.run,i==0?phase:i>=4?rightPosePhase:runPosePhase,i),Sample(model.walk,phase,i),walkBlend).Set(bones[i]);
            float stance=ZSRHeroGait.ContactStance(hero,walkBlend,pavement);
            float[] length = new float[4];
            for (int side=0;side<2;side++)
            {
                float a=(bones[side*3+2].position-bones[side*3+1].position).magnitude;
                float b=(bones[side*3+3].position-bones[side*3+2].position).magnitude;
                length[side*2]=a; length[side*2+1]=b;
            }
            foreach (var foot in feet) foot.SampleKnee();
            float sampledHip = bones[0].position.y;
            contacts.Apply(hero,phase,stance,pavement,lateralTravel,phaseTravel,dt,inputStep);
            gap.Measure(dt);
            var stride = root.InverseTransformVector(bones[3].position - bones[6].position);
            var inputLoad = ZSRUpperBodyAim.StepLoad(stride,1f,walkBlend);
            var load = loadResponse.FollowStep(stride,1f,walkBlend,dt);
            if (tick > 0) swing?.AddLoad((inputLoad-priorInput).magnitude/frame,(load-priorLoad).magnitude/frame);
            priorInput = inputLoad;
            priorLoad = load;
            float drop = sampledHip - bones[0].position.y;
            lowestHip = Math.Max(lowestHip,drop);
            if (tick>0) maxDropSpeed = Math.Max(maxDropSpeed,Math.Abs(drop-priorDrop)/frame);
            priorDrop=drop;
            // Compare poses in the hero's own frame to remove intentional root motion.
            float hipSide = bones[0].localPosition.x;
            float leftSide = root.InverseTransformPoint(bones[3].position).x;
            float rightSide = root.InverseTransformPoint(bones[6].position).x;
            if (tick > 0)
            {
                if (swing != null)
                {
                    float l = (leftSide - previousLeftSide) / frame;
                    float r = (rightSide - previousRightSide) / frame;
                    if (tick > 2 && freeLeft && !contacts.LeftSupported) swing.Add(l, previousLeftSpeed, frame);
                    if (tick > 2 && freeRight && !contacts.RightSupported) swing.Add(r, previousRightSpeed, frame);
                    freeLeft = !contacts.LeftSupported;
                    freeRight = !contacts.RightSupported;
                    previousLeftSpeed = l;
                    previousRightSpeed = r;
                }
                float ankleSpeed = Math.Max(Math.Abs(leftSide - previousLeftSide), Math.Abs(rightSide - previousRightSide)) / frame;
                ankleSideSpeed = Math.Max(ankleSideSpeed, ankleSpeed);
                hipSideSpeed = Math.Max(hipSideSpeed, Math.Abs(hipSide - previousHipSide) / frame);
                if (commandedDirection != previousDirection) switchAnkleSideSpeed = Math.Max(switchAnkleSideSpeed, ankleSpeed);
            }
            previousHipSide = hipSide;
            previousLeftSide = leftSide;
            previousRightSide = rightSide;
            previousDirection = commandedDirection;
            for (int side=0;side<2;side++)
            {
                float a=length[side*2],b=length[side*2+1];
                var foot=feet[side];
                float legPhase=Mathf.Repeat(phase+side*.5f,1f);
                if (Math.Abs(a-(bones[side*3+2].position-bones[side*3+1].position).magnitude)>.0001f ||
                    Math.Abs(b-(bones[side*3+3].position-bones[side*3+2].position).magnitude)>.0001f)
                    throw new Exception("Stretched leg");
                foot.Measure(side==0?contacts.LeftSupported:contacts.RightSupported,pavement*dt,legPhase,frame);
            }
            wall += frame;
        }
        if (swing != null) swing.PeakFlex = Math.Max(swing.PeakFlex, feet.Max(f => f.SwingBendRate));
        if (hz >= 60 && feet.Any(foot => foot.Contacts < 3 || foot.SupportedIntervals < 2))
            throw new Exception($"Missing alternating ground contacts for {model.name} {scenario} at {hz} Hz.");
        if (scenario is "run" or "surge" && feet.Any(f => f.MaxBend < 107f || f.MaxBend > 127f ||
            f.AnkleLift < .49f || f.AnkleLift > .63f))
            throw new Exception($"Unbalanced swing recovery for {model.name} {scenario} at {hz} Hz.");
        return new ReplayMetrics(feet.Max(f => f.LongitudinalSlip), feet.Max(f => f.LateralSlip),
            feet.Sum(f => f.Contacts), dodge, feet.Min(f => f.MinHeight), feet.Max(f => f.MaxHeight),
            lowestHip, maxDropSpeed, hipSideSpeed, ankleSideSpeed, switchAnkleSideSpeed,
            feet.Max(f=>f.KneeSpeed), feet.Max(f=>f.HingeError), feet.Max(f=>f.HingeRate),
            feet.Max(f=>f.BendRate), feet.Max(f=>f.MaxBend), feet.Max(f=>f.AnkleLift), gap.Result);
    }

    // Rigid markers isolate the steering layer from the authored head bob.
    // Replay the same rotation hierarchy as the bundled hero, in metres.
    static void CheckBodyTransfer()
    {
        float maxReturn = 0, maxHeadSpeed = 0, maxHip = 0, maxShoulder = 0;
        int count = 0;
        foreach (float height in new[] { 1.81f, 1.94f })
        foreach (int hz in new[] { 20, 30, 60, 120 })
        foreach (int sign in new[] { -1, 1 })
        foreach (float scale in new[] { ZSRRunPace.WalkScale, 1f, ZSRRunPace.SurgeScale })
        foreach (bool reverse in new[] { false, true })
        {
            var steer = new BodySteering { transform = new Transform() };
            var visible = new ZSRRunnerPresentation();
            float dt = 1f/hz, x = 0, velocity = 0, previousHead = 0;
            int press = hz * 3 / 10;
            int release = reverse ? 2 * press : press;
            for (int i = 0; i < release + hz; i++)
            {
                float command = i < press ? sign : i < release ? -sign : 0;
                x = ZSRHeroGait.MoveHeldLaterally(x, command, ref velocity, ZSRHeroGait.LateralLimit(scale), dt, 4.3f);
                float previous = visible.X;
                steer.SetLateralLean((visible.Advance(x, dt)-previous)/dt, ZSRHeroGait.SurfaceSpeed(11.7f)*scale, dt);
                if (steer.transform.localPosition.y != 0f) throw new Exception("Bank lifted the road contact plane");
                var markers = steer.Markers(height);
                maxHip = Math.Max(maxHip, Math.Abs(markers.hip));
                maxShoulder = Math.Max(maxShoulder, Math.Abs(markers.shoulder));
                maxHeadSpeed = Math.Max(maxHeadSpeed, Math.Abs(markers.head - previousHead)/dt);
                if (i >= release) maxReturn = Math.Max(maxReturn, Math.Abs(markers.head));
                previousHead = markers.head;
            }
            if (Math.Abs(previousHead) > .0001f) throw new Exception("Lean did not return to centre");
            int settled = steer.SteeringWrites;
            for (int j = 0; j < 120; j++) steer.SetLateralLean(0f, 10f, dt);
            if (steer.SteeringWrites != settled) throw new Exception("Repeated writes after steering settled");
            count++;
        }
        Console.WriteLine("GROUND PASS: fixed ground plane, no steering writes over 120 settled frames per route.");
        // Budget the transfer around the centreline, independently of the path.
        if (!float.IsFinite(maxHeadSpeed + maxHip + maxShoulder + maxReturn) ||
            maxHip > .012f || maxShoulder < .035f || maxShoulder > .06f ||
            maxReturn > .075f || maxHeadSpeed > 2.1f)
            throw new Exception("Steering should shift shoulders without whipping the upper body");
        Console.WriteLine($"BODY TRANSFER: {count} steering-only routes, hip {maxHip*1000:F1} mm, shoulder {maxShoulder*1000:F1} mm, head after release {maxReturn*1000:F1} mm, peak relative head speed {maxHeadSpeed:F3} m/s.");
    }

    static void Main(string[] args)
    {
        CheckBodyTransfer();
        foreach (int hz in new[] {20, 30, 60, 120})
        foreach (int direction in new[] {-1, 1})
        foreach (float heldSeconds in new[] {.05f, .10f, .35f})
        {
            float dt = 1f / hz;
            var steer = new BodySteering {transform=new Transform()};
            var visible = new ZSRRunnerPresentation();
            float pavement = ZSRHeroGait.SurfaceSpeed(11.7f);
            float x = 0f, velocity = 0f;
            float lateralLimit = ZSRHeroGait.LateralLimit(1f);
            for (int i = 0; i < Math.Max(1, (int)MathF.Round(hz * heldSeconds)); i++)
            {
                float previous = visible.X;
                x = ZSRHeroGait.MoveHeldLaterally(x, direction, ref velocity, lateralLimit, dt, 4.3f);
                steer.SetLateralLean((visible.Advance(x, dt) - previous) / dt, pavement, dt);
            }
            float before = -direction * (steer.transform.rotation * Vector3.right).y;
            if (heldSeconds >= .10f)
            {
                float yaw = MathF.Atan2(steer.transform.forward.x, steer.transform.forward.z) * Mathf.Rad2Deg;
                if (yaw * direction < 2.5f || before < MathF.Sin(2.5f * Mathf.Deg2Rad))
                    throw new Exception($"Held sidestep at {hz} Hz for {heldSeconds}s: yaw {yaw * direction:F3}°, bank {MathF.Asin(before) * Mathf.Rad2Deg:F3}°");
            }
            for (int i = 0; i < hz; i++)
            {
                float previous = visible.X;
                steer.SetLateralLean((visible.Advance(x, dt) - previous) / dt, pavement, dt);
                float after = -direction * (steer.transform.rotation * Vector3.right).y;
                if (after < -1e-6f || ((i + 1) * dt > .12f && after > before + 1e-6f))
                    throw new Exception("Recovery after release banked the wrong way or failed to settle");
                before = after;
            }
            if (Math.Abs((steer.transform.rotation * Vector3.right).y) > 1e-5f)
                throw new Exception("Pose failed to settle upright");
        }
        Console.WriteLine("POSE PASS: 24 mirrored holds, visible bank/yaw by 100 ms, and smooth upright recovery.");
        // Inspect phase velocity on both sides of heel contact and toe-off.
        // A smooth road speed must not abruptly retime the pelvis and swing leg.
        float maxJump=0f;
        const float window=.0005f;
        foreach (int hero in new[]{0,1})
        for(int i=0;i<=113;i++)
        {
            float speed=1.5f+i*.125f;
            float Film(float phase) => ZSRHeroGait.RunPosePhase(hero,phase,speed);
            float toe=ZSRHeroGait.ContactStance(hero,0f,speed);
            if(Math.Abs(Film(toe)-ZSRHeroGait.RunStance(hero))>1e-5f || Math.Abs(ZSRHeroGait.RightPosePhase(hero,.5f+toe,speed)-.5f-ZSRHeroGait.RunStance(hero))>1e-5f ||
                Math.Abs(ZSRHeroGait.RightPosePhase(hero,.5f,speed)-.5f)>1e-5f)
                throw new Exception("Run clip moved off the authored contact keys");
            if(speed>9f && (Film(.5f+window)-Film(.5f-window))/(2f*window) > 1f)
                throw new Exception("Free leg accelerated at opposite heel strike");
            maxJump=Math.Max(maxJump,Math.Abs((Film(window)+Film(1f-window)-1f)/window));
            foreach(float join in new[]{toe,.5f,toe+.5f})
            {
                float jump=Math.Abs((Film(join+window)-2f*Film(join)+Film(join-window))/window);
                maxJump=Math.Max(maxJump,jump);
            }
            for(int sample=1;sample<=200;sample++)
            {
                float start=(sample-1)/200f, end=sample/200f;
                float rate=(Film(end)-Film(start))/(end-start);
                if(!float.IsFinite(rate)||rate<.25f||rate>2.45f)
                    throw new Exception("Run phase stalled or exceeded support speed");
            }
        }
        Console.WriteLine($"RUN CLIP: 228 hero/speed pairs, largest derivative change at contact {maxJump:F4}.");
        if(maxJump>.001f)throw new Exception("Run pose speed jumped abruptly at contact");
        bool irregular = args.Contains("--irregular");
        if (irregular) Console.WriteLine("IRREGULAR FRAME REPLAY: 30/60/120 Hz nominal, varied frame durations, two 140 ms stalls per run.");
        var models=JsonSerializer.Deserialize<Model[]>(File.ReadAllText(args[0]));
        foreach(var model in models) CheckBounce(model);
        foreach(var model in models)
        foreach(string scenario in new[]{"run","walk","surge","changes","surgeCut","steadyCut","rapidCut","walkReverse","surgeReverse","releaseReverse"})
        {
            var gap = new FootSpacingProbe.Summary();
            var swing = new SwingStats();
            string worstCase="", worstLateralCase="";
            float worst=0, lateralSlip=0, dodge=0, drop=0, dropSpeed=0, low=float.PositiveInfinity, high=float.NegativeInfinity;
            float hipSideSpeed=0, ankleSideSpeed=0, switchAnkleSideSpeed=0;
            float kneeSpeed=0, hingeError=0, hingeRate=0, bendRate=0, peakBend=0, peakAnkle=0;
            int contacts=0;
            foreach(float road in new[]{11.7f,17.08f,21.68f})
            foreach(int hz in irregular ? new[]{30,60,120} : new[]{20,30,60,120})
            foreach(float phase in scenario is "run" or "walk" or "surge" ? new[]{.07f} : new[]{.02f,.14f,.26f,.38f,.50f,.62f,.74f,.86f,.98f})
            {
                var trace=Replay(model,model.name=="Eva"?1:0,road,hz,scenario,phase,irregular,swing);
                gap.Include(trace.Spacing);
                if(trace.LongitudinalSlip>worst) {worst=trace.LongitudinalSlip;worstCase=$"course {road}, {hz}Hz, initial phase {phase}";}
                if (!float.IsFinite(trace.LateralSlip)) throw new Exception("Invalid lateral contact drift");
                if (trace.LateralSlip > lateralSlip)
                {
                    lateralSlip=trace.LateralSlip;
                    worstLateralCase=$"course {road}, {hz}Hz, initial phase {phase}";
                }
                dodge=Math.Max(dodge,trace.Dodge);contacts+=trace.Contacts;
                low=Math.Min(low,trace.Low); high=Math.Max(high,trace.High);
                drop=Math.Max(drop,trace.Drop);dropSpeed=Math.Max(dropSpeed,trace.DropSpeed);
                hipSideSpeed=Math.Max(hipSideSpeed,trace.HipSideSpeed);
                ankleSideSpeed=Math.Max(ankleSideSpeed,trace.AnkleSideSpeed);
                switchAnkleSideSpeed=Math.Max(switchAnkleSideSpeed,trace.SwitchAnkleSideSpeed);
                kneeSpeed=Math.Max(kneeSpeed,trace.KneeSpeed);
                hingeError=Math.Max(hingeError,trace.HingeError);
                hingeRate=Math.Max(hingeRate,trace.HingeRate);
                bendRate=Math.Max(bendRate,trace.BendRate);
                peakBend=Math.Max(peakBend,trace.PeakBend);
                peakAnkle=Math.Max(peakAnkle,trace.PeakAnkle);
            }
            swing.Report(model.name, scenario);
            Console.WriteLine($"SOLE REPLAY {model.name} {scenario}: {contacts} plant entries; max accumulated sole drift roadwise {worst*1000:F3} mm, sideways {lateralSlip*1000:F3} mm; support height {low*1000:F1}..{high*1000:F1} mm; 2.9 m dodge {dodge:F3}s; hip lowering up to {drop*1000:F1} mm (peak {dropSpeed:F2} m/s); fixed bone lengths.");
            Console.WriteLine("WORST ROADWISE CONTACT INPUT: "+worstCase);
            if (worstLateralCase.Length>0) Console.WriteLine("WORST LATERAL CONTACT INPUT: "+worstLateralCase);
            Console.WriteLine($"KNEE REPLAY {model.name} {scenario}: knee {kneeSpeed:F2} m/s, hinge {hingeError:F2} deg, {hingeRate:F0} deg/s, flexion rate {bendRate:F0} deg/s, swing peak {peakBend:F1} deg, ankle {peakAnkle:F3} m.");
            if (!float.IsFinite(hingeError + hingeRate) || hingeError > .5f)
                throw new Exception("Foot placement twisted a knee away from its sampled bend plane");
            if (!float.IsFinite(kneeSpeed) || !float.IsFinite(bendRate) || kneeSpeed > 19f || bendRate > 2600f)
                throw new Exception("Discontinuous knee travel during support or recovery");
            Console.WriteLine($"FOOTWORK {model.name} {scenario}: ankle width {gap.MinAnkleWidth:F3}..{gap.MaxAnkleWidth:F3}m, knee width ≥{gap.MinKneeWidth:F3}m, sole/shin axes ≥{gap.MinSoleDistance:F3}/{gap.MinShinDistance:F3}m, maximum crossing {gap.LongestCrossSeconds:F3}s, core overlap {gap.LongestCoreOverlapSeconds:F3}s.");
            Console.WriteLine($"POSE REPLAY {model.name} {scenario}: peak local hip sideways motion {hipSideSpeed:F2} m/s; ankle {ankleSideSpeed:F2} m/s, across input changes {switchAnkleSideSpeed:F2} m/s.");
            if (gap.LongestCrossSeconds > 0f || gap.LongestCoreOverlapSeconds > 0f ||
                gap.MinShinDistance < .06f || gap.MaxWidthHipRatio > 1.82f)
                throw new Exception("Crossing, overlapping, or excessively wide shuffle");
            if (scenario is "changes" or "surgeCut" or "steadyCut")
            {
                float maxDodgeTime = scenario == "changes" ? .57f : .41f;
                if (irregular) maxDodgeTime += .12f;
                if (dodge <= 0f || dodge > maxDodgeTime) throw new Exception("A held input did not cross a lane in time");
            }
            // Only a fast cut can exceed the lateral grip of a planted boot.
            // In Walk even a hard reversal must keep the sole on its patch.
            float lateralSlipLimit = scenario is "walkReverse" or "walk" or "run" or "surge" ? .002f : .010f;
            if (!float.IsFinite(worst) || contacts==0 || worst>.002f ||
                lateralSlip>lateralSlipLimit ||
                low<-.010f || high>.020f || drop>.26f || dropSpeed>1.16f)
                throw new Exception("Foot replay bounds");
            float switchSpeedLimit = scenario == "releaseReverse" ? 6.6f : 8f;
            if (!float.IsFinite(hipSideSpeed) || !float.IsFinite(ankleSideSpeed) ||
                hipSideSpeed > .75f || ankleSideSpeed > 10f || switchAnkleSideSpeed > switchSpeedLimit)
                throw new Exception("An abrupt change sent the hip or ankle too far sideways in one step");
        }
    }
}
