using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZombieSurvivalRun
{
    /// <summary>Chest-anchored reliefs for the bundled Boss and Toxic FBXs.</summary>
    internal static class ZSRInfectedRelief
    {
        static Mesh bossMesh, toxicMesh;
        static Material material;

        internal static MeshRenderer Attach(string kind, Transform actor, Dictionary<string, Transform> bones)
        {
            if (kind != "Boss" && kind != "Toxic") return null;
            if (!bones.TryGetValue("Chest", out var chest) || !bones.TryGetValue("Head", out var head) ||
                !bones.TryGetValue("ClavicleL", out var left) || !bones.TryGetValue("ClavicleR", out var right)) return null;

            // Derive all three axes from joints in chest space. An FBX may bake
            // its unit or handedness conversion into the skeleton's ancestors.
            var up = chest.InverseTransformPoint(head.position);
            var across = chest.InverseTransformPoint(right.position) - chest.InverseTransformPoint(left.position);
            var normal = Vector3.Cross(across.normalized, up.normalized).normalized;
            if (normal.sqrMagnitude < .5f) return null;
            float sign = Vector3.Dot(chest.TransformVector(normal), actor.forward) < 0f ? -1f : 1f;
            bool boss = kind == "Boss";
            float scale = up.magnitude / (boss ? .41975f : .36205f);
            var part = new GameObject(boss ? "Ruptured sternum" : "Acid bloom");
            part.transform.SetParent(chest, false);
            part.transform.localRotation = Quaternion.LookRotation(normal * sign, up);
            part.transform.localScale = new Vector3(sign * scale, scale, scale);
            if (boss && bossMesh == null) bossMesh = Build(true);
            if (!boss && toxicMesh == null) toxicMesh = Build(false);
            if (material == null) material = MakeMaterial();
            part.AddComponent<MeshFilter>().sharedMesh = boss ? bossMesh : toxicMesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }

        static Mesh Build(bool boss)
        {
            var relief = new Relief(boss);
            var mesh = new Mesh { name = boss ? "Boss / sternal plates" : "Toxic / ruptured glands" };
            mesh.SetVertices(relief.vertices);
            mesh.SetUVs(0, relief.uv);
            mesh.SetTriangles(relief.indices, 0);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }

        // A small shared colour ramp lets every growth have its own dark
        // rim, wet membrane and luminous centre in one ordinary Lit material.
        static Texture2D Ramp(string name, uint[] rgb)
        {
            var texture = new Texture2D(8, 2, TextureFormat.RGBA32, false)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[rgb.Length];
            for (int i = 0; i < rgb.Length; i++)
                pixels[i] = new Color32((byte)(rgb[i] >> 16), (byte)(rgb[i] >> 8), (byte)rgb[i], 255);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        static Material MakeMaterial()
        {
            var mat = ZSRVisuals.Mat(Color.white, .54f, 1.65f);
            mat.name = "Infected / shared membrane";
            mat.mainTexture = Ramp("Tissue", Relief.Pigment);
            mat.SetTexture("_EmissionMap", Ramp("Bioluminescence", Relief.Light));
            return mat;
        }

        // Metres in the frame defined by the chest, neck and two clavicles.
        // X is across, Y is up and Z points out of the sternum.
        internal sealed class Relief
        {
            internal readonly List<Vector3> vertices = new(720);
            internal readonly List<Vector2> uv = new(720);
            internal readonly List<int> indices = new(3600);
            internal static readonly uint[] Pigment = {
                0x140f19, 0x301823, 0x692b3b, 0xc08479, 0x58131c, 0xc52012, 0xff4d1a, 0xffbf78,
                0x151718, 0x304224, 0x6c7f2c, 0xa89c45, 0x2b4017, 0x6a9d0d, 0xafe31a, 0xf2fd61
            };
            internal static readonly uint[] Light = {
                0, 0, 0, 0, 0x210103, 0xbc0602, 0xff1804, 0xff8931,
                0, 0, 0, 0, 0x091800, 0x385902, 0x89d007, 0xcbfa1c
            };

            readonly float row;
            internal Relief(bool boss)
            {
                row = boss ? .25f : .75f;
                if (boss) Sternum();
                else Glands();
            }

            void Vertex(Vector3 v, float colour)
            {
                vertices.Add(v);
                uv.Add(new Vector2((colour + .5f) / 8f, row));
            }

            void Triangle(int a, int b, int c)
            {
                indices.Add(a);
                indices.Add(b);
                indices.Add(c);
            }

            // Irregular fluted shells. Sink the first loop into the existing
            // garment / skin and fold the next two around the exposed tissue.
            void Bloom(Vector3 centre, Vector3 normal, float width, float height, float depth,
                float tilt, int count, float intensity)
            {
                normal.Normalize();
                var side = Vector3.Cross(Vector3.up, normal).normalized;
                var rise = Vector3.Cross(normal, side);
                int start = vertices.Count;
                for (int i = 0; i < count; i++)
                {
                    float t = i * (2f * MathF.PI / count);
                    float wave = MathF.Sin(3f * t + tilt) + .44f * MathF.Sin(5f * t - tilt);
                    var radial = (side * (width * MathF.Cos(t)) + rise * (height * MathF.Sin(t))) * (1f + wave * .105f);
                    var rim = centre + radial;
                    Vertex(rim - normal * (.80f * depth), .2f);
                    Vertex(rim + normal * ((.21f + wave * .09f) * depth), 1.4f + wave * .55f);
                    Vertex(centre + radial * .71f + normal * (.48f * depth), 2.5f + wave * .28f);
                    Vertex(centre + radial * .55f + normal * (.41f * depth), 4f);
                    Vertex(centre + radial * .46f + normal * ((.66f + wave * .06f) * depth), 5.25f);
                }
                int tip = vertices.Count;
                Vertex(centre + normal * depth + side * (tilt * width * .1f), intensity);
                for (int i = 0; i < count; i++)
                {
                    int a = start + i * 5, b = start + ((i + 1) % count) * 5;
                    for (int j = 0; j < 4; j++)
                    {
                        Triangle(a + j, b + j, b + j + 1);
                        Triangle(a + j, b + j + 1, a + j + 1);
                    }
                    Triangle(a + 4, b + 4, tip);
                }
            }

            // Curved broken ribs with the bright seam recessed between two lips.
            void Split(float width, float relief, params Vector3[] path)
            {
                for (int i = 0; i < path.Length; i++)
                {
                    var tangent = path[Math.Min(i + 1, path.Length - 1)] - path[Math.Max(0, i - 1)];
                    var side = Vector3.Cross(Vector3.forward, tangent).normalized;
                    float t = i / (path.Length - 1f);
                    float taper = .10f + .90f * MathF.Pow(1f - t, .55f);
                    var w = side * (width * taper);
                    var crest = Vector3.forward * (relief * taper);
                    var p = path[i];
                    int a = vertices.Count;
                    Vertex(p - w - Vector3.forward * .033f, .5f);
                    Vertex(p - w * .48f + crest, 1.8f);
                    Vertex(p - w * .23f + crest * .77f, 4.4f);
                    Vertex(p + crest * .68f, 6.6f - 1.5f * t);
                    Vertex(p + w * .21f + crest * .8f, 4.4f);
                    Vertex(p + w * .53f + crest * 1.1f, 2.6f);
                    Vertex(p + w - Vector3.forward * .033f, .7f);
                    if (i == 0) continue;
                    for (int j = a; j < a + 6; j++)
                    {
                        Triangle(j - 7, j, j + 1);
                        Triangle(j - 7, j + 1, j - 6);
                    }
                }
            }

            // Slanted ridges sink into the shoulder at their trailing edge.
            // Sharpened tips leave space between the scutes for the existing skin.
            void Scute(Vector3 origin, Vector3 point, float width, float length)
            {
                const int sides = 7;
                var axis = (point - origin).normalized;
                var side = Vector3.Cross(Vector3.forward, axis).normalized;
                var outward = Vector3.Cross(axis, side);
                int start = vertices.Count;
                for (int i = 0; i < sides; i++)
                {
                    float t = i * (2f * MathF.PI / sides);
                    var radial = side * (width * MathF.Cos(t)) + outward * (length * MathF.Sin(t));
                    Vertex(origin + radial * .80f - axis * .047f, .6f);
                    Vertex(origin + radial, i == 2 ? 3.9f : 1.7f);
                    Vertex(Vector3.Lerp(origin, point, .64f) + radial * .66f + outward * .019f,
                        i == 2 ? 5.1f : i % 2 == 0 ? .75f : 2.05f);
                }
                int tip = vertices.Count;
                Vertex(point, 2.75f);
                for (int i = 0; i < sides; i++)
                {
                    int a = start + 3 * i, b = start + 3 * ((i+1) % sides);
                    Triangle(a,b,b+1);
                    Triangle(a,b+1,a+1);
                    Triangle(a+1,b+1,b+2);
                    Triangle(a+1,b+2,a+2);
                    Triangle(a+2,b+2,tip);
                }
            }

            void Sternum()
            {
                Bloom(new Vector3(0, .135f, .309f), new Vector3(.03f, .16f, 1),
                    .113f, .119f, .083f, -.6f, 19, 7f);
                for (int s = -1; s <= 1; s += 2)
                {
                    float d = s * .013f;
                    Scute(new Vector3(s * .172f, .310f, .120f), new Vector3(s * .223f, .484f - d, .171f), .057f, .079f);
                    Scute(new Vector3(s * .252f, .300f, .085f), new Vector3(s * .333f, .481f + d, .102f), .066f, .097f);
                    Scute(new Vector3(s * .321f, .280f, .077f), new Vector3(s * .449f, .424f - d, .079f), .059f, .086f);
                    Scute(new Vector3(s * .242f, .261f, .165f), new Vector3(s * .337f, .367f, .205f), .068f, .059f);
                    Scute(new Vector3(s * .110f, .165f, .280f), new Vector3(s * .051f, .202f, .374f), .043f, .034f);
                    Scute(new Vector3(s * .093f, .092f, .287f), new Vector3(s * .039f, .077f, .366f), .045f, .031f);
                    Split(.050f, .024f,
                        new Vector3(s * .042f, .168f, .325f),
                        new Vector3(s * .088f, .203f + d, .307f),
                        new Vector3(s * .135f, .198f + d, .298f),
                        new Vector3(s * .181f, .243f, .270f),
                        new Vector3(s * .251f, .278f + d, .230f),
                        new Vector3(s * .288f, .320f + d, .135f));
                    Split(.026f, .014f,
                        new Vector3(s * .106f, .202f + d, .307f),
                        new Vector3(s * .115f, .252f, .294f),
                        new Vector3(s * .082f, .314f, .250f));
                    for (int i = 0; i < 3; i++)
                    {
                        float y = .125f - i * .055f;
                        Split(.034f - i * .004f, .019f,
                            new Vector3(s * .032f, y, .323f),
                            new Vector3(s * .079f, y - .018f, .316f),
                            new Vector3(s * .116f, y - .011f + d * .3f, .306f),
                            new Vector3(s * .163f, y - .033f, .281f),
                            new Vector3(s * (.222f - .011f * i), y - .040f - d, .225f));
                    }
                }
            }

            void Glands()
            {
                Split(.021f, .013f, new Vector3(-.083f, .180f, .183f),
                    new Vector3(-.083f, .122f, .225f), new Vector3(-.123f, .079f, .222f),
                    new Vector3(-.128f, .041f, .230f));
                Split(.015f, .010f, new Vector3(-.113f, .196f, .173f),
                    new Vector3(-.134f, .144f, .189f), new Vector3(-.156f, .095f, .204f));
                Bloom(new Vector3(-.043f, .239f, .132f), new Vector3(.15f, .33f, 1),
                    .028f, .039f, .036f, -.3f, 7, 6.95f);
                Bloom(new Vector3(-.128f, .262f, .121f), new Vector3(-.42f, .52f, 1),
                    .099f, .106f, .091f, .5f, 13, 7f);
                Bloom(new Vector3(-.178f, .319f, .025f), new Vector3(-.42f, 1, .24f),
                    .081f, .094f, .103f, 1.2f, 11, 6.6f);
                Bloom(new Vector3(-.210f, .272f, .100f), new Vector3(-.69f, .33f, 1),
                    .055f, .060f, .054f, -.8f, 9, 6.9f);
                Bloom(new Vector3(-.072f, .327f, .071f), new Vector3(-.25f, .72f, 1),
                    .046f, .072f, .069f, -.7f, 10, 6.3f);
                Bloom(new Vector3(-.073f, .169f, .172f), new Vector3(-.20f, .31f, 1),
                    .055f, .066f, .055f, 1.1f, 10, 6.4f);
                Bloom(new Vector3(-.158f, .167f, .151f), new Vector3(-.11f, .25f, 1),
                    .036f, .041f, .035f, -.6f, 8, 6.8f);
                Bloom(new Vector3(-.099f, .287f, -.137f), new Vector3(-.4f, .6f, -1),
                    .092f, .103f, .110f, 1.1f, 12, 6.9f);
                Bloom(new Vector3(-.018f, .211f, -.116f), new Vector3(0, .12f, -1),
                    .073f, .088f, .072f, -.7f, 11, 6.4f);
                Bloom(new Vector3(-.098f, .133f, -.108f), new Vector3(-.2f, -.2f, -1),
                    .040f, .058f, .055f, .1f, 9, 6.7f);
            }
        }
    }
}
