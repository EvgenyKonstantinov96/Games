#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ZombieSurvivalRun.EditorTools
{
    public static class ZSRGameCapture
    {
        const string GalleryCommand = "Zombie Survival Run 1.0/14 - Record Game View Gallery";
        const int Capacity = 32;
        static readonly HashSet<(ZSRState state,int level,int hero,int section,int detail)> Seen = new();
        static string gallery;
        static double nextFrame;

        [MenuItem(GalleryCommand)]
        public static void ToggleGallery()
        {
            if (gallery != null) { StopGallery(); return; }
            if (!EditorApplication.isPlaying || ZSRGame.Instance == null)
            {
                Debug.LogWarning("[ZSR] Enter Play Mode before recording a gallery.");
                return;
            }
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Screenshots",
                "Gallery-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")));
            Directory.CreateDirectory(folder);
            gallery = folder;
            Seen.Clear();
            nextFrame = 0;
            ZSRInterface.ReviewFrame += RecordFrame;
            EditorApplication.playModeStateChanged += OnPlayMode;
            Menu.SetChecked(GalleryCommand,true);
            Debug.Log("[ZSR] Recording visited Game View screens. Repeat this command to stop. " + gallery);
        }

        static void RecordFrame(ZSRGame game, int section, int detail)
        {
            double now = EditorApplication.timeSinceStartup;
            if (gallery == null || now < nextFrame || Screen.width < 1 || Screen.height < 1) return;
            if (!Seen.Add((game.State, game.Level, game.SelectedHero, section, detail))) return;
            try
            {
                string name = $"{Seen.Count:D2}-{game.State}-L{game.Level}-H{game.SelectedHero}-{section}-{detail}.png";
                ScreenCapture.CaptureScreenshot(Path.Combine(gallery, name));
                nextFrame = now + .45;
                if (Seen.Count >= Capacity) StopGallery();
            }
            catch (Exception error)
            {
                StopGallery();
                Debug.LogException(error);
            }
        }

        static void OnPlayMode(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode) StopGallery();
        }

        static void StopGallery()
        {
            ZSRInterface.ReviewFrame -= RecordFrame;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            Menu.SetChecked(GalleryCommand,false);
            Debug.Log($"[ZSR] Requested {Seen.Count} screenshots. Check the PNG files in {gallery}");
            gallery = null;
            Seen.Clear();
        }

        [MenuItem("Zombie Survival Run 0.8/5 • Save Game Screenshot")]
        public static void Capture()
        {
            if (!EditorApplication.isPlaying || ZSRGame.Instance == null)
            {
                Debug.LogWarning("[ZSR] Enter Play Mode, then choose Save Game Screenshot.");
                return;
            }
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath,"../Screenshots"));
            Directory.CreateDirectory(folder);
            var game = ZSRGame.Instance;
            string name = "ZSR-level-"+game.Level+"-"+game.State+"-"+
                DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".png";
            string path = Path.Combine(folder,name);
            ScreenCapture.CaptureScreenshot(path,2);
            Debug.Log("[ZSR] Saving Game View to "+path);
        }

        [MenuItem("Zombie Survival Run 0.8/6 • Open Screenshot Folder")]
        public static void OpenFolder()
        {
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath,"../Screenshots"));
            Directory.CreateDirectory(folder);
            EditorUtility.RevealInFinder(folder);
        }
    }
}
#endif
