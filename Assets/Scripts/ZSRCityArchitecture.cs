using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZombieSurvivalRun
{
    static class ZSRCityArchitecture
    {
        static readonly Material[] ChapterMaterials = new Material[3];
        static readonly Material[] DistantMaterials = new Material[3];
        static Mesh watchtower;

        // Two abandoned posts in the 184 m circuit. Keep the tower on the
        // same moving deck as its railing, in the gap between facade rows.
        public static void PlaceWatchtower(Transform road, int chapter, int segment)
        {
            if (segment != 1 && segment != 3) return;
            if (watchtower == null) watchtower = BuildWatchtower();
            var frame = ZSRVisuals.Pivot("Observation tower", road, TowerOrigin(segment));
            frame.gameObject.AddComponent<MeshFilter>().sharedMesh = watchtower;
            var renderer = frame.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = ZSRTrackArt.FixtureSurface(chapter);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            FadeIntoHaze(frame, renderer, false);
        }

        static Vector3 TowerOrigin(int segment)
        {
            return segment == 1 ? new Vector3(7.12f, 0, 1.75f) : new Vector3(-7.68f, 0, -1.75f);
        }

        static Mesh BuildWatchtower()
        {
            // Shared TrackPropAtlas cells, including the fixture emission mask.
            const int concrete = 0, steel = 2, rust = 8, stripe = 9, zinc = 12, lamp = 14;
            var vertices = new List<Vector3>(1440);
            var uv = new List<Vector2>(1440);
            var indices = new List<int>(2160);

            void Face(Vector3 p, Vector3 u, Vector3 v, int tile)
            {
                int a = vertices.Count;
                vertices.Add(p - u - v); vertices.Add(p + u - v);
                vertices.Add(p + u + v); vertices.Add(p - u + v);
                indices.Add(a); indices.Add(a + 1); indices.Add(a + 2);
                indices.Add(a); indices.Add(a + 2); indices.Add(a + 3);
                // Stay inside the 16 px gutter of each 128 px tile.
                float x = (tile % 4 + .13f) * .25f, y = (3 - tile / 4 + .13f) * .25f;
                const float span = .74f * .25f;
                uv.Add(new Vector2(x, y)); uv.Add(new Vector2(x + span, y));
                uv.Add(new Vector2(x + span, y + span)); uv.Add(new Vector2(x, y + span));
            }

            void Girder(Vector3 p, Vector3 u, Vector3 v, Vector3 w, int tile, int lens = -1)
            {
                Face(p - w, -u, v, lens >= 0 ? lens : tile); Face(p + w, u, v, tile);
                Face(p - u, w, v, tile); Face(p + u, -w, v, tile);
                Face(p - v, u, w, tile); Face(p + v, u, -w, tile);
            }

            void Part(float x, float y, float z, float width, float height, float depth, int tile, int lens = -1)
            {
                Girder(new Vector3(x, y, z), Vector3.right * (.5f * width), Vector3.up * (.5f * height),
                    Vector3.forward * (.5f * depth), tile, lens);
            }

            void Brace(Vector3 from, Vector3 to, Vector3 normal)
            {
                var along = (to - from) * .5f;
                var across = Vector3.Cross(normal, along).normalized;
                Girder((from + to) * .5f, along, across * .085f, normal * .06f, rust);
            }

            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 1.02f;
                for (int end = -1; end <= 1; end += 2)
                {
                    float z = end * .89f;
                    Part(x, .28f, z, .58f, .56f, .58f, concrete);
                    Part(x, 3.48f, z, .22f, 6.04f, .22f, steel);
                    Part(x, 3.28f, z, .31f, .42f, .31f, zinc);
                    Part(side * 1.48f, 7.28f, end * 1.14f, .11f, 1.34f, .11f, steel);
                }
                // Offset the crossing steel diagonals on opposite sides of the joint.
                for (int tier = 0; tier < 2; tier++)
                {
                    float y = .62f + tier * 2.81f;
                    float z = -.89f + side * .069f;
                    Brace(new Vector3(x, y, z), new Vector3(-x, y + 2.63f, z), Vector3.forward);
                    Brace(new Vector3(x, y, -.89f * side), new Vector3(x, y + 2.63f, .89f * side), Vector3.right);
                }
                Part(0, 3.28f, side * .89f, 2.06f, .17f, .16f, steel);
                Part(x, 3.28f, 0, .19f, .17f, 1.86f, steel);
                Part(0, 6.15f, side * .9f, 3.04f, .36f, .28f, steel);

                foreach (float y in new[] { 7.24f, 7.89f })
                {
                    Part(0, y, side * 1.14f, 2.96f, .1f, .09f, zinc);
                    Part(side * 1.48f, y, 0, .09f, .1f, 2.28f, zinc);
                }
                // Recessed, downward-angled floodlights on the front crossbar.
                Girder(new Vector3(side * .73f, 6.09f, -1.22f), Vector3.right * .52f,
                    new Vector3(0, .205f, -.079f), new Vector3(0, .056f, .145f), steel, lamp);
                Part(side * .73f, 6.34f, -1.24f, 1.15f, .10f, .63f, zinc);
            }
            Part(0, 6.5f, 0, 3.26f, .32f, 2.67f, steel, stripe);
            Part(.82f, 7.06f, .34f, .82f, .82f, .72f, rust);
            Part(-.93f, 8.1f, .69f, .15f, 3f, .15f, steel);
            Part(-.93f, 9.3f, .69f, 1.12f, .13f, .14f, zinc);
            Part(-.93f, 9.66f, .69f, .29f, .24f, .29f, steel, lamp);
            var mesh = new Mesh { name = "Riveted observation tower and signal optics" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            return mesh;
        }

        public static void Place(Transform parent, int chapter, int profile, int wear,
            Vector3 position, Vector3 size, bool distant = false)
        {
            // The entrance, recessed windows and balconies are authored on local -Z.
            // Turn that frontage toward the carriageway on both sides of the bridge.
            float yaw = Mathf.Sign(parent.TransformPoint(position).x) * 90f;
            string mesh = "zsr_city_" + profile + "_" + wear + (distant ? "_far" : "");
            var building = ZSRVisuals.MeshPart(mesh, "Weathered city block", parent, position, size,
                distant ? DistantMaterialForChapter(chapter) : MaterialForChapter(chapter), new Vector3(0f, yaw, 0f));
            if (building.TryGetComponent<Renderer>(out var renderer))
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = !distant;
                FadeIntoHaze(parent, renderer, distant);
            }
        }

        // URP Lit dithers the final LOD into the sky. Use a common reference
        // size on the unscaled pivot so roof height doesn't change the cutoff.
        // Fade by distance instead of time so a paused run stays still.
        static void FadeIntoHaze(Transform pivot, Renderer renderer, bool distant)
        {
            const float referenceSize = 10f;
            float projectedSize = referenceSize * QualitySettings.lodBias / (2f * Mathf.Tan(28f * Mathf.Deg2Rad));
            float cutoff = projectedSize / (distant ? 142f : 116f);
            float solid = projectedSize / (distant ? 108f : 84f);
            var group = pivot.gameObject.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.CrossFade;
            group.animateCrossFading = false;
            group.SetLODs(new[] { new LOD(cutoff, new[] { renderer })
            {
                fadeTransitionWidth = (solid - cutoff) / (1f - cutoff)
            } });
            group.localReferencePoint = Vector3.zero;
            group.size = referenceSize;
        }

        static Material MaterialForChapter(int chapter)
        {
            var material = ChapterMaterials[chapter];
            if (material != null) return material;

            Color tint = chapter switch
            {
                1 => new Color(1f, .84f, .72f),
                2 => new Color(.77f, .88f, 1f),
                _ => new Color(.91f, .95f, 1f)
            };
            var glazing = Resources.Load<Shader>("ProductionArt/ZSRCityGlass");
            material = ZSRVisuals.MatWithTexture(tint, "Textures/city_facades", .21f,
                missingTextureColor: new Color(.18f, .21f, .26f), customShader: glazing);
            // Metallic workflow leaves Lit's specular tint available for sky colour.
            if (glazing != null && material.shader == glazing)
                material.SetColor("_SpecColor", chapter switch
                {
                    1 => new Color(.70f, .25f, .13f),
                    2 => new Color(.27f, .51f, .60f),
                    _ => new Color(.62f, .38f, .21f)
                });
            var finish = Resources.Load<Texture2D>("Textures/city_facades_surface");
            if (finish != null && material.HasProperty("_MetallicGlossMap"))
            {
                material.SetTexture("_MetallicGlossMap", finish);
                material.SetFloat("_Smoothness", 1f);
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
                material.EnableKeyword("_METALLICGLOSSMAP");
            }
            material.name = "Weathered city facades " + (chapter + 1);
            var emissive = Resources.Load<Texture2D>("Textures/city_facades_emission");
            if (emissive != null && material.HasProperty("_EmissionMap"))
            {
                material.SetTexture("_EmissionMap", emissive);
                // Lift the warm interiors against the cool skyline without
                // brightening masonry, service doors or unlit panes.
                material.SetColor("_EmissionColor", new Color(1.48f, 1.03f, .74f));
                material.EnableKeyword("_EMISSION");
            }
            ChapterMaterials[chapter] = material;
            return material;
        }

        static Material DistantMaterialForChapter(int chapter)
        {
            if (DistantMaterials[chapter] != null) return DistantMaterials[chapter];

            var near = MaterialForChapter(chapter);
            var shader = Resources.Load<Shader>("ProductionArt/ZSRCityDistance");
            if (shader == null) return near;

            // Both bands share the same atlas. Only the near facades sample
            // normal/finish maps or evaluate real-time per-pixel lighting.
            var distant = new Material(shader)
            {
                name = "Distant city facades " + (chapter + 1),
                mainTexture = near.mainTexture,
                color = near.color
            };
            if (near.HasProperty("_EmissionMap"))
                distant.SetTexture("_EmissionMap", near.GetTexture("_EmissionMap"));
            if (near.HasProperty("_EmissionColor"))
                distant.SetColor("_EmissionColor", near.GetColor("_EmissionColor"));
            DistantMaterials[chapter] = distant;
            return distant;
        }
    }
}
