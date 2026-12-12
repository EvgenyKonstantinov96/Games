using System.Collections.Generic;
using UnityEngine;

namespace ZombieSurvivalRun
{
    /// <summary>Distance-dependent art scrolling; no collisions or gameplay influence.
    /// Road and actual obstacles move at 1.0x speed, mid-city 0.18x, far-city 0.06x.
    /// This is intentional parallax, not a second procedural road.</summary>
    public sealed class ZSRParallaxCity : MonoBehaviour
    {
        readonly List<(Transform visual, Vector3 origin, float multiplier)> pieces = new(36);
        const float RepeatLength = 180f;
        const float WrapZ = -27f;

        // All levels of a district share its first level's deterministic scenery.
        // Indexed rolls keep building choices independent of combat and spawn order.
        internal static ZSRLevelPlan DistrictSeed(int sector) =>
            new ZSRLevelPlan(sector * ZSRLevelPlan.SectorSize + 1);

        public static ZSRParallaxCity Create(Transform world, int chapter, GameObject panorama, Color fog, int sector = 0)
        {
            var go = new GameObject("SCENERY / independent parallax city (0.06x to 0.18x)");
            go.transform.SetParent(world, false);
            var city = go.AddComponent<ZSRParallaxCity>();
            if (panorama != null && panorama.TryGetComponent<Renderer>(out var renderer) &&
                renderer.sharedMaterial.HasProperty("_HorizonColor"))
            {
                var horizon = new MaterialPropertyBlock();
                horizon.SetColor("_HorizonColor", fog);
                renderer.SetPropertyBlock(horizon);
            }
            city.Construct(chapter, DistrictSeed(sector));
            return city;
        }

        void Construct(int chapter, ZSRLevelPlan district)
        {
            // The street row, mid-rise districts and distant towers pass at different speeds.
            for (int layer = 0; layer < 2; layer++)
            {
                float speed = layer == 0 ? .18f : .06f;
                float sideBase = layer == 0 ? 17.5f : 31f;
                int count = layer == 0 ? 8 : 10;
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int i = 0; i < count; i++)
                    {
                        int slot = layer * 20 + (side > 0 ? 10 : 0) + i;
                        // Group the taller towers on one bank, leaving breaks in
                        // the opposing roofline for the chapter sky to show through.
                        bool highBank = (district.Sector % 2 == 0) == (side > 0);
                        float rise = district.Roll(20, slot) * (highBank ? 1f : .65f);
                        float h = layer == 0 ? 11f + 19f * rise : 19f + 29f * rise;
                        float z = WrapZ + (i + (side < 0 ? .27f : .76f)) * RepeatLength / count;
                        float x = side * (sideBase + district.Roll(21, slot) * 6.2f);
                        var origin = new Vector3(x, 0, z);
                        var pivot = ZSRVisuals.Pivot("Parallax city district", transform, origin);
                        pieces.Add((pivot, origin, speed));
                        float w = (layer == 0 ? 8f : 10f) + district.Roll(22, slot) * 2.4f;
                        float d = layer == 0 ? 8.4f : 11f;
                        int profile = (int)(district.Roll(23, slot) * 4f);
                        ZSRCityArchitecture.Place(pivot, chapter, profile, i % 2, Vector3.zero, new Vector3(w, h, d));
                    }
                }
            }
        }

        internal void ResetLayout()
        {
            foreach (var cluster in pieces) cluster.visual.localPosition = cluster.origin;
        }

        void Update()
        {
            if (ZSRGame.Instance == null || !ZSRGame.Instance.IsRunning) return;
            float frame = ZSRGame.Instance.FrameStep;
            float travel = ZSRGame.Instance.PavementSpeed * frame;
            foreach (var cluster in pieces)
            {
                if (cluster.visual == null) continue;
                Vector3 p = cluster.visual.localPosition;
                p.z -= travel * cluster.multiplier;
                if (p.z < WrapZ) p.z += RepeatLength;
                cluster.visual.localPosition = p;
            }
        }
    }
}
