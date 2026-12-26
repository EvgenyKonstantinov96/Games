using UnityEngine;

namespace ZombieSurvivalRun
{
    /// <summary>Distance-dependent art scrolling; no collisions or gameplay influence.
    /// Road and actual obstacles move at 1.0x speed, mid-city 0.18x, far-city 0.06x.
    /// This is intentional parallax, not a second procedural road.</summary>
    public sealed class ZSRParallaxCity : MonoBehaviour
    {
        readonly SkylineLayer[] layers = new SkylineLayer[2];
        const float RepeatLength = 180f;
        const float WrapZ = -27f;

        // Scroll each depth as a unit. A building only needs a local transform
        // change when it passes behind the camera or the layer starts a new lap.
        sealed class SkylineLayer
        {
            public readonly Transform Root;
            public readonly (Transform visual, Vector3 origin)[] Pieces;
            readonly float multiplier;
            double distance;
            int next;

            public SkylineLayer(Transform parent, int count, float speed)
            {
                Root = ZSRVisuals.Pivot("Skyline layer", parent, Vector3.zero);
                Pieces = new (Transform, Vector3)[count * 2];
                multiplier = speed;
            }

            void RestoreWrapped()
            {
                while (next > 0)
                {
                    var piece = Pieces[--next];
                    if (piece.visual != null) piece.visual.localPosition = piece.origin;
                }
            }

            public void Reset()
            {
                distance = 0;
                RestoreWrapped();
                Root.localPosition = Vector3.zero;
            }

            public void Advance(float travel)
            {
                // Keep a bounded shared phase, independent of each building's
                // starting depth and of rounding in the previous frame's pose.
                distance += (double)travel * multiplier;
                if (distance >= RepeatLength)
                {
                    distance %= RepeatLength;
                    RestoreWrapped();
                }
                Root.localPosition = Vector3.back * (float)distance;
                while (next < Pieces.Length && Pieces[next].origin.z - distance < WrapZ)
                {
                    var piece = Pieces[next++];
                    if (piece.visual != null)
                        piece.visual.localPosition = piece.origin + Vector3.forward * RepeatLength;
                }
            }
        }

        // All levels of a district share its first level's deterministic scenery.
        // Indexed rolls keep building choices independent of combat and spawn order.
        internal static ZSRLevelPlan DistrictSeed(int sector) =>
            new ZSRLevelPlan(sector * ZSRLevelPlan.SectorSize + 1);

        public static ZSRParallaxCity Create(Transform world, int chapter, GameObject panorama, Color fog, int sector = 0)
        {
            var go = new GameObject("SCENERY / independent parallax city (0.06x to 0.18x)");
            go.transform.SetParent(world, false);
            var city = go.AddComponent<ZSRParallaxCity>();
            var district = DistrictSeed(sector);
            if (panorama != null && panorama.TryGetComponent<Renderer>(out var renderer) &&
                renderer.sharedMaterial.HasProperty("_HorizonColor"))
            {
                var horizon = new MaterialPropertyBlock();
                horizon.SetColor("_HorizonColor", fog);
                // The evacuation plate is blue-grey throughout, while the
                // other plates already contain a sunset or refinery fires.
                horizon.SetColor("_SunsetTint", chapter switch
                {
                    2 => new Color(1.76f, 1.08f, .54f),
                    1 => new Color(1.01f, 1.18f, .88f),
                    _ => new Color(1.20f, 1.15f, .93f)
                });
                // Backlight a different cloud gap in each district. Match the
                // painted horizon of each sky in UV space, even on tablets.
                float offset = (district.Roll(29, 0) - .5f) * .10f;
                float power = .74f + .36f * district.Roll(29, 1);
                horizon.SetVector("_Afterglow", new Vector4(offset, chapter == 0 ? .137f : .075f,
                    power, chapter == 1 ? .075f : .18f));
                renderer.SetPropertyBlock(horizon);
            }
            city.Construct(chapter, district);
            return city;
        }

        void Construct(int chapter, ZSRLevelPlan district)
        {
            // The street row, mid-rise districts and distant towers pass at different speeds.
            for (int layer = 0; layer < layers.Length; layer++)
            {
                float speed = layer == 0 ? .18f : .06f;
                // Distinct strips in X let the slower blocks pass the fast
                // street without cutting through its facades or each other.
                float sideBase = layer == 0 ? 21.25f : 32.5f;
                int count = layer == 0 ? 8 : 10;
                var skyline = layers[layer] = new SkylineLayer(transform, count, speed);
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int i = 0; i < count; i++)
                    {
                        int slot = layer * 20 + (side > 0 ? 10 : 0) + i;
                        // Group the taller towers on one bank, leaving breaks in
                        // the opposing roofline for the chapter sky to show through.
                        bool highBank = (district.Sector % 2 == 0) == (side > 0);
                        float rise = district.Roll(20, slot) * (highBank ? 1f : .72f);
                        float h = layer == 0 ? 13f + 21f * rise : 24f + 25f * rise;
                        float z = WrapZ + (i + (side < 0 ? .27f : .76f)) * RepeatLength / count;
                        float x = side * (sideBase + district.Roll(21, slot) * (layer == 0 ? 2.35f : 4f));
                        var origin = new Vector3(x, 0, z);
                        var pivot = ZSRVisuals.Pivot("Parallax city district", skyline.Root, origin);
                        // The .27/.76 bank offsets interleave in wrap order.
                        skyline.Pieces[2 * i + (side < 0 ? 0 : 1)] = (pivot, origin);
                        float w = (layer == 0 ? 8f : 10f) + district.Roll(22, slot) * 2.4f;
                        float d = layer == 0 ? 6.6f : 8.8f;
                        int profile = (int)(district.Roll(23, slot) * 4f);
                        ZSRCityArchitecture.Place(pivot, chapter, profile, i % 2, Vector3.zero, new Vector3(w, h, d),
                            distant: true);
                    }
                }
            }
        }

        internal void ResetLayout()
        {
            foreach (var layer in layers) layer?.Reset();
        }

        void Update()
        {
            var game = ZSRGame.Instance;
            if (game == null || !game.IsRunning) return;
            float travel = game.PavementSpeed * game.FrameStep;
            if (travel <= 0f) return;
            foreach (var layer in layers) layer?.Advance(travel);
        }
    }
}
