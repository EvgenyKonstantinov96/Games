using System;
using UnityEngine;

namespace ZombieSurvivalRun
{
    internal enum ZSRPace { Run, Surge, Walk }

    internal sealed class ZSRRunPace
    {
        internal const float SurgeScale = 1.18f;
        // Preserve the 4.34–4.96 km/h walk when the normal run doubles.
        internal const float WalkScale = .124f;
        internal const float SurgeSeconds = 2f;
        internal const float WalkSeconds = 2f;
        internal const float RechargeSeconds = 4.20f;

        internal ZSRPace Mode { get; private set; }
        internal float Scale { get; private set; } = 1f;
        internal float Recharge { get; private set; }
        float remaining;

        internal bool TryChange(ZSRPace next)
        {
            if (next == ZSRPace.Run || Recharge > 0f) return false;
            Mode = next;
            remaining = next == ZSRPace.Surge ? SurgeSeconds : WalkSeconds;
            Recharge = RechargeSeconds;
            return true;
        }

        internal void Advance(float step)
        {
            Recharge = Mathf.Max(0f, Recharge - step);
            float active = Mathf.Min(remaining, step);
            float target = Mode == ZSRPace.Surge ? SurgeScale : Mode == ZSRPace.Walk ? WalkScale : 1f;
            // The new run-to-walk gap is much larger. Give it a short braking
            // transition instead of snapping from a sprint to a stroll.
            float entryRate = Mode == ZSRPace.Walk ? 2.2f : 2.8f;
            Scale = Mathf.MoveTowards(Scale, target, active * entryRate);
            remaining -= active;
            if (remaining <= 0f)
            {
                Mode = ZSRPace.Run;
                Scale = Mathf.MoveTowards(Scale, 1f, (step - active) * 2.4f);
            }
        }

        internal void Reset()
        {
            Mode = ZSRPace.Run;
            Scale = 1f;
            Recharge = remaining = 0f;
        }
    }

    internal static partial class ZSRHeroGait
    {
        internal static float SettleCadence(float current,float desired,float dt) =>
            current+(Math.Clamp(desired,.55f,2.1f)-current)*(1f-MathF.Exp(-Math.Clamp(dt,0f,.05f)*9f));

        // Mean sole velocity measured on the aligned, unit-rate FBX takes, in scene metres/s.
        static float RunStride(int hero) => hero == 1 ? 3.84432f : 3.92272f;
        internal static float RunStance(int hero) => hero == 1 ? .25f : .26f;
        const float WalkDistance = .80831f * (34f / 30f);
        static float AuthoredRunDistance(int hero) => RunStride(hero) * (24f / 30f);
        internal static float SprintBlend(float pavement) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5.6f, 9.6f, pavement));

        static float RunDistance(int hero, float pavement)
        {
            // A sprint covers more ground during flight. Keep the pose rate
            // within 264 steps/min even at the fastest campaign surge.
            return Math.Max(AuthoredRunDistance(hero) * (1f + .72f * SprintBlend(pavement)), pavement / 2.2f);
        }

        static float SprintStance(int hero, float pavement) =>
            RunStance(hero) * AuthoredRunDistance(hero) / RunDistance(hero, pavement);

        internal static float ContactStance(int hero, float walkBlend, float pavement)
        {
            float blend = Math.Clamp(walkBlend, 0f, 1f);
            return Mathf.Lerp(SprintStance(hero, pavement), .65f, blend);
        }

        internal static float RunPosePhase(int hero, float phase, float pavement)
        {
            float authored = RunStance(hero);
            float support = SprintStance(hero, pavement);
            float half = phase >= .5f ? .5f : 0f;
            float step = phase - half;
            // Traverse the authored heel-to-toe support keys in the shorter
            // contact window, and spend the rest of each half-cycle in recovery.
            return half + (step < support ? authored * step / support :
                Mathf.Lerp(authored, .5f, (step - support) / (.5f - support)));
        }

        // Map the existing campaign's course speeds to 35..40 km/h, then convert
        // to scene metres/s shared by the road, encounters and foot contact.
        internal static float SurfaceSpeed(float courseBaseSpeed) =>
            (35f + 5f * Math.Clamp((courseBaseSpeed - 11.7f) / (21.68f - 11.7f), 0f, 1f)) / 3.6f;

        internal static float LateralLimit(float paceScale) =>
            Mathf.Lerp(4.4f, 8.7f, Mathf.InverseLerp(ZSRRunPace.WalkScale, 1f, paceScale));

        static float GroundSpeed(float forward, float sideways) => MathF.Sqrt(forward * forward + sideways * sideways);

        internal static float MoveHeldLaterally(float position, float direction, ref float velocity, float limit, float dt,
            float boundary)
        {
            direction = Math.Clamp(direction, -1f, 1f);
            // Input release is an immediate positional stop. Body lean and the
            // airborne leg may settle visually, but never move the root further.
            if (direction == 0f || limit <= 0f) { velocity = 0f; return position; }
            if (dt <= 0f) return position;
            // Reverse on the first new frame. Integrate the exponential
            // push-off over the frame so short holds travel the same distance
            // at different refresh rates and the rise has no end-of-ramp snap.
            if (velocity * direction < 0f) velocity = 0f;
            const float response = 42f;
            float target = direction * limit;
            float blend = 1f - MathF.Exp(-response * dt);
            float travel = target * dt + (velocity - target) * blend / response;
            velocity = Mathf.Lerp(velocity, target, blend);
            float result = Math.Clamp(position + travel, -boundary, boundary);
            if (result != position + travel) velocity = 0f;
            return result;
        }

        internal static float WalkBlend(float physicalPavementSpeed, bool walkRequested)
        {
            if (!walkRequested) return 0f;
            float t = Math.Clamp((2.85f - physicalPavementSpeed) / 2.10f, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        internal static float PhaseAdvance(int hero, float physicalPavementSpeed, float walkBlend, float dt)
        {
            float distancePerCycle = Mathf.Lerp(RunDistance(hero, physicalPavementSpeed), WalkDistance, walkBlend);
            return physicalPavementSpeed * Math.Max(0f, dt) / distancePerCycle;
        }

        internal static float Cadence(int hero, float courseBaseSpeed, float paceScale, bool walking)
        {
            float speed = SurfaceSpeed(courseBaseSpeed) * paceScale;
            float blend = WalkBlend(speed, walking);
            return Math.Clamp(PhaseAdvance(hero, speed, blend, 1f) * (24f + 10f * blend) / 30f, .55f, 2.1f);
        }

        internal static float Heading(float sideways, float forward) =>
            Math.Clamp(MathF.Atan2(sideways, Math.Max(.1f, forward)) * (180f / MathF.PI) * .12f, -5.5f, 5.5f);

        internal static float Bank(float sideways) => Math.Clamp(-sideways * .58f, -3.5f, 3.5f);
    }

    // Both the camera and the visible runner track the same piecewise-linear
    // gameplay path. Integrating a ramp avoids applying a late input to the
    // entire frame, especially when consecutive frame lengths differ.
    internal struct ZSRRunnerPresentation
    {
        float target, velocity;
        internal float X { get; private set; }
        internal float Velocity => velocity;

        internal void Reset(float x)
        {
            X = target = x;
            velocity = 0f;
        }

        // At the fastest 8.7 m/s strafe, 2 * speed / response limits the
        // visual lead/lag to 0.256 m. Collision queries always use the root.
        internal float Advance(float next, float step, float response = 68f)
        {
            if (step <= 0f) return X;
            float speed = (next - target) / step;
            float lag = 2f * speed / response;
            float offset = X - target + lag;
            float relative = velocity - speed;
            float travel = (relative + response * offset) * step;
            float decay = MathF.Exp(-response * step);
            X = next - lag + (offset + travel) * decay;
            velocity = speed + (relative - response * travel) * decay;
            target = next;
            return X;
        }
    }

    internal struct ZSRSteeringPose
    {
        float speed, acceleration;

        internal void Advance(float target, float step)
        {
            if (step <= 0f) return;
            // A cut changes the target immediately while the body transfers
            // its weight over several frames. This never moves the gameplay root.
            const float response = 38f;
            float offset = speed - target;
            float decay = MathF.Exp(-response * step);
            float travel = (acceleration + response * offset) * step;
            speed = target + (offset + travel) * decay;
            acceleration = (acceleration - response * travel) * decay;
        }

        internal float Heading(float forward) => ZSRHeroGait.Heading(speed, forward);
        internal float Bank => ZSRHeroGait.Bank(speed);
    }

    /// <summary>Classifies each press once. Deltas are expressed as fractions of screen width.</summary>
    internal sealed class ZSRStrideGesture
    {
        enum Phase { Released, Pending, Drag, Used }
        Phase phase;
        Vector2 origin;

        static float Lateral(float offset)
        {
            const float deadZone = .016f;
            return MathF.Sign(offset) * Math.Clamp((MathF.Abs(offset) - deadZone) / .065f, 0f, 1f);
        }

        internal (float lateral, ZSRPace request) Read(bool held, bool beganInPlayfield, Vector2 position)
        {
            if (!held) { Reset(); return default; }
            if (phase == Phase.Released)
            {
                phase = beganInPlayfield ? Phase.Pending : Phase.Used;
                origin = position;
                return default;
            }
            if (phase == Phase.Used) return default;
            Vector2 offset = position - origin;
            if (phase == Phase.Drag)
            {
                return (Lateral(offset.x), ZSRPace.Run);
            }
            if (Mathf.Abs(offset.y) >= .105f && Mathf.Abs(offset.y) > Mathf.Abs(offset.x) * 1.23f)
            {
                phase = Phase.Used;
                return (0f, offset.y > 0f ? ZSRPace.Surge : ZSRPace.Walk);
            }
            if (Mathf.Abs(offset.x) >= .016f && Mathf.Abs(offset.x) >= Mathf.Abs(offset.y) * .98f)
            {
                phase = Phase.Drag;
                return (Lateral(offset.x), ZSRPace.Run);
            }
            return default;
        }

        internal void Reset() => phase = Phase.Released;
    }
}
