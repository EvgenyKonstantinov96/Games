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
        const float RailReflectionInset = 2.40f;
        const float RailReflectionWidth = .95f;
        const float RailReflectionLength = 2.80f;
        const float RailReflectionOffset = 2.05f;
        const float RailReflectionStrength = .84f;
        const float LampReflectionInset = 3.06f;
        const float LampReflectionWidth = .85f;
        const float LampReflectionLength = 4.55f;
        const float LampReflectionOffset = 2.60f;
        const float LampReflectionStrength = .94f;
        const float ReflectionTintStrength = 1.65f;
        static Mesh movingDeck, distantDeck, movingPavement, distantPavement;
        static Material paintedMetal;
        static Material shoulderGlow;
        static Mesh shoulderGlowMesh;
        static readonly Mesh[] bridgeRepairs = new Mesh[2];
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
                // Brighten the optical tiles only. Concrete, rust and safety
                // paint still take their lighting entirely from the scene.
                material.SetColor("_EmissionColor", ZSRCampaignStyle.For(chapter).Accent * 1.55f);
                material.EnableKeyword("_EMISSION");
            }
            streetFixtures[chapter] = material;
            return material;
        }

        // Both banks scroll with the same 46 m section. Keep the two layouts
        // shared across districts, with no readable copies of imported meshes.
        internal static void PlaceBridgeRepairs(Transform road, float length, float railX, int chapter, int variant)
        {
            if (bridgeRepairs[variant] == null)
                bridgeRepairs[variant] = BuildBridgeRepairs(length, railX, variant);
            PlaceSurface(road, bridgeRepairs[variant], FixtureSurface(chapter), 0f, 0f);
        }

        static Mesh BuildBridgeRepairs(float length, float railX, int variant)
        {
            const int concrete = 0, steel = 2, rust = 8, stripe = 9, zinc = 12, cracked = 13, glass = 14;
            var vertices = new List<Vector3>(1600);
            var uv = new List<Vector2>(1600);
            var indices = new List<int>(2400);
            for (int side = -1; side <= 1; side += 2)
            {
                // Work in positive bank coordinates, reversing winding on the left.
                Vector3 P(float x, float y, float z) => new Vector3(side * (railX + x), y, z);
                void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int tile)
                {
                    int i = vertices.Count;
                    vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                    int second = side > 0 ? i + 1 : i + 3, last = side > 0 ? i + 3 : i + 1;
                    indices.Add(i); indices.Add(second); indices.Add(i + 2);
                    indices.Add(i); indices.Add(i + 2); indices.Add(last);
                    // Preserve the 16 px gutter of the shared 128 px atlas cells.
                    float u = (tile % 4 + .13f) * .25f, v = (3 - tile / 4 + .13f) * .25f;
                    const float span = .74f * .25f;
                    uv.Add(new Vector2(u, v)); uv.Add(new Vector2(u + span, v));
                    uv.Add(new Vector2(u + span, v + span)); uv.Add(new Vector2(u, v + span));
                }

                // Canted blocks share the same profile, from slumped concrete to
                // the inset signal hoods. Offset the top ring to lean broken edges.
                void Block(float x, float z, float y0, float y1, float rx, float rz, int tile,
                    float taper = 1f, float drift = 0f, int inward = -1, int front = -1)
                {
                    Vector3 A(float i, float j) => P(x + i * rx, y0, z + j * rz);
                    Vector3 B(float i, float j) => P(x + i * rx * taper, y1, z + drift + j * rz * taper);
                    var a = A(-1,-1); var b = A(-1,1); var c = A(1,1); var d = A(1,-1);
                    var e = B(-1,-1); var f = B(-1,1); var g = B(1,1); var h = B(1,-1);
                    Quad(a,b,f,e,inward < 0 ? tile : inward);
                    Quad(b,c,g,f,tile);
                    Quad(c,d,h,g,tile);
                    Quad(d,a,e,h,front < 0 ? tile : front);
                    Quad(e,f,g,h,tile);
                    if (y0 > 0) Quad(d,c,b,a,tile);
                }

                // Align the chamfered curb and dark expansion joints with
                // the eleven guardrail bays. No end caps at the module seams.
                for (int bay = 0; bay < 11; bay++)
                {
                    float z0 = length * (bay / 11f - .5f);
                    float z1 = length * ((bay + 1) / 11f - .5f);
                    int tile = (bay + variant) % 3 == 0 ? cracked : concrete;
                    void Strip(float x, float y, float x1, float y1, int cell)
                    {
                        Quad(P(x,y,z0), P(x,y,z1), P(x1,y1,z1), P(x1,y1,z0), cell);
                    }
                    Strip(-.13f, 0f, -.13f, .085f, tile);
                    Strip(-.13f, .085f, -.106f, .11f, zinc);
                    Strip(-.106f, .11f, .13f, .11f, tile);
                    Strip(.13f, .11f, .13f, 0f, tile);
                    if (bay > 0) Block(0f, z0, 0f, .125f, .137f, .052f, steel);
                }

                // Keep installations beyond the rail and clear of the lamp,
                // gantry, tower and buildings for every chapter. Stagger the
                // high and broken ends so the two banks do not mirror.
                for (int end = -1; end <= 1; end += 2)
                {
                    bool high = end * side == (variant == 0 ? 1 : -1);
                    float z = end * (high ? 17.4f : 18.55f);
                    float top = high ? 1.33f : .88f;
                    Block(.66f, z, 0, .41f, .39f, 1.68f, cracked, .84f);
                    Block(.66f, z, .38f, top, .31f, 1.38f, concrete, .79f, .13f, cracked);
                    Block(.66f, z + .13f, top - .03f, top + .08f, .264f, 1.12f, zinc);
                    // Sagging steel and fragments from the damaged end.
                    Block(.53f, z - 1.9f, 0f, .34f, .28f, .35f, cracked, .71f, .13f);
                    Block(.76f, z - 2.42f, 0f, .15f, .22f, .24f, concrete, .46f, -.09f);
                    Block(.74f, z - 1.93f, .10f, .74f, .047f, .048f, rust, 1f, -.46f);
                    if (high)
                    {
                        Block(.66f, z - .29f, top, 1.95f, .107f, .54f, steel, 1f, -.09f, stripe);
                        Block(.66f, z - .38f, 1.93f, 2.13f, .159f, .64f, steel, 1f, 0f, glass, glass);
                        Block(.66f, z - .38f, 2.11f, 2.19f, .21f, .68f, zinc, .89f);
                    }
                }
            }
            var mesh = new Mesh { name = "Bridge curbs, damaged parapets and emergency beacons" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            return mesh;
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

        internal static float SillOffset(float length, int marker)
        {
            return length * ((marker + .5f) / 11f - .5f) - .69f;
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
                    float lensZ = SillOffset(length, marker);
                    // Break the mirrored rhythm of the longer wet streaks.
                    // Their source lenses and short spill stay on the rail.
                    float shift = side * ((marker % 4 == 0) ? .40f : -.40f);
                    Spill(outerX - RailReflectionInset + shift, post - RailReflectionOffset + shift,
                        RailReflectionWidth, RailReflectionLength, RailReflectionStrength, 0f);
                    Spill(outerX - .73f, lensZ - .56f, .46f, .89f, .88f, 0f);
                    SillLight(lensZ);
                }
                float lampZ = side < 0 ? -10f : 12f;
                // The taller service lamps reflect blue-white light on the inner
                // apron. Encode the source in unused vertex colour, not a new pass.
                Spill(outerX - LampReflectionInset, lampZ - LampReflectionOffset,
                    LampReflectionWidth, LampReflectionLength, LampReflectionStrength, 1f);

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
                    var c = P(.119f, .34f, .46f);
                    var d = P(.119f, .34f, -.46f);
                    var e = P(-.04f, .34f, -.46f);
                    // V = [-3, -2] maps the whole lens, including its metal bezel.
                    // One surface per face avoids alpha stacking during the distance fade.
                    var core = new Color(1f, .92f, .66f);
                    Face(a, b, c, d, core, -3f, -2f);
                    Face(d, c, P(-.04f, .34f, .46f), e, new Color(.44f, .50f, .56f));
                    Face(a, P(-.04f, .108f, -.55f), e, d, core, -3f, -2f);
                }

                void Spill(float offset, float z, float w, float h, float strength, float highLamp)
                {
                    // The 128 px ripple narrows at both ends. Follow its silhouette
                    // without rescaling either the reflection or the asphalt UVs.
                    const float trim = 3f / 128f;
                    float near = z - h;
                    float joint = (-half - near) / (2f * h);
                    Band(trim, .5f);
                    Band(.5f, 1f - trim);

                    void Band(float v0, float v1)
                    {
                        if (joint > v0) Slice(v0, Mathf.Min(joint, v1), length);
                        if (joint < v1) Slice(Mathf.Max(joint, v0), v1, 0f);
                    }

                    void Slice(float v0, float v1, float wrap)
                    {
                        float u0 = Mathf.Abs(v0 - .5f) * (39.5f / 128f);
                        float u1 = Mathf.Abs(v1 - .5f) * (39.5f / 128f);
                        Vector3 Point(float u, float v) => new Vector3(
                            side * (offset + (v - .5f) * .24f) + (2f * u - 1f) * w,
                            -.015f, near + 2f * h * v + wrap);
                        Face(Point(u0, v0), Point(1f - u0, v0), Point(1f - u1, v1), Point(u1, v1),
                            new Color(highLamp, 1f, 1f, strength), v0, v1, u0, u1);
                    }
                }
            }

            var mesh = new Mesh { name = "Bridge sill lights, lane studs and wet reflections" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetColors(tint);
            mesh.SetTriangles(triangles, 0);
            mesh.UploadMeshData(true);
            return mesh;

            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color,
                float v0 = -1f, float v1 = -1f, float inset0 = 0f, float inset1 = 0f)
            {
                int i = vertices.Count;
                Add(a, inset0, v0);
                Add(b, 1f - inset0, v0);
                Add(c, 1f - inset1, v1);
                Add(d, inset1, v1);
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

        internal static Mesh IntactDeck => movingDeck;

        public static MeshFilter PlaceRoadDeck(Transform track, float width, float length)
        {
            if (movingDeck == null) movingDeck = BuildDeckMesh(width, length, .45f);
            if (movingPavement == null) movingPavement = BuildPavementMesh(width, length);
            var deck = PlaceSurface(track, movingDeck, ZSRVisuals.AsphaltDeluxe, -.025f, 0f);
            PlaceSurface(track, movingPavement, ZSRVisuals.ConcreteDeluxe, 0f, 0f);
            return deck;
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
            mesh.UploadMeshData(true);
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
            mesh.UploadMeshData(true);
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

        static MeshFilter PlaceSurface(Transform parent, Mesh mesh, Material material, float y, float z)
        {
            var surface = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            surface.transform.SetParent(parent, false);
            surface.transform.localPosition = new Vector3(0f, y, z);
            var filter = surface.GetComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return filter;
        }

        // The last moving deck can end at z=124 just before recycling.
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
