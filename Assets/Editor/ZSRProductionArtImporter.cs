using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZombieSurvivalRun.EditorTools
{
    /// <summary>Import the shipped FBX skins and their single baked motion take.</summary>
    public sealed class ZSRProductionArtImporter : AssetPostprocessor
    {
        const string Folder = "Assets/Resources/ProductionArt/";

        public override uint GetVersion() => 9;

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder) || Path.GetExtension(assetPath) != ".fbx") return;
            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.optimizeGameObjects = false;
            importer.preserveHierarchy = true;
            importer.skinWeights = ModelImporterSkinWeights.Standard;
            importer.bakeAxisConversion = true;
            importer.useFileScale = true;
            importer.globalScale = 1f;
            importer.importCameras = false;
            importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (TextureImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            importer.textureType = name.EndsWith("_normal") ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (name.EndsWith("_surface")) importer.sRGBTexture = false;
            if (name.StartsWith("CharacterAtlas"))
            {
                importer.maxTextureSize = 2048;
                importer.filterMode = FilterMode.Trilinear;
                importer.sRGBTexture = name == "CharacterAtlas" || name == "CharacterAtlas_emission";
            }
            // This plate fills a 760 x 912 target in the detailed path. The default
            // 512 Android cap discarded small writing, window boards and lamp details.
            bool apartment = name == "Floor17";
            if (apartment)
            {
                importer.maxTextureSize = 2048;
                importer.filterMode = FilterMode.Trilinear;
                importer.sRGBTexture = true;
            }
            importer.wrapMode = name.StartsWith("Highway") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = false;
            importer.anisoLevel = name.StartsWith("Highway") ? 8 : 1;
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = apartment || name.StartsWith("CharacterAtlas") || name == "Highway" ? 2048 :
                name.StartsWith("Horizon") || name.StartsWith("Highway_") ? 1024 : 512;
            android.format = apartment || name == "Highway_normal" ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);
        }
    }
}
