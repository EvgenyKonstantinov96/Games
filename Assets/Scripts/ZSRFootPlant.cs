using UnityEngine;

namespace ZombieSurvivalRun
{
    /// <summary>Transfers weight into a cut. A bent support knee leaves reach for the
    /// planted boot; the other boot is picked up and placed toward the next push.</summary>
    internal sealed class ZSRStrideContacts
    {
        readonly Transform pelvis;
        readonly ZSRFootPlant left, right;
        float previousSpeed, drop, cut;
        bool lowered;
        Vector3 sampledPelvis;
        internal float Stance { get; private set; }

        internal ZSRStrideContacts(Transform leftAnkle, Transform rightAnkle, Transform pelvis, Transform actor)
        {
            this.pelvis = pelvis;
            left = new ZSRFootPlant(leftAnkle, actor);
            right = new ZSRFootPlant(rightAnkle, actor);
        }

        internal void Restore()
        {
            left.Restore();
            right.Restore();
            if (lowered) pelvis.localPosition = sampledPelvis;
            lowered = false;
        }

        internal void Reset()
        {
            Restore();
            left.Reset();
            right.Reset();
            previousSpeed = drop = cut = 0f;
        }

        internal void Apply(float phase, float authoredStance, float pavement, float sideways, float dt)
        {
            if (dt <= 0f) return;
            float acceleration = (sideways - previousSpeed) / dt;
            previousSpeed = sideways;
            float load = Mathf.Clamp01(Mathf.Max(Mathf.Abs(sideways) / 2.4f, Mathf.Abs(acceleration) / 7f));
            cut = Mathf.MoveTowards(cut, Mathf.Clamp01((Mathf.Abs(acceleration) - 1.4f) / 4.3f), dt * 6.5f);
            float landingLead = Mathf.Clamp(acceleration * .010f, -.16f, .16f);
            Stance = authoredStance - cut * .15f;
            float rightPhase = Mathf.Repeat(phase + .5f, 1f);
            float travel = pavement * dt;
            // Keep each supporting boot within reach of its hip on a diagonal cut.
            float requiredDrop = Mathf.Max(phase < Stance ? left.PrepareSupport(travel) : 0f,
                rightPhase < Stance ? right.PrepareSupport(travel) : 0f);
            float targetDrop = Mathf.Max(.135f * load, requiredDrop);
            float settleSpeed = targetDrop < drop ? .26f : requiredDrop > drop ? 1.15f : .85f;
            drop = Mathf.MoveTowards(drop, targetDrop, dt * settleSpeed);
            sampledPelvis = pelvis.localPosition;
            lowered = true;
            pelvis.localPosition -= pelvis.parent.InverseTransformVector(Vector3.up * drop);
            Place(left, phase, authoredStance, landingLead);
            Place(right, rightPhase, authoredStance, landingLead);
        }

        void Place(ZSRFootPlant foot, float phase, float originalStance, float lead)
        {
            float lift = cut * .06f * Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(Stance, originalStance, phase)) *
                (1f - Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(originalStance, originalStance + .15f, phase)));
            foot.Apply(phase, Stance, drop + lift, lead);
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
            releaseOffset = appliedOffset = Vector3.zero;
        }

        internal float PrepareSupport(float roadTravel)
        {
            // Track the same sole patch across both ends of a heel-to-toe roll.
            Vector3 heel = ankle.TransformPoint(heelLocal), ball = ankle.TransformPoint(ballLocal);
            bool onHeel = heel.y + previousHeel.y <= ball.y + previousBall.y;
            Vector3 offset = planted ? (onHeel ? previousHeel - heel : previousBall - ball) +
                Vector3.back * roadTravel : appliedOffset;
            offset.y = 0f;
            offset = Vector3.ClampMagnitude(offset, maxOffset);
            // The run and walk takes lift off at different times in a blended pose.
            offset.y = actor.position.y + soleClearance - Mathf.Min(heel.y, ball.y);
            supportTarget = ankle.position + offset;
            Vector3 toTarget = supportTarget - thigh.position;
            float verticalReach = Mathf.Sqrt(Mathf.Max(0f, legReach * legReach -
                toTarget.x * toTarget.x - toTarget.z * toTarget.z));
            return Mathf.Clamp(-toTarget.y - verticalReach, 0f, legReach * .28f);
        }

        internal void Apply(float legPhase, float stance, float lift, float lead)
        {
            bool support = legPhase < stance;
            Vector3 before = ankle.position;
            Vector3 offset;
            if (support)
                offset = supportTarget - before;
            else
            {
                if (planted) releaseOffset = appliedOffset;
                float swing = Mathf.Clamp01((legPhase - stance) / (1f - stance));
                float release = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, swing * 2.5f));
                offset = releaseOffset * (1f - release) + Vector3.right * (lead * Mathf.SmoothStep(0f, 1f, swing));
                offset.y += lift;
            }
            if (offset.sqrMagnitude > .00000001f &&
                ZSRArmReach.Solve(thigh.position, shin.position, before, before + offset, out var knee, out var end))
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
