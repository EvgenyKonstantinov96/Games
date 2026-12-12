using System.Collections.Generic;
using UnityEngine;

namespace ZombieSurvivalRun
{
    /// <summary>One shared material for the UV-mapped road hazards and gate pylons.</summary>
    public static class ZSRTrackArt
    {
        // The road texture spans the carriageway exactly once across and repeats every 23 m.
        // Paint, drains and cracks share UVs and therefore stay in contact under grazing light.
        public const float SurfaceRepeatLength = 23f;
        const float RailReflectionInset = 1.24f;
        const float RailReflectionWidth = .95f;
        const float RailReflectionLength = 2.63f;
        const float RailReflectionOffset = 2.05f;
        const float RailReflectionStrength = .72f;
        const float LampReflectionInset = 2.75f;
        const float LampReflectionWidth = 1.10f;
        const float LampReflectionLength = 4.55f;
        const float LampReflectionOffset = 2.60f;
        const float LampReflectionStrength = .94f;
        const float ReflectionTintStrength = 1.65f;
        static Mesh movingDeck, distantDeck, movingPavement, distantPavement;
        static Material paintedMetal;
        static Material shoulderGlow;
        static Mesh shoulderGlowMesh;
        static Material hazardMaterial;
        static Mesh hazardMesh;
        static readonly Material[] landscapeLenses = new Material[3];
        static readonly Material[] streetFixtures = new Material[3];

        public static void PlaceChapterLandmark(Transform track, int chapter, int segment, bool bossLevel)
        {
            // The second gantry in each circuit is reserved for boss runs.
            if (segment != 1 && (segment != 3 || !bossLevel)) return;
            var style = ZSRCampaignStyle.For(chapter);
            var station = ZSRVisuals.Pivot("Chapter landmark / " + style.Landmark, track,
                new Vector3(0f, 0f, segment == 1 ? 7f : -10f));
            ZSRVisuals.MeshPart("track_chapter_" + style.Landmark, "Authored roadside structure", station,
                Vector3.zero, Vector3.one, Surface);
            Material light = GuideLight(chapter);
            Vector3 sign = chapter == 0 ? new Vector3(0f, 7.15f, -.88f) : chapter == 1 ?
                new Vector3(0f, 6.11f, -1.27f) : new Vector3(0f, 6.40f, -.85f);
            if (chapter == 1)
            {
                ZSRVisuals.Box("Refinery suspended placard", station, sign + Vector3.forward * .09f,
                    new Vector3(4.55f, .54f, .16f), ZSRVisuals.Gunmetal);
                if (segment == 1) ZSRVisuals.WreckFire(station, new Vector3(-7.25f, 9.02f, .95f));
            }
            string wording = bossLevel && segment == 3 ? "DANGER / BOSS" : style.RoadSign;
            ZSRVisuals.WorldText(wording, station, sign, .48f, style.Accent).fontStyle = FontStyle.Bold;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 lens = chapter == 0 ? new Vector3(side * 5.93f, 5.32f, -.49f) : chapter == 1 ?
                    new Vector3(side * 7.25f, 6.83f, -1.63f) : new Vector3(side * 6.20f, 7.07f, -1.14f);
                ZSRVisuals.Box("Chapter signal lens", station, lens, new Vector3(.59f, .13f, .055f), light);
            }
        }

        public static MeshRenderer PlaceHazardMark(Transform parent, float halfWidth, float leadingEdge)
        {
            if (hazardMaterial == null)
            {
                var shader = Resources.Load<Shader>("ProductionArt/ZSRCombatFX");
                if (shader == null || !shader.isSupported) return null;
                hazardMaterial = new Material(shader) { name = "Road hazard projections" };
            }
            if (hazardMesh == null)
            {
                var vertices = new List<Vector3>();
                var triangles = new List<int>();
                var colors = new List<Color>();
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int row = 0; row < 3; row++)
                    {
                        float z = -4.7f + row * .86f;
                        AddStripe(side * .91f, z - .32f, side * .61f, z + .20f, .045f, .46f + row * .16f);
                    }
                    AddStripe(side * .94f, -2.30f, side * .94f, -.34f, .040f, .84f);
                }
                // A bold, broken leading line remains readable at a grazing
                // camera angle while leaving the surface texture visible.
                for (int tile = -2; tile <= 2; tile++)
                {
                    float x = tile * .37f;
                    AddStripe(x - .13f, -.56f, x + .13f, -.18f, .046f, .92f);
                }
                hazardMesh = new Mesh { name = "Hazard approach brackets and leading line" };
                hazardMesh.SetVertices(vertices);
                hazardMesh.SetTriangles(triangles, 0);
                hazardMesh.SetColors(colors);

                void AddStripe(float x0, float z0, float x1, float z1, float width, float alpha)
                {
                    int index = vertices.Count;
                    vertices.Add(new Vector3(x0 - width, .021f, z0));
                    vertices.Add(new Vector3(x0 + width, .021f, z0));
                    vertices.Add(new Vector3(x1 + width, .021f, z1));
                    vertices.Add(new Vector3(x1 - width, .021f, z1));
                    triangles.AddRange(new[] { index, index + 2, index + 1, index, index + 3, index + 2 });
                    for (int i = 0; i < 4; i++) colors.Add(new Color(1f, 1f, 1f, alpha));
                }
            }

            var mark = new GameObject("Road hazard guide", typeof(MeshFilter), typeof(MeshRenderer));
            mark.transform.SetParent(parent, false);
            mark.transform.localPosition = Vector3.back * leadingEdge;
            mark.transform.localScale = new Vector3(halfWidth, 1f, 1f);
            mark.GetComponent<MeshFilter>().sharedMesh = hazardMesh;
            var renderer = mark.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = hazardMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        internal static Color HazardGuideTint(float gap, float pavementSpeed, bool inPath, float elapsed)
        {
            if (gap <= 0f || pavementSpeed <= 0f) return Color.clear;
            // Show the warning on a time-to-contact basis in both run and walk.
            float seconds = gap / pavementSpeed;
            float strength = Mathf.Clamp01((1.85f - seconds) / .45f);
            float imminent = inPath ? Mathf.Clamp01((.67f - seconds) / .52f) : 0f;
            float pulse = .9f + .1f * Mathf.Sin(elapsed * 8f) * imminent;
            return new Color(1f, Mathf.Lerp(.68f, .30f, imminent), .12f,
                strength * pulse * (inPath ? .96f : .52f));
        }

        public static Material GuideLight(int chapter)
        {
            if (landscapeLenses[chapter] == null)
                landscapeLenses[chapter] = ZSRVisuals.Mat(ZSRCampaignStyle.For(chapter).Accent, .34f, 1.05f);
            return landscapeLenses[chapter];
        }

        public static Material FixtureSurface(int chapter)
        {
            if (streetFixtures[chapter] != null) return streetFixtures[chapter];
            var material = Surface;
            var optics = Resources.Load<Texture2D>("ProductionArt/TrackPropAtlas_emission");
            if (optics != null && material.HasProperty("_EmissionMap"))
            {
                material = new Material(material) { name = "Street fixtures / " + (chapter + 1) };
                material.SetTexture("_EmissionMap", optics);
                material.SetColor("_EmissionColor", ZSRCampaignStyle.For(chapter).Accent * 1.18f);
                material.EnableKeyword("_EMISSION");
            }
            streetFixtures[chapter] = material;
            return material;
        }

        public static void PlaceShoulderGlows(Transform road, float length, float outerX, Color chapterTint)
        {
            if (shoulderGlow == null)
            {
                var shader = Resources.Load<Shader>("ProductionArt/ZSRBridgeLight");
                var texture = Resources.Load<Texture2D>("ProductionArt/RoadReflection");
                var surface = Resources.Load<Texture2D>("ProductionArt/Highway_surface");
                if (shader == null || !shader.isSupported || texture == null || surface == null) return;
                shoulderGlow = new Material(shader)
                {
                    name = "Wet asphalt / reflected street optics",
                    renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 20
                };
                shoulderGlow.SetTexture("_BaseMap", texture);
                shoulderGlow.SetTexture("_Surface", surface);
            }
            if (shoulderGlowMesh == null)
                shoulderGlowMesh = BuildBridgeLights(length, outerX, movingDeck.bounds.size.x);

            var layer = new GameObject("Road shoulder reflections", typeof(MeshFilter), typeof(MeshRenderer));
            layer.transform.SetParent(road, false);
            layer.GetComponent<MeshFilter>().sharedMesh = shoulderGlowMesh;
            var renderer = layer.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = shoulderGlow;
            var tintBlock = new MaterialPropertyBlock();
            tintBlock.SetColor("_Tint", new Color(chapterTint.r * ReflectionTintStrength,
                chapterTint.g * ReflectionTintStrength, chapterTint.b * ReflectionTintStrength, 1f));
            renderer.SetPropertyBlock(tintBlock);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // One cached mesh for all four sections. The second UV pair follows
        // the deck exactly so a glint is strongest over standing water.
        static Mesh BuildBridgeLights(float length, float outerX, float deckWidth)
        {
            var vertices = new List<Vector3>(768);
            var uv = new List<Vector4>(768);
            var tint = new List<Color>(768);
            var triangles = new List<int>(1152);
            float half = length * .5f;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int marker = 0; marker < 11; marker += 2)
                {
                    float post = length * ((marker + .5f) / 11f - .5f);
                    // Each upper, inset lens on track_guardrail is 69 cm before its post.
                    float lensZ = post - .69f;
                    Spill(outerX - RailReflectionInset, post - RailReflectionOffset,
                        RailReflectionWidth, RailReflectionLength, RailReflectionStrength);
                    Spill(outerX - .73f, lensZ - .56f, .46f, .89f, .88f);
                    SillLight(lensZ);
                }
                float lampZ = side < 0 ? -10f : 12f;
                Spill(outerX - LampReflectionInset, lampZ - LampReflectionOffset,
                    LampReflectionWidth, LampReflectionLength, LampReflectionStrength);

                // Six worn lane dashes per 23 m tile. The raised reflectors sit
                // halfway between dashes and below foot contact height.
                const float period = SurfaceRepeatLength / 6f;
                for (float z = -half + period * .5f; z < half; z += period)
                {
                    float x = side * 1.8f;
                    Vector3 left = new Vector3(x - .076f, -.018f, z - .088f);
                    Vector3 right = left + Vector3.right * .152f;
                    Vector3 a = left + new Vector3(.018f, .020f, .050f);
                    Vector3 b = right + new Vector3(-.018f, .020f, .050f);
                    Face(left, right, b, a, new Color(.76f, .83f, .87f));
                    Face(a, b, b + Vector3.forward * .083f, a + Vector3.forward * .083f,
                        new Color(.48f, .56f, .61f));
                }

                void SillLight(float z)
                {
                    // A narrow, tapered metal shoe with an inset amber strip
                    // and a reflector on the approach end, outside the run corridor.
                    Vector3 P(float inset, float y, float dz) => new Vector3(side * (outerX - inset), y, z + dz);
                    var a = P(.119f, .108f, -.55f);
                    var b = P(.119f, .108f, .55f);
                    var c = P(.119f, .249f, .46f);
                    var d = P(.119f, .249f, -.46f);
                    var e = P(-.04f, .249f, -.46f);
                    Face(a, b, c, d, new Color(.11f, .14f, .19f));
                    Face(d, c, P(-.04f, .249f, .46f), e, new Color(.44f, .50f, .56f));
                    Face(a, d, e, P(-.04f, .108f, -.55f), new Color(.31f, .32f, .33f));
                    Face(P(.124f, .129f, -.44f), P(.124f, .129f, .44f),
                         P(.124f, .224f, .39f), P(.124f, .224f, -.39f), new Color(1f, .42f, .07f));
                    Face(P(.126f, .156f, -.38f), P(.126f, .156f, .38f),
                         P(.126f, .199f, .36f), P(.126f, .199f, -.36f), new Color(1f, .89f, .62f));
                    Face(P(.104f, .130f, -.54f), P(.104f, .22f, -.483f),
                         P(-.015f, .22f, -.483f), P(-.015f, .130f, -.54f), new Color(1f, .72f, .18f));
                }

                void Spill(float offset, float z, float w, float h, float strength)
                {
                    // Split footprints at the joint instead of clamping the
                    // first lens to a different offset or cutting off its tail.
                    float near = z - h, far = z + h;
                    if (near < -half) Slice(near + length, half, 0f, (-half - near) / (2f * h));
                    Slice(Mathf.Max(-half, near), far, Mathf.Max(0f, -half - near) / (2f * h), 1f);

                    void Slice(float z0, float z1, float v0, float v1)
                    {
                        float x = side * offset;
                        // Angle the streaks toward the camera on either shoulder.
                        float Left(float v) => x - w + side * (v - .5f) * .24f;
                        const float y = -.015f;
                        Face(new Vector3(Left(v0), y, z0), new Vector3(Left(v0) + w * 2f, y, z0),
                             new Vector3(Left(v1) + w * 2f, y, z1), new Vector3(Left(v1), y, z1),
                             new Color(1f, 1f, 1f, strength), v0, v1);
                    }
                }
            }

            var mesh = new Mesh { name = "Bridge sill lights, lane studs and wet reflections" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetColors(tint);
            mesh.SetTriangles(triangles, 0);
            return mesh;

            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, float v0 = -1f, float v1 = -1f)
            {
                int i = vertices.Count;
                Add(a, 0f, v0);
                Add(b, 1f, v0);
                Add(c, 1f, v1);
                Add(d, 0f, v1);
                triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 1);
                triangles.Add(i); triangles.Add(i + 3); triangles.Add(i + 2);

                void Add(Vector3 point, float u, float v)
                {
                    vertices.Add(point);
                    tint.Add(color);
                    uv.Add(new Vector4(u, v, .5f + point.x / deckWidth, (point.z + half) / SurfaceRepeatLength));
                }
            }
        }

        public static void PlaceRoadDeck(Transform track, float width, float length)
        {
            if (movingDeck == null) movingDeck = BuildDeckMesh(width, length, .45f);
            if (movingPavement == null) movingPavement = BuildPavementMesh(width, length);
            PlaceSurface(track, movingDeck, ZSRVisuals.AsphaltDeluxe, -.025f, 0f);
            PlaceSurface(track, movingPavement, ZSRVisuals.ConcreteDeluxe, 0f, 0f);
        }

        static Mesh BuildPavementMesh(float width, float length)
        {
            // Both sidewalks continue beneath the city blocks. A shallow
            // drainage channel separates the raised walkway and service apron.
            var section = new[] { new Vector2(width * .5f, -.43f), new Vector2(width * .5f, 0f),
                new Vector2(7.15f, 0f), new Vector2(7.20f, -.055f), new Vector2(7.28f, -.055f),
                new Vector2(7.35f, 0f), new Vector2(49f, 0f) };
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int side = -1; side <= 1; side += 2)
            {
                for (int band = 1; band < section.Length; band++)
                {
                    Vector2 a = section[side > 0 ? band - 1 : band];
                    Vector2 b = section[side > 0 ? band : band - 1];
                    int first = vertices.Count;
                    Corner(a, 0f);
                    Corner(a, length);
                    Corner(b, length);
                    Corner(b, 0f);
                    triangles.AddRange(new[] { first, first+1, first+2, first, first+2, first+3 });
                }

                void Corner(Vector2 point, float z)
                {
                    vertices.Add(new Vector3(side * point.x, point.y, z - length * .5f));
                    // Account for the shared concrete material's 2.2 x 5 tiling.
                    // A 46 m road module contains exactly twenty 2.3 m tiles.
                    uv.Add(new Vector2((side * point.x + point.y) / (2.2f * 2.3f), z / (5f * 2.3f)));
                }
            }
            var mesh = new Mesh { name = "Sidewalks and city foundations" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;
        }

        static Mesh BuildDeckMesh(float width, float length, float thickness)
        {
            float x = width * .5f;
            float z = length * .5f;
            float repeats = length / SurfaceRepeatLength;
            var mesh = new Mesh { name = "Bridge deck with lane-aligned UVs" };
            var vertices = new List<Vector3>(12);
            var uv = new List<Vector2>(12);
            var indices = new List<int>(18);
            var left = new Vector3(-x, 0f, -z);
            var right = new Vector3(x, 0f, -z);
            var end = Vector3.forward * length;
            var down = Vector3.down * thickness;
            Face(left, right, 0f, 1f);
            Face(left + down, left, .002f, .012f);
            Face(right, right + down, .988f, .998f);
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;

            void Face(Vector3 a, Vector3 b, float u0, float u1)
            {
                int i = vertices.Count;
                vertices.Add(a);
                vertices.Add(a + end);
                vertices.Add(b + end);
                vertices.Add(b);
                uv.Add(new Vector2(u0, 0f));
                uv.Add(new Vector2(u0, repeats));
                uv.Add(new Vector2(u1, repeats));
                uv.Add(new Vector2(u1, 0f));
                indices.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
        }

        static void PlaceSurface(Transform parent, Mesh mesh, Material material, float y, float z)
        {
            var surface = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            surface.transform.SetParent(parent, false);
            surface.transform.localPosition = new Vector3(0f, y, z);
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // The last moving deck can end at z=92 just before recycling.
        // Overlap underneath it and extend beyond the far clip in the haze.
        public static GameObject BuildDistantDeck(Transform world)
        {
            const float center = 164f, length = 156f;
            var bridge = ZSRVisuals.Pivot("Distant continuation of the bridge", world, Vector3.zero);
            if (distantDeck == null) distantDeck = BuildDeckMesh(9.7f, length, .20f);
            if (distantPavement == null) distantPavement = BuildPavementMesh(9.7f, length);
            PlaceSurface(bridge, distantDeck, ZSRVisuals.AsphaltDeluxe, -.06f, center);
            PlaceSurface(bridge, distantPavement, ZSRVisuals.ConcreteDeluxe, -.09f, center);
            for (int side = -1; side <= 1; side += 2)
                ZSRVisuals.Box("Distant bridge parapet", bridge, new Vector3(side * 4.98f, .39f, center),
                    new Vector3(.082f, .13f, length), ZSRVisuals.Armor);
            return bridge.gameObject;
        }

        public static Material Surface
        {
            get
            {
                if (paintedMetal == null)
                {
                    paintedMetal = ZSRVisuals.MatWithTexture(Color.white, "ProductionArt/TrackPropAtlas", .31f,
                        missingTextureColor: new Color(.24f, .27f, .3f));
                    var finish = Resources.Load<Texture2D>("ProductionArt/TrackPropAtlas_surface");
                    if (finish != null && paintedMetal.HasProperty("_MetallicGlossMap"))
                    {
                        paintedMetal.SetTexture("_MetallicGlossMap",finish);
                        paintedMetal.SetFloat("_Smoothness",1f);
                        paintedMetal.EnableKeyword("_METALLICSPECGLOSSMAP");
                    }
                    paintedMetal.name = "Track prop surface / shared";
                }
                return paintedMetal;
            }
        }
    }
}
