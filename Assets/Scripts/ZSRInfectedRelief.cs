using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZombieSurvivalRun
{
    /// <summary>Chest-anchored reliefs for the bundled infected FBXs.</summary>
    internal static class ZSRInfectedRelief
    {
        static readonly Dictionary<string, Mesh> Meshes = new(7);
        static Material material;

        internal static MeshRenderer Attach(string kind, Transform actor, Dictionary<string, Transform> bones, Material atlas)
        {
            // Bind-pose distances in the shipped rigs, before Unity unit conversion.
            float reference = kind switch
            {
                "Boss" => .41975f, "Toxic" => .36205f, "Armored" => .39078f, "Runner" => .37219f,
                "Walker" => .36618f, "Brute" => .41119f, "Crawler" => .31075f, _ => 0f
            };
            if (reference == 0f) return null;
            if (!bones.TryGetValue("Chest", out var chest) || !bones.TryGetValue("Head", out var head) ||
                !bones.TryGetValue("ClavicleL", out var left) || !bones.TryGetValue("ClavicleR", out var right)) return null;

            // Derive all three axes from joints in chest space. An FBX may bake
            // its unit or handedness conversion into the skeleton's ancestors.
            var up = chest.InverseTransformPoint(head.position);
            var across = chest.InverseTransformPoint(right.position) - chest.InverseTransformPoint(left.position);
            var normal = Vector3.Cross(across.normalized, up.normalized).normalized;
            if (normal.sqrMagnitude < .5f) return null;
            float sign = Vector3.Dot(chest.TransformVector(normal), actor.forward) < 0f ? -1f : 1f;
            float scale = up.magnitude / reference;
            bool wardrobe = kind != "Boss" && kind != "Toxic";
            if (!Meshes.TryGetValue(kind, out var mesh) || mesh == null)
                Meshes[kind] = mesh = Build(kind, wardrobe);
            if (!wardrobe && material == null) material = MakeMaterial();
            var part = new GameObject(mesh.name);
            part.transform.SetParent(chest, false);
            part.transform.localRotation = Quaternion.LookRotation(normal * sign, up);
            part.transform.localScale = new Vector3(sign * scale, scale, scale);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = wardrobe ? atlas : material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }

        static Mesh Build(string kind, bool wardrobe)
        {
            var relief = new Relief(kind);
            var mesh = new Mesh { name = kind + " / chest relief" };
            mesh.SetVertices(relief.vertices);
            mesh.SetUVs(0, relief.uv);
            mesh.SetTriangles(relief.indices, 0);
            mesh.RecalculateNormals();
            if (wardrobe) mesh.RecalculateTangents(); // Normal-mapped character atlas.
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
            internal readonly List<Vector3> vertices;
            internal readonly List<Vector2> uv;
            internal readonly List<int> indices;
            internal static readonly uint[] Pigment = {
                0x140f19, 0x301823, 0x692b3b, 0xc08479, 0x58131c, 0xc52012, 0xff4d1a, 0xffbf78,
                0x151718, 0x304224, 0x6c7f2c, 0xa89c45, 0x2b4017, 0x6a9d0d, 0xafe31a, 0xf2fd61
            };
            internal static readonly uint[] Light = {
                0, 0, 0, 0, 0x210103, 0xbc0602, 0xff1804, 0xff8931,
                0, 0, 0, 0, 0x091800, 0x385902, 0x89d007, 0xcbfa1c
            };

            readonly float row;
            internal Relief(string kind)
            {
                // Allocate once per class, with smaller buffers for garments.
                int capacity = kind switch { "Boss" or "Toxic" => 800, "Armored" => 384, _ => 192 };
                vertices = new List<Vector3>(capacity);
                uv = new List<Vector2>(capacity);
                indices = new List<int>(capacity > 384 ? 3600 : capacity * 3);
                row = kind == "Boss" ? .25f : .75f;
                switch (kind)
                {
                    case "Boss": Sternum(); break;
                    case "Toxic": Glands(); break;
                    case "Armored": ShoulderPlates(); break;
                    case "Runner": TornJacket(); break;
                    case "Walker": WorkShirt(); break;
                    case "Brute": Overalls(); break;
                    case "Crawler": ShoulderBlades(); break;
                }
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

            // Join two contour lines. Split vertices at fabric/metal seams so a
            // triangle never samples across different cells of CharacterAtlas.
            // Slots 0..23 in Tools/Art/character_atlas.py have a 16 px mip gutter.
            void Strip(int side, int tile, Vector3[] inner, Vector3[] outer)
            {
                int start = vertices.Count;
                for (int i = 0; i < inner.Length; i++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        var p = j == 0 ? inner[i] : outer[i];
                        vertices.Add(new Vector3(p.x * side, p.y, p.z));
                        uv.Add(new Vector2((528 + tile % 8 * 64 + j * 32) / 2048f,
                            (464 - tile / 8 * 64 + 32f * i / (inner.Length - 1)) / 2048f));
                    }
                    if (i == 0) continue;
                    int a = start + (i - 1) * 2;
                    if (side > 0)
                    {
                        Triangle(a, a+1, a+2);
                        Triangle(a+1, a+3, a+2);
                    }
                    else
                    {
                        Triangle(a, a+2, a+1);
                        Triangle(a+1, a+2, a+3);
                    }
                }
            }

            // Follow the Walker's existing open placket. Sides have different
            // lengths and the starched tips lift away from the faded work shirt.
            void WorkShirt()
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    float tear = s > 0 ? .052f : 0f;
                    var edge = new Vector3[] {
                        new(.015f,-.082f+tear,.184f), new(.021f,-.045f+tear,.250f),
                        new(.029f,.041f,.251f), new(.026f,.100f,.238f),
                        new(.054f,.162f,.220f), new(.056f,.217f,.201f),
                        new(.041f,.262f,.173f), new(.061f,.325f,.091f)
                    };
                    var inner = new Vector3[] {
                        new(.001f,-.055f+tear,.179f), new(.004f,.008f+tear,.215f),
                        new(.010f,.047f,.222f), new(.014f,.102f,.213f),
                        new(.035f,.159f,.200f), new(.042f,.217f,.184f),
                        new(.033f,.261f,.146f), new(.045f,.307f,.077f)
                    };
                    var seam = new Vector3[] {
                        new(.068f,-.071f+tear,.162f), new(.120f,-.011f+tear,.157f),
                        new(.105f,.041f,.191f), new(.137f,.094f,.152f),
                        new(.119f,.172f,.168f), new(.141f,.220f,.135f),
                        new(.156f,.270f,.094f), new(.116f,.314f,.055f)
                    };
                    Strip(s, 17, inner, edge);
                    Strip(s, 23, edge, seam);
                    // A municipal worker's torn reflective pocket. The opposite
                    // half of the shirt still shows the snapped fasteners.
                    if (s < 0)
                    {
                        var lip = new Vector3[] {edge[3],new(.052f,.119f,.239f),
                            new(.100f,.125f,.212f),seam[3]};
                        Strip(s, 2, new Vector3[] {edge[2],new(.058f,.014f,.244f),
                            new(.111f,.042f,.206f),seam[2]},lip);
                        Strip(s, 19, lip,new Vector3[]{edge[3]+Vector3.up*.016f,
                            new(.052f,.136f,.240f),new(.102f,.142f,.211f),seam[4]});
                        Strip(s, 5, new Vector3[]{lip[1],new(.050f,.092f,.241f),new(.051f,.069f,.237f)},
                            new Vector3[]{new(.067f,.120f,.235f),new(.066f,.094f,.236f),new(.064f,.078f,.233f)});
                    }
                    else
                    {
                        for(int i=1;i<=3;i++)
                        {
                            var p=edge[i];
                            Strip(s,19,new Vector3[]{p,p+new Vector3(0,.014f,.003f)},
                                new Vector3[]{p+new Vector3(.012f,0,.002f),p+new Vector3(.012f,.014f,.004f)});
                        }
                    }
                    var lapel = new Vector3[] {new(.076f,.124f+tear,.221f),new(.091f,.210f,.198f),
                        new(.123f,.255f,.160f),seam[7]};
                    Strip(s, 2, new Vector3[] {edge[4],edge[5],edge[6],edge[7]},lapel);
                    Strip(s, 17, lapel, new Vector3[] {new(.090f,.118f+tear,.174f),
                        new(.110f,.209f,.171f), new(.136f,.259f,.128f),new(.119f,.291f,.063f)});
                    Strip(s, 8, new Vector3[] {edge[4],edge[5],edge[6]},new Vector3[] {
                        new(.064f,.158f,.223f),new(.065f,.216f,.204f),new(.049f,.262f,.174f)});
                }
            }

            // Construction worker's bib. Raised canvas cords, a folded pocket
            // and two brass clasps sit on the original overall straps.
            void Overalls()
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3[] Sling(float x, float z) => new Vector3[] {
                        new(.124f+x,.011f,.272f+z),new(.134f+x,.077f,.323f+z),
                        new(.148f+x,.159f,.305f+z),new(.153f+x,.242f,.276f+z),
                        new(.163f+x,.293f,.219f+z),new(.175f+x,.363f,.110f+z),
                        new(.182f+x,.407f,-.018f+z),new(.174f+x,.359f,-.090f+z)
                    };
                    var band = Sling(-.018f,.007f);
                    var binding = Sling(.034f,-.005f);
                    Strip(s, 20, Sling(-.033f,-.042f),band);
                    Strip(s, 2, band,binding);
                    Strip(s, 8, binding,Sling(.045f,-.048f));
                    Strip(s, 5, new Vector3[]{band[2],new(.124f,.173f,.322f),
                        new(.125f,.204f,.311f),new(.130f,.213f,.281f)},
                        new Vector3[]{binding[2],new(.186f,.173f,.305f),
                        new(.187f,.204f,.293f),new(.182f,.213f,.260f)});

                    var centre = new Vector3[]{new(0,-.087f,.275f),new(0,-.042f,.355f),
                        new(0,.071f,.354f),new(0,.134f,.292f),new(0,.145f,.242f)};
                    var bib = new Vector3[]{new(.159f,-.072f,.212f),new(.161f,-.012f,.305f),
                        band[1],new(.139f,.126f,.302f),band[2]};
                    Strip(s, 2,centre,bib);
                    // Riveted belt loops and a diagonal, rust-stained pocket
                    // flap follow the bend of the bib without extra renderers.
                    var crease = new Vector3[]{centre[1],new(.050f,-.044f,.359f),
                        new(.097f,-.022f,.349f),bib[1]};
                    Strip(s, 3, crease,new Vector3[]{centre[2],new(.050f,.025f,.359f),
                        new(.097f,.039f,.349f),bib[2]});
                    Strip(s, 19, new Vector3[]{band[2],new(.133f,.189f,.324f),new(.134f,.211f,.313f)},
                        new Vector3[]{new(.141f,.162f,.325f),new(.144f,.189f,.324f),new(.146f,.211f,.312f)});
                    Strip(s, 8,new Vector3[]{centre[2],new(0,.089f,.354f),new(0,.099f,.312f)},
                        new Vector3[]{bib[2],new(.113f,.097f,.329f),new(.110f,.107f,.291f)});
                }
            }

            // The low silhouette exposes the back. Trace two broken ridges
            // down the shoulder blades, away from the crawling arm chains.
            void ShoulderBlades()
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    float drop = s < 0 ? .015f : 0f;
                    for (int i = 0; i < 3; ++i)
                    {
                        float h = .236f - i * .058f - drop;
                        float w = .135f - i * .012f;
                        var root = new Vector3[]{new(.016f,h,.006f),new(.047f,h+.009f,-.075f),
                            new(w-.035f,h+.014f,-.056f),new(w,h-.005f,.012f)};
                        var ridge = new Vector3[]{new(.013f,h-.010f,-.122f),new(.052f,h-.003f,-.137f),
                            new(w-.021f,h-.014f,-.132f),new(w+.024f,h-.043f,-.047f)};
                        var baseLine = new Vector3[]{new(.019f,h-.040f,-.058f),new(.058f,h-.044f,-.064f),
                            new(w-.025f,h-.063f,-.028f),new(w,h-.088f,.025f)};
                        Strip(s, 15, ridge,root);
                        Strip(s, 19, baseLine,ridge);
                        // Splintered edge on the exposed shoulder. The lowest rib
                        // stays flat so it clears the road during the fall.
                        if (i<2)
                        {
                            var shard = new Vector3[]{ridge[1],ridge[2],
                                ridge[2]+new Vector3(.016f,-.026f,-.018f)};
                            Strip(s, 16,shard,new Vector3[]{root[1],root[2],
                                ridge[2]+new Vector3(.023f,.019f,-.058f)});
                            Strip(s, 13,new Vector3[]{baseLine[1],baseLine[2],ridge[3]},shard);
                        }
                    }
                }
            }

            void ShoulderPlates()
            {
                // A single arched shell wraps each shoulder from the breastplate
                // to the back. Rolled edges and a worn amber band follow the bend.
                Vector3[] Arch(int side, float x, float y, float z)
                {
                    // The right shell is cut back at the rear, where the rig
                    // rolls onto this shoulder in the final death keyframes.
                    float trim = side > 0 ? Math.Max(0f, x - .16f) : 0f;
                    return new Vector3[] {
                        new(x-.026f-trim*.22f, y+.194f, z+.118f),
                        new(x-.019f-trim*.21f, y+.202f, z+.153f),
                        new(x-.012f-trim*.20f, y+.232f, z+.168f),
                        new(x-trim*.26f, y+.326f, z+.130f),
                        new(x-trim*.36f, y+.387f, z+.056f),
                        new(x-trim*.47f, y+.393f, z-.036f),
                        new(x-.004f-trim*.55f, y+.335f, z-.124f),
                        new(x-.015f-trim*.53f, y+.247f, z-.139f),
                        new(x-.025f-trim*.46f, y+.220f, z-.100f)
                    };
                }
                for (int s = -1; s <= 1; s += 2)
                {
                    float wear = s == 1 ? .002f : -.019f;
                    var rim = Arch(s, .102f, -.056f, -.038f);
                    var lip = Arch(s, .136f, .002f, .008f);
                    var crown = Arch(s, .166f, .011f, .012f);
                    var panel = Arch(s, .227f, .007f, .006f);
                    var stripe = Arch(s, .263f, -.008f, -.002f);
                    var edge = Arch(s, .304f, -.038f + wear, -.018f);
                    var fold = Arch(s, .322f, -.064f + wear, -.035f);
                    var hem = Arch(s, .264f, -.096f + wear, -.058f);
                    Strip(s, 3, rim, lip);
                    Strip(s, 23, lip, crown);
                    Strip(s, 4, crown, panel);
                    Strip(s, 5, panel, stripe);
                    Strip(s, 4, stripe, edge);
                    Strip(s, 23, edge, fold);
                    Strip(s, 3, fold, hem);

                    // Upper harness sweeps down over the existing padded vest.
                    Vector3[] Web(float x, float z) => new Vector3[] {
                        new(.034f+x,.035f,.206f+z), new(.035f+x,.051f,.248f+z),
                        new(.063f+x,.121f,.253f+z), new(.099f+x,.205f,.231f+z),
                        new(.115f+x,.243f,.213f+z), new(.127f+x,.302f,.156f+z),
                        new(.125f+x,.354f,.089f+z)
                    };
                    var seam = Web(-.006f,-.006f);
                    var strap = Web(.004f,.008f);
                    var binding = Web(.041f,.004f);
                    Strip(s, 23, seam, strap);
                    Strip(s, 3, strap, binding);
                    Strip(s, 8, binding, Web(.049f,-.015f));
                    // Folded steel keeper over the webbing.
                    Strip(s, 23, new Vector3[]{strap[3],new(.108f,.216f,.248f),strap[4]},
                        new Vector3[]{binding[3],new(.146f,.216f,.243f),binding[4]});
                    Strip(s, 5,
                        new Vector3[] { strap[2], new(.071f,.125f,.268f), new(.080f,.147f,.264f), new(.083f,.157f,.252f) },
                        new Vector3[] { binding[2], new(.108f,.125f,.264f), new(.117f,.147f,.260f), new(.120f,.157f,.248f) });
                }
            }

            void TornJacket()
            {
                // The runner keeps the hood and ripped shoulder. Open the front
                // into uneven lapels with a dark lining and a frayed undershirt.
                for (int s = -1; s <= 1; s += 2)
                {
                    float sag = s == 1 ? .018f : -.009f;
                    var shirt = new Vector3[] {
                        new(0,-.070f,.167f), new(0,.003f,.196f), new(0,.058f,.200f),
                        new(0,.092f,.194f), new(0,.133f,.193f), new(0,.187f,.174f),
                        new(0,.236f,.150f), new(0,.270f,.103f)
                    };
                    var torn = new Vector3[] {
                        new(.039f,-.049f,.162f), new(.038f+sag,.005f,.200f), new(.062f,.049f,.194f),
                        new(.042f+sag,.091f,.201f), new(.082f,.129f,.201f), new(.079f,.186f,.187f),
                        new(.061f+sag,.239f,.154f), new(.045f,.289f,.083f)
                    };
                    var fold = new Vector3[] {
                        new(.037f,-.097f+sag,.159f), new(.055f,.001f,.224f), new(.088f,.028f+sag,.221f),
                        new(.076f+sag,.080f,.220f), new(.114f,.122f,.221f), new(.101f,.176f,.220f),
                        new(.083f+sag,.248f,.192f), new(.064f,.313f,.095f)
                    };
                    var flap = new Vector3[] {
                        new(.090f,-.078f,.136f), new(.089f,-.022f,.195f), new(.127f,.041f,.172f),
                        new(.107f+sag,.085f,.202f), new(.155f,.096f,.165f), new(.123f,.186f,.174f),
                        new(.133f+sag,.260f,.145f), new(.094f,.336f,.063f)
                    };
                    var lining = new Vector3[] {
                        new(.102f,-.048f,.141f), new(.119f,-.019f,.160f), new(.135f,.060f,.150f),
                        new(.126f,.091f,.160f), new(.164f,.126f,.120f), new(.147f,.192f,.131f),
                        new(.152f,.263f,.071f), new(.115f,.296f,.015f)
                    };
                    Strip(s, 19, shirt, torn);
                    // The dark stain runs into the lining at the broken zip.
                    if (s > 0)
                        Strip(s, 15,
                            new Vector3[] { torn[2], new(.009f,.088f,.202f), new(-.018f,.123f,.203f),
                                new(-.033f,.163f,.190f), new(-.039f,.200f,.163f) },
                            new Vector3[] { new(.055f,.060f,.202f), new(.044f,.076f,.210f),
                                new(.005f,.118f,.212f), new(-.023f,.162f,.198f), new(-.037f,.201f,.163f) });
                    // Worn zipper piping and the turned-back hood seam.
                    Strip(s, 8, new Vector3[]{fold[1],fold[2],fold[3],fold[4],fold[5],fold[6]},
                        new Vector3[]{new(.062f,.004f,.229f),new(.096f,.030f+sag,.223f),
                        new(.085f+sag,.081f,.223f),new(.121f,.122f,.223f),
                        new(.110f,.173f,.222f),new(.092f+sag,.248f,.196f)});
                    // One end of the broken zip is still attached to the hood.
                    // Stagger the drawcord ends instead of mirroring them.
                    var cord=new Vector3[]{fold[3],new(.074f+sag,.110f+sag,.229f),
                        new(.069f+sag,.168f,.229f),new(.080f+sag,.213f,.221f),fold[6]};
                    var trim=new Vector3[]{fold[3]+new Vector3(.007f,.002f,-.003f),
                        new(.081f+sag,.110f+sag,.228f),new(.076f+sag,.168f,.229f),
                        new(.087f+sag,.213f,.221f),fold[6]+new Vector3(.007f,0,-.004f)};
                    Strip(s, 19,cord,trim);
                    Strip(s, 23,new Vector3[]{cord[0],cord[1]},new Vector3[]{trim[0],trim[1]+Vector3.forward*.004f});
                    Strip(s, 17, torn, fold);
                    Strip(s, 1, fold, flap);
                    Strip(s, 15, flap, lining);
                }
            }

            void Sternum()
            {
                Bloom(new Vector3(0, .135f, .309f), new Vector3(.03f, .16f, 1),
                    .113f, .119f, .083f, -.6f, 19, 7f);
                for (int s = -1; s <= 1; s += 2)
                {
                    float d = s * .013f;
                    // Recessed, uneven vents below the shoulder spines connect
                    // the raised seams to the upper body at distance.
                    Bloom(new Vector3(s * .206f, .241f + d, .256f), new Vector3(s * .46f, .34f, 1f),
                        .046f, .039f, .046f, s * .7f, 7, 6.9f);
                    Scute(new Vector3(s * .172f, .310f, .120f), new Vector3(s * .223f, .484f - d, .171f), .057f, .079f);
                    Scute(new Vector3(s * .252f, .300f, .085f), new Vector3(s * .360f, .488f + d, .062f), .071f, .106f);
                    Scute(new Vector3(s * .321f, .280f, .077f), new Vector3(s * .458f, .400f - d, .037f), .065f, .105f);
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
                // Keep the heavy sac cluster asymmetric. A small secondary
                // trail crosses the sternum, readable from the opposite lane.
                Split(.016f, .010f, new Vector3(-.060f, .169f, .193f),
                    new Vector3(-.018f, .128f, .222f), new Vector3(.021f, .143f, .221f),
                    new Vector3(.065f, .181f, .198f), new Vector3(.105f, .178f, .186f));
                // Different-sized satellite sacs extend the back cluster
                // past the shoulder line on a three-quarter approach.
                Bloom(new Vector3(-.190f, .224f, -.064f), new Vector3(-.8f, .6f, -.3f),
                    .086f, .081f, .092f, .3f, 7, 6.9f);
                Bloom(new Vector3(.087f, .173f, .172f), new Vector3(.18f, .26f, 1f),
                    .047f, .053f, .053f, -.85f, 9, 6.9f);
                Bloom(new Vector3(.133f, .216f, .143f), new Vector3(.48f, .33f, 1f),
                    .031f, .037f, .034f, .25f, 7, 6.4f);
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
                    .073f, .088f, .072f, -.7f, 8, 6.4f);
                Bloom(new Vector3(-.098f, .133f, -.108f), new Vector3(-.2f, -.2f, -1),
                    .040f, .058f, .055f, .1f, 9, 6.7f);
            }
        }
    }
}
