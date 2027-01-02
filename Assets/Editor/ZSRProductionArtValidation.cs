using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ZombieSurvivalRun.EditorTools
{
    public static class ZSRProductionArtValidation
    {
        internal static bool HasMotion(string path, bool hero)
        {
            foreach (var subAsset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (subAsset is AnimationClip clip && !clip.legacy &&
                    !clip.name.StartsWith("__preview__", StringComparison.Ordinal) && clip.length >= (hero ? 9.59f : 5.5f))
                    return true;
            return false;
        }

        [MenuItem("Zombie Survival Run 1.0/Check Shipped Character Pack")]
        public static void Validate()
        {
            var errors = new List<string>();
            ZSRVisuals.Init();
            foreach (string name in new[]
            {
                "Max", "Eva", "Walker", "Runner", "Armored", "Brute", "Toxic", "Crawler", "Boss"
            })
            {
                string path = "Assets/Resources/ProductionArt/" + name + ".fbx";
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null)
                {
                    errors.Add(name + ": FBX failed to import");
                    continue;
                }

                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null || importer.skinWeights != ModelImporterSkinWeights.Standard)
                    errors.Add(name + ": expected four-bone FBX import");
                var skins = asset.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (skins.Length != 3) errors.Add(name+": expected three distance models");
                for (int lod = 0; lod < 3; lod++)
                {
                    bool found = false;
                    foreach (var skin in skins)
                        if (skin.name.EndsWith("_LOD"+lod) && skin.sharedMesh != null && skin.bones.Length >= 13)
                            found = true;
                    if (!found) errors.Add(name+": distance model "+lod+" or its bones missing");
                }

                var bones = new HashSet<string>();
                foreach (var child in asset.GetComponentsInChildren<Transform>(true))
                    bones.Add(child.name);
                if (!bones.Contains("Pelvis") || !bones.Contains("ForwardMarker"))
                    errors.Add(name + ": body anchors missing");
                bool hero = name == "Max" || name == "Eva";
                if (hero && (!bones.Contains("WeaponGrip") || !bones.Contains("WeaponForward") || !bones.Contains("HandL")))
                    errors.Add(name + ": weapon or item anchors missing");

                if (!HasMotion(path, hero)) errors.Add(name + ": baked motion timeline missing");
                else CheckGameplayRig(name, errors);
            }

            foreach (string name in new[] { "CharacterAtlas", "CharacterAtlas_normal", "CharacterAtlas_surface", "CharacterAtlas_emission", "Highway", "Highway_normal", "Horizon",
                         "Horizon_Industrial", "Horizon_Evacuation", "Highway_surface", "ParticleSoft",
                         "CombatAtlas", "CombatAtlas_normal", "CombatAtlas_surface" })
            {
                var texture = Resources.Load<Texture2D>("ProductionArt/" + name);
                if (texture == null)
                    errors.Add(name + ": Texture2D missing");
                else if (name.StartsWith("CharacterAtlas"))
                    CheckCharacterMap(name, texture, errors);
            }

            foreach (string name in new[] { "ZSRCharacter", "ZSRBridgeLight", "ZSRBonusGate", "ZSRCityDistance" })
            {
                var shader = Resources.Load<Shader>("ProductionArt/" + name);
                if (shader == null || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                    errors.Add(name + ": missing, unsupported or failed shader");
            }
            foreach (string name in new[] { "combat_drone", "combat_rotor", "combat_grenade", "combat_medkit", "track_guardrail",
                         "track_chapter_ruins", "track_chapter_industrial", "track_chapter_evacuation",
                         "track_maintenance", "track_streetlamp" })
            {
                var model = Resources.Load<GameObject>("Meshes/" + name);
                if (model == null || model.GetComponentInChildren<MeshFilter>() == null)
                    errors.Add(name + ": game mesh missing");
            }
            for (int profile = 0; profile < 4; profile++)
            for (int wear = 0; wear < 2; wear++)
            {
                string path = $"Meshes/zsr_city_{profile}_{wear}_far";
                var prefab = Resources.Load<GameObject>(path);
                if (prefab == null || prefab.GetComponentInChildren<MeshFilter>()?.sharedMesh == null)
                    errors.Add(path + ": distant facade mesh missing");
            }
            if (Resources.Load<Font>("UI/ZSRMenuFont") == null)
                errors.Add("Cyrillic menu font missing");
            foreach (string name in new[] { "max", "eva" })
                if (Resources.Load<Texture2D>("UI/campaign_cover_" + name) == null)
                    errors.Add(name + ": campaign cover missing");
            foreach (string name in new[] { "max", "eva" })
                if (Resources.Load<Texture2D>("UI/dialogue_face_" + name) == null)
                    errors.Add(name + ": dialogue avatar missing");
            foreach (string name in new[] { "survivors_cover", "hero_max", "hero_eva", "kit_medkit", "kit_grenade", "kit_drone",
                         "SurvivalTitle", "SurvivalPlate", "kit_armor" })
                if (Resources.Load<Texture2D>("UI/" + name) == null)
                    errors.Add(name + ": production menu art missing");
            foreach (string name in new[] { "Menu", "Run", "Pistol", "Rifle", "Shotgun", "Minigun", "Drone", "Blast", "Bite", "Claw", "AcidHit", "Spit" })
                if (Resources.Load<AudioClip>("Audio/" + name) == null)
                    errors.Add(name + ": audio clip missing");

            if (ZSRVisuals.AsphaltDeluxe.mainTexture == null ||
                ZSRVisuals.SkylineMaterials[0].mainTexture == null)
                errors.Add("Gameplay asphalt or skyline material has no texture");

            if (errors.Count > 0)
                throw new InvalidOperationException("[ZSR ART] " + string.Join("\n[ZSR ART] ", errors));
            Debug.Log("[ZSR ART] Nine character rigs, environment, combat meshes and audio loaded.");
        }

        static void CheckCharacterMap(string name, Texture2D texture, List<string> errors)
        {
            var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture)) as TextureImporter;
            if (importer == null)
            {
                errors.Add(name + ": missing texture importer");
                return;
            }
            if (texture.width != 2048 || texture.height != 2048 || texture.mipmapCount < 2 ||
                texture.filterMode != FilterMode.Trilinear || texture.wrapMode != TextureWrapMode.Clamp)
                errors.Add(name + ": expected 2048² atlas with clamped trilinear mipmaps");
            bool color = name == "CharacterAtlas" || name == "CharacterAtlas_emission";
            bool normal = name == "CharacterAtlas_normal";
            if (importer.sRGBTexture != color || (importer.textureType == TextureImporterType.NormalMap) != normal)
                errors.Add(name + ": wrong color space or normal map import mode");
            var android = importer.GetPlatformTextureSettings("Android");
            if (!android.overridden || android.maxTextureSize != 2048 || android.format != TextureImporterFormat.ASTC_6x6)
                errors.Add(name + ": missing Android 2048 ASTC 6×6 override");
        }

        static void CheckGameplayRig(string name, List<string> errors)
        {
            var host = new GameObject("Character frame calibration check");
            var baked = new Mesh();
            try
            {
                bool hero = name == "Max" || name == "Eva";
                var rig = ZSRBundledCharacter.Create(host.transform, name, hero, WeaponType.Rifle);
                if (rig == null)
                {
                    errors.Add(name + ": gameplay factory could not build the rig");
                    return;
                }

                var skin = rig.PrimarySkin;
                if (skin.sharedMaterial == null || skin.sharedMaterial.shader.name != "ZSR/Character")
                    errors.Add(name + ": character lighting has fallen back");
                var group = skin.GetComponentInParent<LODGroup>();
                var levels = group != null ? group.GetLODs() : Array.Empty<LOD>();
                if (levels.Length != 3) errors.Add(name + ": invalid runtime LOD count");
                for (int i = 0; i < levels.Length; i++)
                {
                    // All seven infected have a chest attachment. Only the
                    // two luminous variants retain it at mid distance.
                    bool luminous = name == "Toxic" || name == "Boss";
                    bool closeKit = !hero && !luminous && i == 0;
                    int expectedParts = closeKit || (luminous && i < 2) ? 2 : 1;
                    if (levels[i].renderers.Length != expectedParts)
                        errors.Add(name + ": missing or extra attachments in LOD" + i);
                    else if (closeKit && (levels[i].renderers[1] is not MeshRenderer kit ||
                            kit.sharedMaterial != skin.sharedMaterial || kit.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off))
                        errors.Add(name + ": close gear must reuse the skin atlas and skip the shadow pass");
                }
                foreach (var renderer in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var expected = renderer.name.EndsWith("_LOD0") ? SkinQuality.Bone4 : SkinQuality.Auto;
                    if (renderer.sharedMesh == null ||
                        !renderer.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color))
                        errors.Add(name + ": missing baked contact channel in " + renderer.name);
                    if (hero)
                    {
                        var mount = Array.Find(renderer.bones, b => b != null && b.name == "Pack");
                        if (mount == null || mount.parent == null || mount.parent.name != "Chest")
                            errors.Add(name + ": backpack is missing its chest anchor in " + renderer.name);
                    }
                    if (renderer.quality != expected)
                        errors.Add(name + ": wrong skin weights on " + renderer.name);
                }
                skin.BakeMesh(baked);
                Vector3 lo = Vector3.one * float.PositiveInfinity;
                Vector3 hi = Vector3.one * float.NegativeInfinity;
                foreach (var vertex in baked.vertices)
                {
                    var point = host.transform.InverseTransformPoint(skin.transform.TransformPoint(vertex));
                    lo = Vector3.Min(lo, point);
                    hi = Vector3.Max(hi, point);
                }
                Vector3 size = hi - lo;
                if (baked.vertexCount == 0 || size.y < 1.25f || size.y > 2.6f ||
                    size.x > 2f || size.z > 2f || lo.y < -.30f)
                    errors.Add(name + ": outside gameplay rig bounds " + lo + " .. " + hi);

                if (hero)
                {
                    var muzzle = rig.Muzzle;
                    var point = muzzle == null ? Vector3.zero : host.transform.InverseTransformPoint(muzzle.position);
                    if (point.y < .65f || point.y > 2.25f || point.z <= .2f || point.z > 2f)
                        errors.Add(name + ": muzzle is outside the playable rig " + point);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(baked);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }
}
