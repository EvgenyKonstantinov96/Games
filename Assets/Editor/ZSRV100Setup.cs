#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZombieSurvivalRun.EditorTools
{
    /// <summary>Safe explicit install and repeatable checks. Does not assert Unity Play Mode testing.</summary>
    public static class ZSRV100Setup
    {
        static int ok, warning, error;
        static void Check(int n, string subject, bool passed, bool advisory = false)
        {
            string msg = "[ZSR 1.0 / CHECK " + n.ToString("00") + "/25] " + subject + " — " +
                (passed ? "OK" : advisory ? "CHECK MANUALLY" : "FAIL");
            if (passed) { ok++; Debug.Log(msg); }
            else if (advisory) { warning++; Debug.LogWarning(msg); }
            else { error++; Debug.LogError(msg); }
        }
        static bool FilePresent(string f) => File.Exists(f);
        static bool SourceContains(string path, string fragment) => FilePresent(path) && File.ReadAllText(path).Contains(fragment);
        static bool Resource(string f) => AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(f) != null;
        static bool Rig(GameObject obj)
        {
            if (obj == null || obj.GetComponentInChildren<Renderer>(true) == null) return false;
            bool legs = false, head = false;
            foreach (var t in obj.GetComponentsInChildren<Transform>(true))
            {
                var name = t.name.ToLowerInvariant();
                if (name.Contains("leg") || name.Contains("thigh")) legs = true;
                if (name.Contains("head")) head = true;
            }
            return legs && head;
        }
        [MenuItem("Zombie Survival Run 1.0/1 - Prepare Complete Game")]
        public static void Prepare()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            ZSRProjectSetup.CreateScene();
            Debug.Log("[ZSR 1.0] Complete game prepared. Follow menu 2 to import optional external models, menu 3 to create rig animation controllers, and menu 4 to open the scene.");
        }
        [MenuItem("Zombie Survival Run 1.0/2 - Download Polyfork GLB Models (verify licence)")]
        public static void ImportFreeModels()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            ZSRPolyforkInstaller.Download();
            Debug.Log("[ZSR 1.0] After model import and Unity recompile finish, use menu 3 for actual model-specific animation controllers.");
        }
        [MenuItem("Zombie Survival Run 1.0/3 - Rebuild Character Animation Controllers")]
        public static void Animate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            ZSRLuxMotionBuilder.ApplyLux();
        }
        [MenuItem("Zombie Survival Run 1.0/4 - Open Full Game")]
        public static void Open() => ZSRProjectSetup.OpenGame();
        [MenuItem("Zombie Survival Run 1.0/5 - Run 25 Unity Asset Checks")]
        public static void Verify()
        {
            ok = warning = error = 0;
            string manifest = FilePresent("Packages/manifest.json") ? File.ReadAllText("Packages/manifest.json") : "";
            Check(1,"Unity 6.3 editor",Application.unityVersion.StartsWith("6000.3", StringComparison.Ordinal),true);
            Check(2,"URP dependency",manifest.Contains("com.unity.render-pipelines.universal"));
            Check(3,"Input System dependency",manifest.Contains("com.unity.inputsystem"));
            Check(4,"uGUI dependency",manifest.Contains("com.unity.ugui"));
            Check(5,"Animation module",manifest.Contains("com.unity.modules.animation"));
            Check(6,"Particle System module",manifest.Contains("com.unity.modules.particlesystem"));
            Check(7,"glTFast GLB import",manifest.Contains("com.unity.cloud.gltfast"));
            Check(8,"Game mechanics source",SourceContains("Assets/Scripts/ZSRLevelPlan.cs","internal const int Count = 1000") &&
                SourceContains("Assets/Scripts/ZSRGame.cs","MaxLevels = ZSRLevelPlan.Count"));
            Check(9,"Automatic target selection and firing",SourceContains("Assets/Scripts/ZSRGame.cs","var trackedTarget = FindTarget()") &&
                SourceContains("Assets/Scripts/ZSRGame.cs","Shoot(trackedTarget)"));
            Check(10,"Seven infected types",Enum.GetValues(typeof(ZombieType)).Length == 7);
            Check(11,"Mixed waves",SourceContains("Assets/Scripts/ZSRLevelPlan.cs","WaveUnit"));
            Check(12,"Independent 0.06x parallax",SourceContains("Assets/Scripts/ZSRParallaxCity.cs",".06f"));
            Check(13,"Parallax scene integration",SourceContains("Assets/Scripts/ZSRGame.cs","ZSRParallaxCity.Create"));
            Check(14,"No old circular bonus gate",SourceContains("Assets/Scripts/ZSRWorld.cs","ZSRVeilGateView.Build"));
            var gate = Resources.Load<Shader>("ProductionArt/ZSRBonusGate");
            Check(15,"Transparent bonus curtains",gate != null && gate.FindPropertyIndex("_IsVeil") >= 0 &&
                SourceContains("Assets/Scripts/ZSRVeilGateView.cs","veilMaterial.SetFloat(\"_IsVeil\", 1f)"));
            bool hazards = true;
            foreach (var mesh in new[] { "track_wreck", "track_wagon", "track_barrier", "track_spikes", "track_rubble" })
                hazards &= SourceContains("Assets/Scripts/ZSRWorld.cs", mesh) &&
                    Resources.Load<GameObject>("Meshes/" + mesh)?.GetComponentInChildren<MeshFilter>()?.sharedMesh != null;
            Check(16,"Four gameplay obstacles, both vehicle bodies", hazards);
            Check(17,"Asphalt and wet surface",Resource("Assets/Resources/ProductionArt/Highway.png") &&
                Resource("Assets/Resources/ProductionArt/Highway_surface.png"));
            Check(18,"Asphalt normal texture",Resource("Assets/Resources/ProductionArt/Highway_normal.png"));
            Check(19,"City art chapter one",Resource("Assets/Resources/ProductionArt/Horizon.jpg"));
            Check(20,"City art chapter two",Resource("Assets/Resources/ProductionArt/Horizon_Industrial.jpg"));
            Check(21,"City art chapter three",Resource("Assets/Resources/ProductionArt/Horizon_Evacuation.jpg"));
            bool weapons = true;
            foreach (var name in new [] {"pistol","rifle","shotgun","minigun"})
                weapons &= Resource("Assets/Resources/Artwork/Weapons/" + name + ".png");
            Check(22,"Unique arsenal graphics",weapons);
            bool gates = true;
            foreach (var name in new [] {"damage","rapid","shield","heal","magnet","drone"})
                gates &= Resource("Assets/Resources/Textures/Gates/veil_" + name + ".png");
            Check(23,"Six gate colours",gates);
            bool rigs = true, motions = true;
            var characters = new List<string>(Enum.GetNames(typeof(ZombieType))) { "Max", "Eva" };
            foreach (string name in characters)
            {
                string path = "Assets/Resources/ProductionArt/" + name + ".fbx";
                rigs &= Rig(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                motions &= ZSRProductionArtValidation.HasMotion(path, name == "Max" || name == "Eva");
            }
            Check(24,"Shipped survivor and infected FBX rigs",rigs);
            Check(25,"Shipped character motion takes",motions);
            Debug.Log("[ZSR 1.0] 25 CHECKS: " + ok + " passed, " + warning + " require user-side import/test, " + error + " failed. This is NOT a Unity Play Mode or Android FPS test.");
            EditorUtility.DisplayDialog("Zombie Survival Run / 25 checks",
                ok + " passed, " + warning + " warnings, " + error + " failed.\nSee Console.\nVisual motion, Android compatibility and FPS must be tested during real play.","OK");
        }
    }
}
#endif
