using UnityEngine;

namespace ZombieSurvivalRun
{
    /// <summary>Transfers weight into a cut. A bent support knee leaves reach for the
    /// planted boot; the other boot is picked up and placed toward the next push.</summary>
    internal sealed class ZSRStrideContacts
    {
        readonly Transform pelvis, actor;
        readonly float hipWidth, sideSign;
        readonly ZSRFootPlant left, right;
        float previousSpeed, drop, cut, weightShift;
        bool pelvisAdjusted;
        Vector3 sampledPelvis;
        internal float Stance { get; private set; }
        internal bool LeftSupported { get; private set; }
        internal bool RightSupported { get; private set; }

        internal ZSRStrideContacts(Transform leftAnkle, Transform rightAnkle, Transform pelvis, Transform actor)
        {
            this.pelvis = pelvis;
            this.actor = actor;
            float span = Vector3.Dot(rightAnkle.parent.parent.position - leftAnkle.parent.parent.position,
                actor.rotation * Vector3.right);
            sideSign = Mathf.Sign(span);
            hipWidth = Mathf.Abs(span);
            left = new ZSRFootPlant(leftAnkle, actor);
            right = new ZSRFootPlant(rightAnkle, actor);
        }

        internal void Restore()
        {
            left.Restore();
            right.Restore();
            if (pelvisAdjusted) pelvis.localPosition = sampledPelvis;
            pelvisAdjusted = false;
        }

        internal void Reset()
        {
            Restore();
            left.Reset();
            right.Reset();
            previousSpeed = drop = cut = weightShift = 0f;
            LeftSupported = RightSupported = false;
        }

        internal void Apply(float phase, float authoredStance, float pavement, float sideways, float phaseTravel, float dt)
        {
            if (dt <= 0f) return;
            float acceleration = (sideways - previousSpeed) / dt;
            previousSpeed = sideways;
            float load = Mathf.Clamp01(Mathf.Max(Mathf.Abs(sideways) / 2.4f, Mathf.Abs(acceleration) / 7f));
            cut = Mathf.MoveTowards(cut, Mathf.Clamp01((Mathf.Abs(acceleration) - 1.4f) / 4.3f), dt * 6.5f);
            float cycleRate = phaseTravel / dt;
            float stepSpeed = Mathf.Abs(sideways);
            // A forward-facing shuffle transfers support earlier. Otherwise one boot
            // must span the entire lane change while the other leg swings past it.
            float lateralWindow = .30f * cycleRate / Mathf.Max(.01f, stepSpeed);
            Stance = Mathf.Min(authoredStance - cut * .15f, lateralWindow);
            float landingLead = Mathf.Clamp(sideways * Stance / Mathf.Max(.01f, cycleRate) * .5f +
                acceleration * .006f, -.18f, .18f);
            float rightPhase = Mathf.Repeat(phase + .5f, 1f);
            LeftSupported = left.BeginStep(phase, Stance);
            RightSupported = right.BeginStep(rightPhase, Stance);
            Vector3 side = actor.rotation * Vector3.right;
            side.y = 0f;
            side = side.normalized * sideSign;
            // Bring the pelvis over the supporting boot on a cut. Ease the
            // transfer when both feet are in flight so a reversal never snaps
            // the trunk, and leave the actual hero position input-controlled.
            float supportSide = LeftSupported == RightSupported ? 0f : RightSupported ? 1f : -1f;
            weightShift = Mathf.MoveTowards(weightShift, supportSide * load * .014f, dt * .20f);
            sampledPelvis = pelvis.localPosition;
            pelvisAdjusted = true;
            pelvis.localPosition += pelvis.parent.InverseTransformVector(side * weightShift);
            float travel = pavement * dt;
            // Keep each supporting boot within reach of its hip on a diagonal cut.
            float requiredDrop = Mathf.Max(LeftSupported ? left.PrepareSupport(travel) : 0f,
                RightSupported ? right.PrepareSupport(travel) : 0f);
            // Absorb the cut with the legs. Add only the drop needed to reach
            // a planted sole when a step asks for more than the normal dip.
            float targetDrop = Mathf.Max(.060f * load, requiredDrop);
            float settleSpeed = targetDrop < drop ? .26f : requiredDrop > drop ? 1.15f : .85f;
            drop = Mathf.MoveTowards(drop, targetDrop, dt * settleSpeed);
            pelvis.localPosition -= pelvis.parent.InverseTransformVector(Vector3.up * drop);
            bool leftSupport = LeftSupported, rightSupport = RightSupported;
            float leftLift = SwingLift(phase, authoredStance, left.StepStance);
            float rightLift = SwingLift(rightPhase, authoredStance, right.StepStance);
            Vector3 a = left.Target(phase, left.StepStance, leftLift, landingLead);
            Vector3 b = right.Target(rightPhase, right.StepStance, rightLift, landingLead);
            // Put the airborne shoe on its own side. During single support the
            // grounded target stays put; during flight the feet share the adjustment.
            float width = Vector3.Dot(b-a, side);
            Vector3 correction = side * (Mathf.Clamp(width, .65f * hipWidth, 1.6f * hipWidth) - width);
            if (!leftSupport) a -= correction * (rightSupport ? 1f : .5f);
            if (!rightSupport) b += correction * (leftSupport ? 1f : .5f);
            left.Place(a, leftSupport, leftLift);
            right.Place(b, rightSupport, rightLift);
        }

        float SwingLift(float phase, float originalStance, float stepStance)
        {
            float weightTransfer = Mathf.Clamp01((originalStance - stepStance) / .15f);
            float lift = weightTransfer * .06f * Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(stepStance, originalStance, phase)) *
                (1f - Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(originalStance, originalStance + .15f, phase)));
            return drop + lift;
        }
    }

    /// <summary>Tracks the supporting patch of one boot on the moving pavement.
    /// Rotates the two original leg segments around their joints without scaling them.</summary>
    internal sealed class ZSRFootPlant
    {
        readonly Transform thigh, shin, ankle, actor;
        readonly Vector3 heelLocal, ballLocal;
        readonly float maxOffset, soleClearance, legReach;
        Vector3 previousHeel, previousBall, releaseOffset, appliedOffset, supportTarget;
        Quaternion sampledThigh, sampledShin, sampledAnkle;
        bool restorePose, planted;
        float previousPhase;
        bool phaseKnown;
        internal float StepStance { get; private set; }

        internal ZSRFootPlant(Transform foot, Transform actor)
        {
            this.actor = actor;
            ankle = foot;
            shin = foot.parent;
            thigh = shin.parent;
            float footScale = Mathf.Max(.001f, (foot.position - actor.position).y / .095f);
            soleClearance = .006f * footScale;
            heelLocal = foot.InverseTransformPoint(foot.position -
                (actor.forward * .073f + actor.up * .085f) * footScale);
            ballLocal = foot.InverseTransformPoint(foot.position +
                (actor.forward * .163f - actor.up * .085f) * footScale);
            float upper = (shin.position - thigh.position).magnitude, lower = (foot.position - shin.position).magnitude;
            legReach = upper + lower - Mathf.Min(upper, lower) * .02f;
            maxOffset = (upper + lower) * .42f;
        }

        internal void Restore()
        {
            if (!restorePose) return;
            thigh.localRotation = sampledThigh;
            shin.localRotation = sampledShin;
            ankle.localRotation = sampledAnkle;
            restorePose = false;
        }

        internal void Reset()
        {
            Restore();
            planted = false;
            phaseKnown = false;
            releaseOffset = appliedOffset = Vector3.zero;
        }

        internal bool BeginStep(float phase, float desiredStance)
        {
            // A longer next stance must not replant a foot already recovering
            // through the air when steering is released or Walk fades in.
            if (!phaseKnown || phase < previousPhase) StepStance = desiredStance;
            else StepStance = Mathf.Min(StepStance, desiredStance);
            previousPhase = phase;
            phaseKnown = true;
            return phase < StepStance;
        }

        internal float PrepareSupport(float roadTravel)
        {
            // Track the same sole patch across both ends of a heel-to-toe roll.
            Vector3 heel = ankle.TransformPoint(heelLocal), ball = ankle.TransformPoint(ballLocal);
            bool onHeel = heel.y + previousHeel.y <= ball.y + previousBall.y;
            Vector3 offset = planted ? (onHeel ? previousHeel - heel : previousBall - ball) +
                Vector3.back * roadTravel : appliedOffset;
            offset.y = 0f;
            // Once support is established the patch is a road-space anchor.
            // Capping its offset relative to the *changing authored pose*
            // dragged an otherwise reachable foot during Run/Walk blends.
            // Reach is constrained below by the original two bone lengths.
            if (!planted) offset = Vector3.ClampMagnitude(offset, maxOffset);
            // The run and walk takes lift off at different times in a blended pose.
            offset.y = actor.position.y + soleClearance - Mathf.Min(heel.y, ball.y);
            supportTarget = ankle.position + offset;
            Vector3 toTarget = supportTarget - thigh.position;
            float verticalReach = Mathf.Sqrt(Mathf.Max(0f, legReach * legReach -
                toTarget.x * toTarget.x - toTarget.z * toTarget.z));
            return Mathf.Clamp(-toTarget.y - verticalReach, 0f, legReach * .28f);
        }

        internal Vector3 Target(float legPhase, float stance, float lift, float lead)
        {
            if (legPhase < stance) return supportTarget;
            if (planted) releaseOffset = appliedOffset;
            float swing = Mathf.Clamp01((legPhase - stance) / (1f - stance));
            float release = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, swing * 2.5f));
            Vector3 target = ankle.position + releaseOffset * (1f - release) + Vector3.up * lift +
                Vector3.right * (lead * Mathf.SmoothStep(0f, 1f, swing));
            // Quaternion interpolation between Run and Walk can dip a free
            // sole beneath either authored contact plane. Preserve its sampled
            // roll while keeping that recovering boot above the pavement too.
            float sole = Mathf.Min(ankle.TransformPoint(heelLocal).y, ankle.TransformPoint(ballLocal).y);
            target.y = Mathf.Max(target.y, ankle.position.y + actor.position.y + soleClearance - sole);
            return target;
        }

        internal void Place(Vector3 target, bool support, float lift)
        {
            Vector3 before = ankle.position;
            Vector3 offset = target - before;
            if (offset.sqrMagnitude > .00000001f &&
                ZSRArmReach.Solve(thigh.position, shin.position, before, target, out var knee, out var end))
            {
                sampledThigh = thigh.localRotation;
                sampledShin = shin.localRotation;
                sampledAnkle = ankle.localRotation;
                restorePose = true;
                Quaternion footOrientation = ankle.rotation;
                thigh.rotation = Quaternion.FromToRotation(shin.position - thigh.position, knee - thigh.position) * thigh.rotation;
                shin.rotation = Quaternion.FromToRotation(ankle.position - shin.position, end - shin.position) * shin.rotation;
                ankle.rotation = footOrientation;
            }
            appliedOffset = ankle.position - before;
            appliedOffset.y -= lift;
            previousHeel = ankle.TransformPoint(heelLocal);
            previousBall = ankle.TransformPoint(ballLocal);
            planted = support;
        }
    }
}
