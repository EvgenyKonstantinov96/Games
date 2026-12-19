using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ZombieSurvivalRun.EditorTools
{
    public static class ZSRAndroidDevelopmentBuild
    {
        const string Scene = "Assets/Scenes/ZSR_Main.unity";
        const string PackageId = "com.zombiesurvival.run3d.dev";
        const BuildTarget Target = BuildTarget.Android;
        const BuildOptions Options = BuildOptions.Development;

        public static void Run()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, Target))
                throw new BuildFailedException("Install Android Build Support for this Unity Editor.");
            if (EditorUserBuildSettings.activeBuildTarget != Target)
                throw new BuildFailedException("Start this batch with -buildTarget Android.");
            LogToolchain();
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Scene) == null ||
                !EditorBuildSettings.scenes.Any(s => s.enabled && s.path == Scene))
                throw new BuildFailedException("Enabled gameplay scene missing: " + Scene);

            string[] arguments = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(arguments, "-zsrOutput");
            if (index < 0 || index + 1 == arguments.Length || !Path.IsPathRooted(arguments[index + 1]))
                throw new BuildFailedException("-zsrOutput requires an absolute output directory.");
            string folder = Path.GetFullPath(arguments[index + 1]);
            Directory.CreateDirectory(folder);
            string apk = Path.Combine(folder, "ZombieSurvivalRun-dev.apk");
            if (File.Exists(apk) || File.Exists(apk + ".sha256"))
                throw new BuildFailedException("Choose a fresh output directory: " + folder);

            var namedTarget = NamedBuildTarget.Android;
            var backend = PlayerSettings.GetScriptingBackend(namedTarget);
            var architectures = PlayerSettings.Android.targetArchitectures;
            string identifier = PlayerSettings.GetApplicationIdentifier(namedTarget);
            string title = PlayerSettings.productName;
            bool bundle = EditorUserBuildSettings.buildAppBundle;
            bool exportProject = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            bool perArchitecture = PlayerSettings.Android.buildApkPerCpuArchitecture;
            bool expansion = PlayerSettings.Android.splitApplicationBinary;
            bool customSigning = PlayerSettings.Android.useCustomKeystore;
            try
            {
                PlayerSettings.SetScriptingBackend(namedTarget, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                PlayerSettings.SetApplicationIdentifier(namedTarget, PackageId);
                PlayerSettings.productName = "Zombie Survival Run Development";
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                PlayerSettings.Android.buildApkPerCpuArchitecture = false;
                PlayerSettings.Android.splitApplicationBinary = false;
                PlayerSettings.Android.useCustomKeystore = false;

                Debug.Log($"[ZSR APK] Unity={Application.unityVersion}, target={EditorUserBuildSettings.activeBuildTarget}, " +
                    $"backend={PlayerSettings.GetScriptingBackend(namedTarget)}, ABI={PlayerSettings.Android.targetArchitectures}, " +
                    $"package={PlayerSettings.GetApplicationIdentifier(namedTarget)}, name={PlayerSettings.productName}, " +
                    $"version={PlayerSettings.bundleVersion} ({PlayerSettings.Android.bundleVersionCode}), " +
                    $"minSDK={PlayerSettings.Android.minSdkVersion}, targetSDK={PlayerSettings.Android.targetSdkVersion}, " +
                    $"development={Options}, appBundle={EditorUserBuildSettings.buildAppBundle}, " +
                    $"customSigning={PlayerSettings.Android.useCustomKeystore}, scene={Scene}, output={apk}");

                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    target = Target, targetGroup = BuildTargetGroup.Android, options = Options,
                    scenes = new[] { Scene }, locationPathName = apk
                });
                if (report == null) throw new BuildFailedException("BuildPipeline returned no BuildReport.");
                var summary = report.summary;
                Debug.Log($"[ZSR APK] BuildReport result={summary.result}, platform={summary.platform}, " +
                    $"options={summary.options}, errors={summary.totalErrors}, warnings={summary.totalWarnings}, " +
                    $"elapsed={summary.totalTime}, path={summary.outputPath}");
                if (summary.result != BuildResult.Succeeded || summary.platform != Target ||
                    (summary.options & Options) != Options || !File.Exists(apk) || new FileInfo(apk).Length == 0)
                    throw new BuildFailedException("Development APK build did not complete. See the Unity build log.");
            }
            finally
            {
                PlayerSettings.Android.useCustomKeystore = customSigning;
                PlayerSettings.Android.splitApplicationBinary = expansion;
                PlayerSettings.Android.buildApkPerCpuArchitecture = perArchitecture;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = exportProject;
                EditorUserBuildSettings.buildAppBundle = bundle;
                PlayerSettings.productName = title;
                PlayerSettings.SetApplicationIdentifier(namedTarget, identifier);
                PlayerSettings.Android.targetArchitectures = architectures;
                PlayerSettings.SetScriptingBackend(namedTarget, backend);
            }

            using var input = File.OpenRead(apk);
            using (var zip = new ZipArchive(input, ZipArchiveMode.Read, true))
            {
                var abis = zip.Entries.Select(e => e.FullName.Split('/'))
                    .Where(parts => parts.Length == 3 && parts[0] == "lib" && parts[2].EndsWith(".so"))
                    .Select(parts => parts[1]).Distinct().ToArray();
                if (abis.Length != 1 || abis[0] != "arm64-v8a" || zip.GetEntry("AndroidManifest.xml") == null ||
                    zip.GetEntry("lib/arm64-v8a/libil2cpp.so") == null)
                    throw new BuildFailedException("APK does not contain the expected ARM64 IL2CPP player.");
            }
            input.Position = 0;
            using var sha = SHA256.Create();
            string hash = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
            File.WriteAllText(apk + ".sha256", hash + "  " + Path.GetFileName(apk) + "\n");
            Debug.Log($"[ZSR APK] SHA-256 {hash} ({input.Length} bytes)");
        }

        static void LogToolchain()
        {
            // This optional assembly is shipped only with Android Build Support.
            const string settingsType = "UnityEditor.Android.AndroidExternalToolsSettings";
            var tools = Type.GetType(settingsType + ", UnityEditor.Android.Extensions")
                ?? AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(settingsType, false))
                    .FirstOrDefault(type => type != null);
            if (tools == null)
                throw new BuildFailedException("AndroidExternalToolsSettings is unavailable. Check Android Build Support.");
            string sdk = ToolRoot(tools, "sdkRootPath");
            string ndk = ToolRoot(tools, "ndkRootPath");
            string jdk = ToolRoot(tools, "jdkRootPath");
            string binary = Application.platform == RuntimePlatform.WindowsEditor ? ".exe" : "";
            RequireFile(Path.Combine(jdk, "bin", "javac" + binary));
            RequireFile(Path.Combine(jdk, "bin", "java" + binary));
            RequireFile(Path.Combine(sdk, "platform-tools", "adb" + binary));
            string[] platforms = ToolVersions(sdk, "platforms", "android.jar");
            string[] buildTools = ToolVersions(sdk, "build-tools", "aapt2" + binary);
            string ndkTools = Path.Combine(ndk, "toolchains", "llvm", "prebuilt");
            if (!Directory.Exists(ndkTools) || !Directory.GetDirectories(ndkTools).Any(p =>
                    File.Exists(Path.Combine(p, "bin", "clang" + binary))))
                throw new BuildFailedException("NDK LLVM compiler missing under " + ndkTools);
            Debug.Log($"[ZSR APK] SDK={sdk}, installed platforms={string.Join(", ", platforms)}, " +
                $"installed build-tools={string.Join(", ", buildTools)}; NDK={ndk} " +
                $"({ReadVersion(Path.Combine(ndk, "source.properties"), "Pkg.Revision")}); " +
                $"JDK={jdk} ({ReadVersion(Path.Combine(jdk, "release"), "JAVA_VERSION")}).");
        }

        static string ToolRoot(Type tools, string property)
        {
            var member = tools.GetProperty(property, BindingFlags.Public | BindingFlags.Static);
            string path = member?.GetValue(null) as string;
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
                throw new BuildFailedException("Missing configured Android toolchain directory: " + property);
            return path;
        }

        static void RequireFile(string file)
        {
            if (!File.Exists(file)) throw new BuildFailedException("Missing toolchain file: " + file);
        }

        static string[] ToolVersions(string sdk, string group, string tool)
        {
            string dir = Path.Combine(sdk, group);
            var versions = Directory.Exists(dir) ? Directory.GetDirectories(dir)
                .Where(p => File.Exists(Path.Combine(p, tool))).Select(Path.GetFileName).OrderBy(p => p).ToArray()
                : Array.Empty<string>();
            if (versions.Length == 0) throw new BuildFailedException("No installed " + tool + " under " + dir);
            return versions;
        }

        static string ReadVersion(string file, string key)
        {
            RequireFile(file);
            foreach (string line in File.ReadLines(file))
            {
                string[] parts = line.Split(new[] { '=' }, 2);
                if (parts.Length == 2 && parts[0].Trim() == key) return parts[1].Trim().Trim('"');
            }
            throw new BuildFailedException("Missing " + key + " in " + file);
        }
    }
}
