using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ZombieSurvivalRun.EditorTools
{
    internal static class ZSRPlayBuild
    {
        internal const string ApplicationId = "zombiesurvivalrun.com";
        const string Scene = "Assets/Scenes/ZSR_Main.unity";
        const string Menu = "Zombie Survival Run 0.8/Google Play/";

        [MenuItem(Menu + "1 • Closed test AAB (Yandex demo)")]
        static void Closed() => Build(true);

        [MenuItem(Menu + "2 • Release AAB (Yandex live)")]
        static void Release() => Build(false);

        static void Build(bool demo)
        {
            var target = NamedBuildTarget.Android;
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android ||
                !BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                throw new BuildFailedException("Install Android Build Support with SDK, NDK and OpenJDK, then switch to Android.");
            if (PlayerSettings.GetApplicationIdentifier(target) != ApplicationId)
                throw new BuildFailedException("Check the Play package ID in Player Settings. Expected " + ApplicationId);
            if (!PlayerSettings.Android.useCustomKeystore || string.IsNullOrEmpty(PlayerSettings.Android.keystoreName)
                || string.IsNullOrEmpty(PlayerSettings.Android.keyaliasName))
                throw new BuildFailedException("Select the upload keystore and alias in Android Publishing Settings.");
            int code = PlayerSettings.Android.bundleVersionCode;
            if (code < 1 || code > 2100000000) throw new BuildFailedException("Invalid Android version code.");
            if (!File.Exists(Scene) || !File.Exists("Tools/Android/FloorAds.java"))
                throw new BuildFailedException("Missing game scene or Yandex bridge. Extract the complete project.");
            if (PlayerSettings.GetScriptingDefineSymbols(target).Split(';').Any(s =>
                s.Trim() == "ZSR_PLAY_DEMO" || s.Trim() == "ZSR_AD_TEST"))
                throw new BuildFailedException("Remove permanent ZSR_PLAY_DEMO or ZSR_AD_TEST defines.");
            string track = demo ? "closed-demo" : "release-live";
            string path = Path.GetFullPath($"Builds/Play/{ApplicationId}-{code}-{track}.aab");
            if (File.Exists(path)) throw new BuildFailedException("Output exists. Archive it or increase Bundle Version Code.");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            bool bundle = EditorUserBuildSettings.buildAppBundle;
            bool export = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            bool split = PlayerSettings.Android.splitApplicationBinary;
            bool perCpu = PlayerSettings.Android.buildApkPerCpuArchitecture;
            try
            {
                if (PlayerSettings.GetScriptingBackend(target) != ScriptingImplementation.IL2CPP ||
                    (PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARM64) == 0)
                    throw new BuildFailedException("Enable IL2CPP and ARM64 for Google Play.");
                EditorUserBuildSettings.buildAppBundle = true;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                PlayerSettings.Android.splitApplicationBinary = false;
                PlayerSettings.Android.buildApkPerCpuArchitecture = false;
                var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.None, scenes = new[] { Scene }, locationPathName = path,
                    extraScriptingDefines = demo ? new[] { "ZSR_PLAY_DEMO" } : Array.Empty<string>()
                });
                if (result == null || result.summary.result != BuildResult.Succeeded ||
                    (result.summary.options & BuildOptions.Development) != 0)
                    throw new BuildFailedException("Release app bundle build failed. Check the Unity log.");
                using var zip = new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read);
                if (zip.GetEntry("base/manifest/AndroidManifest.xml") == null ||
                    zip.GetEntry("base/lib/arm64-v8a/libil2cpp.so") == null ||
                    !zip.Entries.Any(e => e.FullName.StartsWith("META-INF/", StringComparison.Ordinal) &&
                        (e.Name.EndsWith(".RSA") || e.Name.EndsWith(".DSA") || e.Name.EndsWith(".EC"))))
                    throw new BuildFailedException("Missing manifest, ARM64 IL2CPP or JAR signature entry.");
                Debug.Log($"[ZSR Play] {track} v{code} {path}");
            }
            finally
            {
                PlayerSettings.Android.buildApkPerCpuArchitecture = perCpu;
                PlayerSettings.Android.splitApplicationBinary = split;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = export;
                EditorUserBuildSettings.buildAppBundle = bundle;
            }
        }
    }
}
