using UnityEngine;

namespace ZombieSurvivalRun
{
    internal static class ZSRPickupContact
    {
        internal static bool InsideVeil(float offset) => Mathf.Abs(offset) <= 1.19f + .17f;

        internal static bool CrossedPlane(float oldDepth, float newDepth, float oldX, float newX, out float offset)
        {
            offset = 0f;
            if (oldDepth <= 0f || newDepth > 0f) return false;
            float fraction = oldDepth / (oldDepth - newDepth);
            offset = oldX + (newX - oldX) * fraction;
            return true;
        }

        // Intersect the moving lane and depth intervals during the same part of the frame.
        internal static bool CoinTime(float x0, float x1, float z0, float z1, float radius, out float time)
        {
            float enter = 0f, leave = 1f;
            bool contact = Clip(x0, x1, -radius, radius, ref enter, ref leave) &&
                           Clip(z0, z1, -1.2f, 2.2f, ref enter, ref leave);
            time = enter;
            return contact;
        }

        internal static bool Rectangle(float x0, float x1, float z0, float z1, float halfX, float halfZ)
        {
            float enter = 0f, leave = 1f;
            return Clip(x0, x1, -halfX, halfX, ref enter, ref leave) &&
                Clip(z0, z1, -halfZ, halfZ, ref enter, ref leave);
        }

        internal static bool Clip(float start, float end, float low, float high, ref float enter, ref float leave)
        {
            float delta = end - start;
            if (Mathf.Abs(delta) < .00001f) return start >= low && start <= high;
            float lo = (low - start) / delta, hi = (high - start) / delta;
            enter = Mathf.Max(enter, Mathf.Min(lo, hi));
            leave = Mathf.Min(leave, Mathf.Max(lo, hi));
            return enter <= leave;
        }
    }

    /// <summary>Sweeps the runner's circular footprint against the solid in its yawed local axes.</summary>
    internal readonly struct ZSRHazardFootprint
    {
        readonly float cos, sin, centerX, centerZ, halfX, halfZ;

        // Scene metres per module, relative to Eva (1.81 m) and Walker (1.89 m).
        // Two adjoining spike plates share one warning, sweep and damage event.
        internal static Vector3 ModuleSize(int kind) => kind switch
        {
            0 => new Vector3(1.94f, 1.44f, 4.08f),
            1 => new Vector3(2.16f, .94f, .70f),
            2 => new Vector3(1.06f, .42f, .96f),
            _ => new Vector3(1.98f, .78f, 1.68f)
        };
        internal static int ModuleCount(int kind) => kind == 2 ? 2 : 1;

        internal static Vector3 FitScale(Vector3 size, Vector3 source) =>
            new Vector3(size.x / source.x, size.y / source.y, size.z / source.z);

        internal ZSRHazardFootprint(float angle, float minX, float maxX, float minZ, float maxZ)
        {
            cos = System.MathF.Cos(angle);
            sin = System.MathF.Sin(angle);
            centerX = (minX + maxX) * .5f;
            centerZ = (minZ + maxZ) * .5f;
            halfX = (maxX - minX) * .5f;
            halfZ = (maxZ - minZ) * .5f;
        }

        // Shot coordinates are relative to the obstacle origin. Its yawed
        // solid already defines the runner collision, while height prevents
        // small road traps from shielding enemies above them.
        internal bool Shot(Vector3 from, Vector3 to, float baseY, float roofY, out float fraction)
        {
            float enter = 0f, leave = 1f;
            bool hit = ZSRPickupContact.Clip(cos * from.x - sin * from.z - centerX,
                           cos * to.x - sin * to.z - centerX, -halfX, halfX, ref enter, ref leave) &&
                       ZSRPickupContact.Clip(sin * from.x + cos * from.z - centerZ,
                           sin * to.x + cos * to.z - centerZ, -halfZ, halfZ, ref enter, ref leave) &&
                       ZSRPickupContact.Clip(from.y, to.y, baseY, roofY, ref enter, ref leave);
            fraction = hit ? enter : 1f;
            return hit;
        }

        internal bool Hit(float startX, float endX, float startDepth, float endDepth, float radius)
        {
            // startDepth/endDepth are the obstacle centre relative to the runner.
            float x0 = cos * startX + sin * startDepth - centerX;
            float x1 = cos * endX + sin * endDepth - centerX;
            float z0 = sin * startX - cos * startDepth - centerZ;
            float z1 = sin * endX - cos * endDepth - centerZ;
            if (!ZSRPickupContact.Rectangle(x0, x1, z0, z1, halfX + radius, halfZ + radius)) return false;
            if (ZSRPickupContact.Rectangle(x0, x1, z0, z1, halfX, halfZ + radius) ||
                ZSRPickupContact.Rectangle(x0, x1, z0, z1, halfX + radius, halfZ)) return true;
            float dx = x1 - x0, dz = z1 - z0, length2 = dx * dx + dz * dz;
            for (int u = -1; u <= 1; u += 2)
            for (int v = -1; v <= 1; v += 2)
            {
                float a = x0 - u * halfX, b = z0 - v * halfZ;
                float t = length2 > 0f ? System.Math.Clamp(-(a * dx + b * dz) / length2, 0f, 1f) : 0f;
                a += t * dx;
                b += t * dz;
                if (a * a + b * b <= radius * radius) return true;
            }
            return false;
        }
    }

}
