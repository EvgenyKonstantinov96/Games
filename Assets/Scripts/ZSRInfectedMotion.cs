using UnityEngine;

namespace ZombieSurvivalRun
{
    // All velocities here are relative to the pavement. The runner scrolls
    // the road independently, including under an infected that has fallen.
    internal struct ZSRInfectedMotion
    {
        const float Drag = 7f;
        const float PoseResponse = 21f;
        ZombieType kind;
        float acceleration, lateralLimit, impulseScale, turnLimit;
        float sideSpeed, facingSpeed, bank, pitch, roll, slideZ, hitRecovery;
        float fallTurn, fallAge, fallHeading;
        Vector2 impulse, blast;

        internal float Yaw { get; private set; }
        internal float Pitch => Mathf.Clamp(pitch, -13f, 13f);
        internal float Roll => Mathf.Clamp(roll + bank, -16f, 16f);
        internal float SideSpeed => sideSpeed;

        // The authored attack peaks at 63% of the Brute's 18 frames,
        // 54% for the other contact attackers (build_characters.py).
        internal float ReachTime => (kind == ZombieType.Brute ? .63f : .54f) * (18f / 30f);

        // Use the live gap between ankles (rig metres), including the short
        // right step of the injured walkers. Positive means left foot ahead.
        internal Vector2 CounterSwing(float ankleGap)
        {
            Vector2 degreesPerMetre = kind switch
            {
                ZombieType.Runner => new Vector2(15f, 29f),
                ZombieType.Walker => new Vector2(18f, 21f),
                ZombieType.Toxic => new Vector2(13f, 12f),
                ZombieType.Armored => new Vector2(8f, 14f),
                ZombieType.Brute => new Vector2(12f, 18f),
                ZombieType.Boss => new Vector2(10f, 13f),
                _ => Vector2.zero // Crawler supports its weight on the hands.
            };
            return degreesPerMetre * Mathf.Clamp(ankleGap, -.8f, .8f);
        }

        internal Vector2 Transfer(float height, float gap)
        {
            float intensity = kind switch
            {
                ZombieType.Crawler => 0f,
                ZombieType.Walker => 1.18f,
                ZombieType.Toxic => 1.10f,
                ZombieType.Runner => .82f,
                ZombieType.Armored => .57f,
                _ => .75f
            };
            float compression = gap * gap;
            float load = height / Mathf.Sqrt(height * height + .0144f);
            return new Vector2(2.4f * compression / (.18f + compression), 3.2f * load) * intensity;
        }

        // Exact solution of lag * d(arm)/dt = shoulder - arm for
        // a linear shoulder sweep. No snapping when dt crosses two lags.
        internal float FollowArm(float arm, float previous, float next, float dt)
        {
            if (dt <= 0f || kind == ZombieType.Crawler) return arm;
            float lag = kind switch
            {
                ZombieType.Runner => .032f,
                ZombieType.Armored or ZombieType.Brute or ZombieType.Boss => .064f,
                _ => .048f
            };
            float t = dt / lag;
            float approach = 1f - Mathf.Exp(-t);
            float ramp = t < .01f ? t * (.5f - t / 6f) : 1f - approach / t;
            return arm + (previous - arm) * approach + (next - previous) * ramp;
        }

        // Do not keep running sideways into the guardrail. Preserve
        // the facing and let the next pursuit step ease it back.
        internal void BlockSide(float outward)
        {
            if (outward * sideSpeed > 0f) sideSpeed = 0f;
            if (outward * impulse.x > 0f) impulse.x = 0f;
            if (outward * blast.x > 0f) blast.x = 0f;
        }

        internal void Reset(ZombieType type)
        {
            this = default;
            kind = type;
            (acceleration, lateralLimit, impulseScale, turnLimit) = type switch
            {
                ZombieType.Runner => (12f, 1.90f, 1.08f, 32f),
                ZombieType.Crawler => (9f, .84f, .78f, 24f),
                ZombieType.Brute => (3.7f, .84f, .42f, 17f),
                ZombieType.Armored => (5f, .84f, .57f, 19f),
                ZombieType.Boss => (2.8f, .38f, .21f, 13f),
                ZombieType.Toxic => (6f, .84f, .88f, 22f),
                _ => (7f, .84f, 1f, 25f)
            };
        }

        internal bool Hit(Vector2 away, int damage, float health, float pressure = 0f)
        {
            if (away.sqrMagnitude < .0001f) away = Vector2.up;
            // Blast velocity is in scene metres/sec, including after a lethal hit.
            // Keep it independent of the smaller, course-scaled bullet response.
            if (pressure > 0f)
            {
                float kick = (2.8f + 3.8f * pressure) * impulseScale;
                blast = Vector2.ClampMagnitude(blast + away.normalized * kick, 6.6f * impulseScale);
            }
            else
            {
                float strength = (.85f + 2.2f * Mathf.Clamp01(damage / Mathf.Max(1f, health))) * impulseScale;
                impulse = Vector2.ClampMagnitude(impulse + away.normalized * strength, 3.2f * impulseScale);
            }
            // Fast weapons still transfer impulse every time. Allow the current
            // authored flinch to play through instead of restarting at frame one.
            if (hitRecovery > 0f) return false;
            hitRecovery = .30f;
            return true;
        }

        internal const float CrowdDepthMargin = .28f;

        internal static float CrowdPush(float dx, float depthDelta, float clearance)
        {
            // Most pairs belong to different waves. Only normalize distances
            // inside the contact rectangle (up to 946 pairs for 44 actors).
            float depth = Mathf.Abs(depthDelta);
            float reach = clearance + CrowdDepthMargin;
            if (depth >= reach) return 0f;
            float side = Mathf.Abs(dx);
            if (side >= clearance) return 0f;
            float depthWeight = 1f - depth / reach;
            float overlap = 1f - side / clearance;
            // Exact overlaps split consistently according to the ordered pair.
            return (dx > 0f ? 1f : -1f) * overlap * depthWeight * 1.15f;
        }

        internal Vector2 Pursue(float dx, float groundStride, float courseApproach, float dt, float crowd = 0f, float depthRatio = 1f)
        {
            if (dt <= 0f) return Vector2.zero;
            float target = Mathf.Clamp(Mathf.Clamp(dx, -1f, 1f) + Mathf.Clamp(crowd, -1.15f, 1.15f),
                -1f, 1f) * lateralLimit;
            float previous = sideSpeed;
            float retained = Mathf.Exp(-acceleration * dt);
            sideSpeed = target + (previous - target) * retained;
            float sideTravel = target * dt + (previous - target) * (1f - retained) / acceleration;
            // The body turns into a step over time. Integrate a second follow
            // at twice the steering rate exactly, including mid-turn reversals.
            float turnRetained = retained * retained;
            facingSpeed = target + (facingSpeed - target) * turnRetained +
                2f * (previous - target) * (retained - turnRetained);
            // Lean only while transferring weight, then stand upright as the
            // heading settles. A full runner reversal peaks just under 4 degrees.
            bank = 4f * (sideSpeed - facingSpeed);
            Yaw = Mathf.Clamp(Mathf.Atan2(facingSpeed, Mathf.Max(.6f, groundStride)) * Mathf.Rad2Deg,
                -turnLimit, turnLimit);
            var push = AdvanceImpulse(dt, depthRatio);
            if (kind == ZombieType.Boss) return new Vector2(sideTravel, -2.5f * dt);
            return new Vector2(sideTravel + push.x, push.y - courseApproach * dt);
        }

        internal Vector2 FrozenStep(float pavement, float depthRatio, float dt)
        {
            if (dt <= 0f) return Vector2.zero;
            // Stop the stride but resolve impacts now, never bank them until thaw.
            sideSpeed = 0f;
            bank *= Mathf.Exp(-PoseResponse * dt);
            Vector2 push = AdvanceImpulse(dt, depthRatio);
            return kind == ZombieType.Boss ? Vector2.zero :
                new Vector2(push.x, push.y - pavement * dt / depthRatio);
        }

        internal void Fall(float strideSpeed, float longitudinalImpulseScale = 1f)
        {
            slideZ = -strideSpeed;
            // Deflect the trajectory of the collapse with the lateral hit
            // and existing momentum. Stop rotating before the shoulder lands.
            fallHeading = Yaw;
            fallAge = 0f;
            fallTurn = Mathf.Clamp((impulse.x + blast.x) * 10f + sideSpeed * 4f, -24f, 24f);
            impulse.y *= longitudinalImpulseScale;
        }

        internal Vector2 Slide(float roadSpeed, float dt)
        {
            if (dt <= 0f) return Vector2.zero;
            fallAge += dt;
            Yaw = fallHeading + fallTurn * Mathf.SmoothStep(0f, 1f, fallAge / .36f);
            const float friction = 6f;
            float retained = Mathf.Exp(-friction * dt);
            float travel = (1f - retained) / friction;
            var motion = new Vector2(sideSpeed * travel, slideZ * travel - roadSpeed * dt);
            sideSpeed *= retained;
            bank *= retained;
            slideZ *= retained;
            return motion + AdvanceImpulse(dt);
        }

        Vector2 AdvanceImpulse(float dt, float depthRatio = 1f)
        {
            hitRecovery = Mathf.Max(0f, hitRecovery - dt);
            // Most actors have not yet been hit. Avoid both exponentials
            // without clipping any non-zero impulse or residual pose.
            if (impulse.x == 0f && impulse.y == 0f && blast.x == 0f && blast.y == 0f && pitch == 0f && roll == 0f) return Vector2.zero;
            float retained = Mathf.Exp(-Drag * dt);
            float poseDecay = Mathf.Exp(-PoseResponse * dt);
            float transfer = PoseResponse / (PoseResponse - Drag) * (retained - poseDecay);
            var force = impulse + blast;
            pitch = pitch * poseDecay - force.y * 5f * transfer;
            roll = roll * poseDecay + force.x * 6f * transfer;
            float seconds = (1f - retained) / Drag;
            var travel = new Vector2(impulse.x + blast.x, impulse.y + blast.y / depthRatio) * seconds;
            impulse *= retained;
            blast *= retained;
            return travel;
        }
    }

    internal readonly struct ZSRBossStrike
    {
        internal readonly bool Aimed;
        internal readonly float Center;
        internal float HalfWidth => Aimed ? 1.18f : 2.9f;
        internal float Windup => WarningSeconds(Aimed);

        internal ZSRBossStrike(bool aimed, float center)
        {
            Aimed = aimed;
            Center = center;
        }

        // Include the time required to step out of the marked lane, even at
        // deliberate walking speed and starting at the centre of the attack.
        internal static float WarningSeconds(bool aimed) => aimed ? .86f : 1.78f;
        internal bool Hits(float x) => Mathf.Abs(x - Center) < HalfWidth;

        // Never direct the player through a rail. Keep the chosen side on
        // near ties so a small input correction cannot flicker the prompt.
        internal int EscapeDirection(float x, float limit, int previous)
        {
            if (!Hits(x)) return 0;
            if (Hits(-limit)) return 1;
            if (Hits(limit)) return -1;
            if (previous != 0 && Mathf.Abs(x - Center) < .12f) return previous;
            return x < Center ? -1 : 1;
        }
    }
}
