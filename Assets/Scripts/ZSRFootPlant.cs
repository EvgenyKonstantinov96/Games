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
            float targetDrop = .135f * load;
            drop = Mathf.MoveTowards(drop, targetDrop, dt * (targetDrop > drop ? .85f : .26f));
            cut = Mathf.MoveTowards(cut, Mathf.Clamp01((Mathf.Abs(acceleration) - 1.4f) / 4.3f), dt * 6.5f);
            float landingLead = Mathf.Clamp(acceleration * .010f, -.16f, .16f);
            Stance = authoredStance - cut * .15f;
            sampledPelvis = pelvis.localPosition;
            lowered = true;
            pelvis.localPosition -= pelvis.parent.InverseTransformVector(Vector3.up * drop);
            Place(left, phase, authoredStance, pavement, landingLead, dt);
            Place(right, Mathf.Repeat(phase + .5f, 1f), authoredStance, pavement, landingLead, dt);
        }

        void Place(ZSRFootPlant foot, float phase, float originalStance, float pavement, float lead, float dt)
        {
            float lift = cut * .06f * Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(Stance, originalStance, phase)) *
                (1f - Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(originalStance, originalStance + .15f, phase)));
            foot.Apply(phase, Stance, pavement * dt, drop + lift, lead);
        }
    }

    /// <summary>Tracks the supporting patch of one boot on the moving pavement.
    /// Rotates the two original leg segments around their joints without scaling them.</summary>
    internal sealed class ZSRFootPlant
    {
        readonly Transform thigh, shin, ankle;
        readonly Vector3 heelLocal, ballLocal;
        readonly float maxOffset;
        Vector3 previousHeel, previousBall, releaseOffset, appliedOffset;
        Quaternion sampledThigh, sampledShin, sampledAnkle;
        bool restorePose, planted;

        internal ZSRFootPlant(Transform foot, Transform actor)
        {
            ankle = foot;
            shin = foot.parent;
            thigh = shin.parent;
            float footScale = Mathf.Max(.001f, (foot.position - actor.position).y / .095f);
            heelLocal = foot.InverseTransformPoint(foot.position -
                (actor.forward * .073f + actor.up * .085f) * footScale);
            ballLocal = foot.InverseTransformPoint(foot.position +
                (actor.forward * .163f - actor.up * .085f) * footScale);
            maxOffset = ((shin.position - thigh.position).magnitude + (foot.position - shin.position).magnitude) * .42f;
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

        internal void Apply(float legPhase, float stance, float roadTravel, float lift, float lead)
        {
            bool support = legPhase < stance;
            Vector3 heel = ankle.TransformPoint(heelLocal), ball = ankle.TransformPoint(ballLocal);
            Vector3 offset;
            if (support)
            {
                // Use the same physical patch at both ends of the interval as
                // the sole rolls off its heel. This avoids snapping to a different toe point.
                bool onHeel = heel.y + previousHeel.y <= ball.y + previousBall.y;
                offset = planted ? (onHeel ? previousHeel - heel : previousBall - ball) +
                    Vector3.back * roadTravel : appliedOffset;
            }
            else
            {
                if (planted) releaseOffset = appliedOffset;
                float swing = Mathf.Clamp01((legPhase - stance) / (1f - stance));
                float release = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, swing * 2.5f));
                offset = releaseOffset * (1f - release) + Vector3.right * (lead * Mathf.SmoothStep(0f, 1f, swing));
            }
            offset.y = 0f;
            offset = Vector3.ClampMagnitude(offset, maxOffset);
            offset.y = lift;
            Vector3 before = ankle.position;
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
            appliedOffset.y = 0f;
            previousHeel = ankle.TransformPoint(heelLocal);
            previousBall = ankle.TransformPoint(ballLocal);
            planted = support;
        }
    }
}
