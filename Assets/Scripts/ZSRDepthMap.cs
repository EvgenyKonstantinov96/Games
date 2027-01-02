using System;

namespace ZombieSurvivalRun
{
    internal static partial class ZSRHeroGait
    {
        internal static float InfectedCadence(ZombieType kind, float physicalPursuit, float sideways)
        {
            // Mean planted sole speed on each scaled rig at unit playback. The walker and
            // toxic takes have an intentional asymmetric drag on their injured right leg.
            float sole = kind switch {
                ZombieType.Runner => 2.40864f, ZombieType.Armored => 1.26031f,
                ZombieType.Brute => 1.45151f, ZombieType.Toxic => 1.26953f,
                ZombieType.Crawler => .53375f, ZombieType.Boss => 3.27671f, _ => 1.07195f
            };
            float rate = Math.Min(1.75f, GroundSpeed(physicalPursuit, sideways) / sole);
            return physicalPursuit < 0f ? -rate : rate;
        }
    }

    /// <summary>Converts authored course depth into scene metres around one encounter anchor.
    /// Models and physical body dimensions stay in scene metres. The transform is affine, so
    /// converting endpoints and converting their displacement always agree.</summary>
    internal readonly struct ZSRDepthMap
    {
        internal readonly float Ratio;
        readonly float courseAnchor, metersAnchor;

        ZSRDepthMap(float ratio, float courseAnchor, float metersAnchor)
        {
            Ratio = ratio;
            this.courseAnchor = courseAnchor;
            this.metersAnchor = metersAnchor;
        }

        internal static ZSRDepthMap Surface(float courseBaseSpeed, float courseAnchor = 0f, float metersAnchor = 0f) =>
            new ZSRDepthMap(ZSRHeroGait.SurfaceSpeed(courseBaseSpeed) / courseBaseSpeed, courseAnchor, metersAnchor);

        internal static float CoursePursuit(ZombieType kind, float enemySpeedScale)
        {
            float baseSpeed = kind switch {
                ZombieType.Boss => 0f, ZombieType.Brute => .78f, ZombieType.Runner => 3f,
                ZombieType.Crawler => 2.6f, ZombieType.Toxic => .55f, ZombieType.Armored => 1.15f, _ => 1.48f
            };
            return baseSpeed * enemySpeedScale;
        }

        internal static ZSRDepthMap Infected(float courseBaseSpeed, ZombieType kind, float coursePursuit,
            float enemySpeedScale, float courseAnchor, float metersAnchor)
        {
            if (kind == ZombieType.Boss) return new ZSRDepthMap(.72f / 2.5f, courseAnchor, metersAnchor);
            float stride = kind switch {
                ZombieType.Runner => 3f, ZombieType.Armored => 1.15f, ZombieType.Brute => .78f,
                ZombieType.Toxic => .72f, ZombieType.Crawler => .62f, _ => .95f
            };
            float ratio = (ZSRHeroGait.SurfaceSpeed(courseBaseSpeed) + stride * enemySpeedScale) /
                (courseBaseSpeed + coursePursuit);
            return new ZSRDepthMap(ratio, courseAnchor, metersAnchor);
        }

        internal float ToMeters(float courseZ) => metersAnchor + (courseZ - courseAnchor) * Ratio;
        internal float ToCourse(float metersZ) => courseAnchor + (metersZ - metersAnchor) / Ratio;
        internal float Travel(float courseDelta) => courseDelta * Ratio;
    }
}
