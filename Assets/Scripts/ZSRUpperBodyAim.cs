using UnityEngine;

namespace ZombieSurvivalRun
{
    /// <summary>Two fixed-length limb segments, using the sampled elbow or knee as a bend reference.</summary>
    internal static class ZSRArmReach
    {
        internal static bool Solve(Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 target,
            out Vector3 joint, out Vector3 end, bool preserveHinge = false)
        {
            joint = elbow; end = wrist;
            Vector3 upperOffset = elbow-shoulder, lowerOffset = wrist-elbow;
            float upper = upperOffset.magnitude, lower = lowerOffset.magnitude;
            if (!(upper > 0f && lower > 0f) || float.IsInfinity(upper+lower)) return false;
            // Keep a slight bend without imposing world-unit margins on scaled rigs.
            float clearance = Mathf.Min(upper,lower)*.02f;
            float nearest = Mathf.Abs(upper-lower)+clearance, farthest = upper+lower-clearance;
            if (!(nearest > 0f && nearest < farthest)) return false;
            Vector3 offset = target-shoulder;
            float targetDistance = offset.magnitude;
            if (float.IsNaN(targetDistance) || float.IsInfinity(targetDistance)) return false;
            if (targetDistance <= (upper+lower)*.000001f)
            {
                offset = wrist-shoulder;
                if (offset.magnitude <= (upper+lower)*.000001f) offset = upperOffset;
            }
            Vector3 direction = offset/offset.magnitude;
            float distance = Mathf.Clamp(targetDistance,nearest,farthest);
            // A planted ankle can move across the sampled thigh line. Projecting
            // the thigh onto that new line alone makes a nearly straight knee
            // swivel outward. Carry its sampled hinge axis onto the new leg.
            Vector3 pole = preserveHinge
                ? Vector3.Cross(Vector3.Cross(lowerOffset/lower, upperOffset/upper), direction)
                : Vector3.zero;
            if (pole.sqrMagnitude < .00000001f)
                pole = Vector3.ProjectOnPlane(upperOffset/upper,direction);
            if (pole.sqrMagnitude < .00000001f)
                pole = Vector3.ProjectOnPlane(lowerOffset/lower,direction);
            if (pole.sqrMagnitude < .00000001f)
                pole = Vector3.ProjectOnPlane(Vector3.down,direction);
            if (pole.sqrMagnitude < .00000001f)
                pole = Vector3.ProjectOnPlane(Vector3.right,direction);
            float along = (upper*upper + distance*distance - lower*lower)/(2f*distance);
            joint = shoulder + direction*along + pole/pole.magnitude*Mathf.Sqrt(Mathf.Max(0f,upper*upper-along*along));
            end = shoulder + direction*distance;
            return true;
        }
    }

    /// <summary>Bounded shoulder aiming shared by the generic survivor rigs.</summary>
    internal sealed class ZSRUpperBodyAim
    {
        internal Vector2 Angles { get; private set; }
        Vector2 tracking;

        Vector3 lastLoad, carriedLoad;
        bool carrying;

        internal void Reset()
        {
            tracking = Angles = Vector2.zero;
            carrying = false;
        }

        // Rib cage follows the changing support plane. Integrate the linear
        // change between samples exactly so an uneven frame does not turn a
        // heel strike into an impulse. Never advance on a muzzle-only sample.
        internal Vector3 FollowLoad(Vector3 target, float dt, float rate, bool restart = false)
        {
            if (dt <= 0f) return carrying && !restart ? carriedLoad : target;
            if (restart || !carrying)
            {
                carrying = true;
                return lastLoad = carriedLoad = target;
            }
            float t = dt * rate;
            float blend = 1f - Mathf.Exp(-t);
            float ramp = t < .01f ? t * (.5f - t / 6f) : 1f - blend / t;
            carriedLoad += (lastLoad - carriedLoad) * blend + (target - lastLoad) * ramp;
            lastLoad = target;
            return carriedLoad;
        }

        internal Vector2 FollowStep(Vector3 stride, float legWeight, float walkBlend, float dt) =>
            FollowLoad(StepLoad(stride, legWeight, walkBlend), dt, 38f);

        internal Vector2 Tick(Vector3 relativeTarget, bool aiming, float dt, bool releasing = false)
        {
            dt = Mathf.Clamp(dt,0f,.05f);
            Vector2 desired = Vector2.zero;
            if (aiming && relativeTarget.sqrMagnitude > .0001f)
            {
                float horizontal = Mathf.Sqrt(relativeTarget.x*relativeTarget.x+relativeTarget.z*relativeTarget.z);
                desired = new Vector2(Mathf.Clamp(Mathf.Atan2(relativeTarget.x,relativeTarget.z)*Mathf.Rad2Deg,-155f,155f),
                    Mathf.Clamp(-Mathf.Atan2(relativeTarget.y,horizontal)*Mathf.Rad2Deg,-78f,78f));
            }
            if (releasing && aiming) return tracking = Angles = desired;
            if (dt <= 0f) return Angles;
            // The target may switch sides in one frame. Let the shoulders
            // brake through the turn while the firing arm can still acquire
            // the release ray immediately. Both stages together retain the
            // original ~59 ms response to small tracking corrections.
            Vector2 previous = tracking;
            Vector2 smooth = Vector2.Lerp(previous, desired, 1f - Mathf.Exp(-dt * 27f));
            tracking = Vector2.MoveTowards(previous, smooth, dt * 230f);
            // Exact exponential response to the linear sweep during this frame.
            float u = dt * 46f;
            float blend = 1f - Mathf.Exp(-u);
            Angles = Vector2.Lerp(Angles, previous, blend) + (tracking - previous) * (1f - blend / u);
            return Angles;
        }

        // Point on the bore at the target's distance from a rotating joint. When
        // the target overlaps the weapon length this keeps the same bore line.
        internal static Vector3 BorePoint(Vector3 muzzleOffset, Vector3 forward, float radius)
        {
            Vector3 perpendicular = muzzleOffset - forward * Vector3.Dot(muzzleOffset, forward);
            float along = Mathf.Sqrt(Mathf.Max(0f, radius * radius - perpendicular.sqrMagnitude));
            return perpendicular + forward * along;
        }

        // A small amount of shoulder-girdle protraction brings a distant
        // support grip into arm reach without stretching the arm segments.
        internal static float CollarReach(Vector3 collar, Vector3 shoulder, Vector3 grip, float reach)
        {
            Vector3 arm = shoulder - collar, offset = grip - collar;
            float a = arm.magnitude, b = offset.magnitude;
            if ((grip - shoulder).magnitude <= reach || a * b < .0000001f) return 0f;
            float cosine = Mathf.Clamp((a*a + b*b - reach*reach) / (2f*a*b), -1f, 1f);
            float excess = Vector3.Angle(arm, offset) - Mathf.Acos(cosine) * Mathf.Rad2Deg;
            return Mathf.Clamp(excess, 0f, 24f);
        }

        internal static Vector3 Direction(Vector2 angles)
        {
            float pitch = angles.y * Mathf.Deg2Rad, yaw = angles.x * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), -Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
        }

        // Exact solution of dr/dt = -22(r + epsilon) until the spring seats.
        // The shoulder recovers quickly then settles, without a frame-rate tail.
        internal static float ReturnStep(float recoil, float dt) =>
            recoil <= 0f || dt <= 0f ? 0f : (recoil + .002f) * (1f - Mathf.Exp(-22f * dt));

        internal static Vector2 StepLoad(Vector3 feet, float legWeight, float walkBlend)
        {
            float weight = Mathf.Clamp01(legWeight) * Mathf.Lerp(1f,.62f,walkBlend);
            // Saturate smoothly so toe-off and long sprint strides stay bounded.
            float rise = feet.y / Mathf.Sqrt(.034f + feet.y * feet.y);
            float reach = feet.z * feet.z;
            return new Vector2(1.05f * (reach / (.21f + reach) - .43f), 1.32f * rise) * weight;
        }

        internal static float RecoilPitch(float recoil) => -Mathf.Clamp(recoil*55f,0f,6f);
    }
}
