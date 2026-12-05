using System;
using UnityEngine;

namespace ZombieSurvivalRun
{
    internal enum ZSRPace { Run, Surge, Walk }

    internal sealed class ZSRRunPace
    {
        internal const float SurgeScale = 1.18f;
        // Keep the deliberate two-second walking window at its former physical
        // speed while the normal run is now 2.5 times faster.
        internal const float WalkScale = .248f;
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
        internal static float ContactStance(int hero, float walkBlend)
        {
            float blend = Math.Clamp(walkBlend, 0f, 1f);
            return RunStance(hero) + (.65f - RunStance(hero)) * blend;
        }
        const float WalkStride = .80831f;
        // Map the existing campaign's course speeds to 17.5..20 km/h, then convert
        // to scene metres/s shared by the road, encounters and foot contact.
        internal static float SurfaceSpeed(float courseBaseSpeed) =>
            (17.5f + 2.5f * Math.Clamp((courseBaseSpeed - 11.7f) / (21.68f - 11.7f), 0f, 1f)) / 3.6f;

        internal static float LateralLimit(int hero, float physicalPavementSpeed)
        {
            float top = RunStride(hero) * 2.1f;
            // A deliberate walking window uses a shorter lateral step too;
            // a running-speed side cut on a walking pose crossed the shins.
            float sideways = Math.Clamp(physicalPavementSpeed * 1.3f, 1.8f, 2.8f);
            return Math.Min(sideways, MathF.Sqrt(Math.Max(0f, top * top - physicalPavementSpeed * physicalPavementSpeed)));
        }

        internal static float MoveHeldLaterally(float position, float direction, ref float velocity, float limit, float dt,
            float boundary)
        {
            direction = Math.Clamp(direction, -1f, 1f);
            // Input release is an immediate positional stop. Body lean and the
            // airborne leg may settle visually, but never move the root further.
            if (direction == 0f || limit <= 0f) { velocity = 0f; return position; }
            if (dt <= 0f) return position;
            // A brief key press needs an immediate useful sidestep, while a
            // very short push-off keeps rapid reversals within the foot rig's
            // reach. The former 12 m/s² ramp swallowed normal 50–150 ms taps.
            if (velocity * direction < 0f) velocity = 0f;
            float target = direction * limit;
            float acceleration = limit / .04f;
            float ramp = Math.Min(dt, Math.Abs(target - velocity) / acceleration);
            float next = Mathf.MoveTowards(velocity, target, acceleration * ramp);
            // Once the push reaches its target, the remainder of this frame
            // cruises at the held speed. Integrate that interval separately.
            float travel = (velocity + next) * .5f * ramp + next * (dt - ramp);
            velocity = next;
            float result = Math.Clamp(position + travel, -boundary, boundary);
            if (result != position + travel) velocity = 0f;
            return result;
        }

        static float GroundSpeed(float forward, float sideways) => MathF.Sqrt(forward * forward + sideways * sideways);

        internal static float WalkBlend(float physicalPavementSpeed, float sideways, bool walkRequested)
        {
            if (!walkRequested) return 0f;
            // Even while slowing the road, a hard lateral cut requires a jogging step.
            float t = Math.Clamp((2.85f - GroundSpeed(physicalPavementSpeed, sideways)) / 2.10f, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        internal static float PhaseAdvance(int hero, float physicalPavementSpeed, float sideways, float walkBlend, float dt)
        {
            float runDistance = RunStride(hero) * (24f / 30f), walkDistance = WalkStride * (34f / 30f);
            float distancePerCycle = runDistance + (walkDistance - runDistance) * Math.Clamp(walkBlend, 0f, 1f);
            return GroundSpeed(physicalPavementSpeed, sideways) * Math.Max(0f, dt) / distancePerCycle;
        }

        internal static float Cadence(int hero, float courseBaseSpeed, float paceScale, float sideways, bool walking)
        {
            float speed = SurfaceSpeed(courseBaseSpeed) * paceScale;
            float blend = WalkBlend(speed, sideways, walking);
            return Math.Clamp(PhaseAdvance(hero, speed, sideways, blend, 1f) * (24f + 10f * blend) / 30f, .55f, 2.1f);
        }

        internal static float Heading(float sideways, float forward) =>
            Math.Clamp(MathF.Atan2(sideways, Math.Max(.1f, forward)) * (180f / MathF.PI) * .085f, -5f, 5f);

        // Lead with the body during an active push. Let the lean settle toward
        // upright on release rather than swinging into an uncommanded turn.
        internal static float Bank(float sideways, float acceleration)
        {
            float direction = MathF.Sign(sideways);
            float lean = MathF.Abs(sideways) * .77f + Math.Clamp(acceleration * direction, -10f, 10f) * .12f;
            return -direction * Math.Clamp(lean, 0f, 3.5f);
        }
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
