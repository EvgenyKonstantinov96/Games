using System;
using UnityEngine;

namespace ZombieSurvivalRun
{
    internal enum ZSRPace { Run, Surge, Walk }

    internal sealed class ZSRRunPace
    {
        internal const float SurgeScale = 1.40f;
        // Short recovery jog at 10.85–12.4 km/h. Keep the two-second input window.
        internal const float WalkScale = .31f;
        internal const float SurgeSeconds = 2f;
        internal const float WalkSeconds = 2f;
        internal const float RechargeSeconds = 4.20f;

        internal ZSRPace Mode { get; private set; }
        internal float Scale { get; private set; } = 1f;
        internal float Recharge { get; private set; }
        // Only a player-initiated surge drives the lens and the forward lean.
        // Level speed, slow motion and expedition multipliers stay independent.
        internal float Surge => Mathf.Clamp01((Scale - 1f) / (SurgeScale - 1f));
        float elapsed;
        ZSRPace action;

        internal bool TryChange(ZSRPace next)
        {
            if (next == ZSRPace.Run || Recharge > 0f) return false;
            action = Mode = next;
            elapsed = 0f;
            Recharge = RechargeSeconds;
            return true;
        }

        // Integrate a trapezoidal rate. Both joins are tangent to the plateau,
        // so the road, pose and FOV do not kick on the first/last frame.
        static float Ramp(float time, float duration, float shoulder)
        {
            if (time >= duration) return 1f;
            float area = duration - shoulder;
            if (time < shoulder) return time * time / (2f * shoulder * area);
            float end = duration - time;
            if (end < shoulder) return 1f - end * end / (2f * shoulder * area);
            return (time - .5f * shoulder) / area;
        }

        internal void Advance(float step)
        {
            if (step <= 0f) return;
            Recharge = Mathf.Max(0f, Recharge - step);
            if (action == ZSRPace.Run) return;
            elapsed += step;
            bool walk = action == ZSRPace.Walk;
            float duration = walk ? WalkSeconds : SurgeSeconds;
            float target = walk ? WalkScale : SurgeScale;
            if (elapsed < duration)
            {
                float blend = walk ? Ramp(elapsed, .4f, .04f) : Ramp(elapsed, .21f, .05f);
                Scale = blend == 1f ? target : Mathf.Lerp(1f, target, blend);
                return;
            }
            Mode = ZSRPace.Run;
            float recovery = Ramp(elapsed - duration, walk ? .4f : .24f, .05f);
            Scale = Mathf.Lerp(target, 1f, recovery);
            if (recovery == 1f) action = ZSRPace.Run;
        }

        internal void Reset()
        {
            action = Mode = ZSRPace.Run;
            Scale = 1f;
            Recharge = elapsed = 0f;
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
            // A jog still has a flight interval. Do not pin the shoe through
            // the long double-support interval of a walking animation.
            return Mathf.Lerp(SprintStance(hero, pavement), .405f, blend);
        }

        // A planted foot must follow the road. Its airborne partner must
        // NOT accelerate through mid-swing on the other foot's contact.
        // Return a phase on the original clip for one limb at a time.
        internal static float RunPosePhase(int hero, float phase, float pavement)
        {
            float authored = RunStance(hero);
            float support = SprintStance(hero, pavement);
            if (support >= authored) return phase;
            float plantedRate = authored / support;
            if (phase <= support) return phase * plantedRate;

            // Integrate two smooth velocity transitions and a cruise segment
            // over the entire flight. Both joins have zero acceleration.
            float flight = 1f - support;
            // Leave toe-off at road speed, then take the load off the
            // knee before the heel curls upward. Build speed more gradually
            // before landing. The two ramps have different durations.
            float ramp = Mathf.Min(.14f * flight, (1f - authored - .55f * flight) / (plantedRate - .55f));
            float cruise = (1f - authored - plantedRate * ramp) / (flight - ramp);
            float launch = .62f * ramp;
            float landing = 2f * ramp - launch;
            float t = phase - support;
            bool ending = t > flight - landing;
            float span = ending ? landing : launch;
            float edge = ending ? flight - t : t;
            float u = Mathf.Min(edge / span, 1f);
            float blendTime = span * u * (1f - u * u * (1f - .5f * u));
            float advance = cruise * edge + (plantedRate - cruise) * blendTime;
            return ending ? 1f - advance : authored + advance;
        }

        internal static float RightPosePhase(int hero, float phase, float pavement)
        {
            float local = phase < .5f ? phase + .5f : phase - .5f;
            float sample = RunPosePhase(hero, local, pavement);
            return sample < .5f ? sample + .5f : sample - .5f;
        }

        // Map the existing campaign's course speeds to 35..40 km/h, then convert
        // to scene metres/s shared by the road, encounters and foot contact.
        internal static float SurfaceSpeed(float courseBaseSpeed) =>
            (35f + 5f * Math.Clamp((courseBaseSpeed - 11.7f) / (21.68f - 11.7f), 0f, 1f)) / 3.6f;

        internal const float RunLateralSpeed = 8.7f;
        internal static float SideScale(int hero) => hero == 1 ? 1.06f : 1f;
        internal static float LateralLimit(float paceScale) =>
            Mathf.Lerp(4.4f, RunLateralSpeed, Mathf.InverseLerp(ZSRRunPace.WalkScale, 1f, paceScale));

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
            const float response = 38f;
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
            // Blend a short running stride with the walk take. The new
            // recovery speed is too high for a heel-to-toe walking cycle.
            float t = Math.Clamp((5.65f - physicalPavementSpeed) / 5.8f, 0f, 1f);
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
            // Keep a small crossing step even at walking speed. Dividing by
            // the slow road speed used to snap the hips from lock to lock.
            MathF.Atan2(Math.Clamp(sideways, -RunLateralSpeed, RunLateralSpeed), Math.Max(8f, forward)) * (180f / MathF.PI) * .115f;

        internal static float Bank(float sideways)
        {
            // Continuous slope into and out of the full lean during a cut.
            float t = Math.Clamp(sideways / 8f, -1f, 1f);
            return -1.75f * t * (3f - t * t);
        }
    }

    // Both the camera and the visible runner track the same piecewise-linear
    // gameplay path. Integrating a ramp avoids applying a late input to the
    // entire frame, especially when consecutive frame lengths differ.
    internal struct ZSRRunnerPresentation
    {
        float target, first, second, third, fourth, fifth, sixth;
        internal float X { get; private set; }
        internal float Velocity { get; private set; }

        internal void Reset(float x)
        {
            X = target = first = second = third = fourth = fifth = sixth = x;
            Velocity = 0f;
        }

        // Cumulative weights for six stages. Balance the two projected
        // paths together: ease the cut, then settle without a second tug.
        // Mean lag at 120/s: body 29.7 ms, camera 35.4 ms. FrameCompletionProbe
        // checks the projection and step response at different refresh rates.
        static float Blend(bool camera, float a, float b, float c, float d, float e) =>
            camera ? .1490f * a + .7222f * b - .4453f * c + 1.5253f * d - .2021f * e
                   : .3878f * a + .4669f * b - .1651f * c + 1.7972f * d - .0528f * e;

        internal float Advance(float next, float step, bool camera = false)
        {
            if (step <= 0f) return X;
            // At 240 Hz and the outer rail, six rounded stages can retain
            // several ULPs indefinitely. Five micrometres is <.001 reference px.
            const float rest = .000005f;
            if (target == next && MathF.Abs(first - next) < rest && MathF.Abs(second - next) < rest &&
                MathF.Abs(third - next) < rest && MathF.Abs(fourth - next) < rest &&
                MathF.Abs(fifth - next) < rest && MathF.Abs(sixth - next) < rest)
            {
                Reset(next);
                return X;
            }
            // Exact solution for a linear input over this frame. Subtract
            // each stage's steady ramp before advancing the residuals.
            const float response = 120f;
            float u = response * step;
            float lag = (next - target) / u;
            float decay = MathF.Exp(-u);
            float a = first - target + lag;
            float b = second - target + 2f * lag;
            float c = third - target + 3f * lag;
            float d = fourth - target + 4f * lag;
            first = next - lag + decay * a;
            second = next - 2f * lag + decay * (b + u * a);
            third = next - 3f * lag + decay * (c + u * (b + .5f * u * a));
            fourth = next - 4f * lag + decay * (d + u * (c + .5f * u * (b + u * a / 3f)));
            float e = fifth - target + 5f * lag;
            float f = sixth - target + 6f * lag;
            fifth = next - 5f * lag + decay * (e + u * (d + u / 2f * (c + u / 3f * (b + u / 4f * a))));
            sixth = next - 6f * lag + decay * (f + u * (e + u / 2f * (d + u / 3f * (c + u / 4f * (b + u / 5f * a)))));
            // Work in relative offsets: the sum of the position weights
            // stays exactly one, also when the runner is near the rail.
            X = sixth + Blend(camera, first - second, second - third, third - fourth,
                fourth - fifth, fifth - sixth);
            float v1 = next - first, v2 = first - second, v3 = second - third;
            float v4 = third - fourth, v5 = fourth - fifth, v6 = fifth - sixth;
            Velocity = response * (v6 + Blend(camera, v1 - v2, v2 - v3, v3 - v4, v4 - v5, v5 - v6));
            target = next;
            return X;
        }
    }

    internal struct ZSRSteeringPose
    {
        float speed, acceleration, transfer;
        internal bool Settled => speed == 0f && acceleration == 0f;

        internal void Advance(float target, float step)
        {
            if (step <= 0f) return;
            // A cut changes the target immediately while the body transfers
            // its weight over several frames. This never moves the gameplay root.
            // Preserve the first push-off. Give a reversing torso time to
            // pass through neutral without delaying the input or camera.
            // The hips cross neutral before the shoulders finish a cut. Do
            // not switch springs on that frame. Hold the softer response through
            // the crossing and recover progressively as the new foot loads.
            float opposition = Math.Clamp(-speed * target * .25f, 0f, 1f);
            transfer = MathF.Max(opposition, transfer * MathF.Exp(-step * 9f));
            float push = Math.Clamp((MathF.Abs(target) - MathF.Abs(speed)) * .45f, 0f, 1f);
            float drive = 29f + 11f * push * push * (3f - 2f * push);
            float response = drive + (25f - drive) * transfer;
            float offset = speed - target;
            float decay = MathF.Exp(-response * step);
            float travel = (acceleration + response * offset) * step;
            speed = target + (offset + travel) * decay;
            acceleration = (acceleration - response * travel) * decay;
            // Stop a sub-pixel tail exactly once, after the shoulders have
            // recovered. At a reversal speed alone can be zero mid-turn.
            if (target == 0f && MathF.Abs(speed) < .0001f && MathF.Abs(acceleration) < .004f)
                speed = acceleration = transfer = 0f;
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
