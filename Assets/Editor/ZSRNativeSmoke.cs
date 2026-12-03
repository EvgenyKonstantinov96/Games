using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ZombieSurvivalRun.EditorTools
{
    public static class ZSRNativeSmoke
    {
        const string ScenePath = "Assets/Scenes/ZSR_Main.unity";
        const string Active = "ZSR.NativeSmoke.Active";
        const string FirstError = "ZSR.NativeSmoke.FirstError";
        static readonly List<string> steps = new();
        static IEnumerator flow;
        static double started;
        static int frame = -1;

        // Invoked only by the isolated batch launcher. SessionState survives
        // the domain reload when entering Play Mode.
        public static void Run()
        {
            CheckIsolation();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            SessionState.SetString(FirstError, "");
            SessionState.SetBool(Active, true);
            Attach();
            EditorApplication.EnterPlaymode();
        }

        static void CheckIsolation()
        {
            string id = Environment.GetEnvironmentVariable("ZSR_SMOKE_ID");
            string project = Environment.GetEnvironmentVariable("ZSR_SMOKE_PROJECT");
            if (!Application.isBatchMode || !Guid.TryParseExact(id, "N", out _) ||
                Application.companyName != "ZSR Native Smoke" || Application.productName != "Smoke-" + id ||
                string.IsNullOrEmpty(project) || !string.Equals(Path.GetFullPath(project),
                    Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
                    Application.platform == RuntimePlatform.WindowsEditor ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidOperationException("Use run_native_smoke.py to create an isolated project and PlayerPrefs identity.");
        }

        [InitializeOnLoadMethod]
        static void Attach()
        {
            if (!SessionState.GetBool(Active, false)) return;
            Application.logMessageReceived -= RecordError;
            Application.logMessageReceived += RecordError;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void RecordError(string message, string trace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Assert && type != LogType.Exception) return;
            if (SessionState.GetString(FirstError, "").Length == 0)
                SessionState.SetString(FirstError, message + Environment.NewLine + trace);
        }

        static void Tick()
        {
            if (!Application.isPlaying || !EditorApplication.isPlaying) return;
            try
            {
                if (flow == null)
                {
                    CheckIsolation();
                    started = EditorApplication.timeSinceStartup;
                    flow = Exercise();
                }
                string error = SessionState.GetString(FirstError, "");
                Require(error.Length == 0, error);
                Require(EditorApplication.timeSinceStartup - started < 120, "Timed out after " + string.Join(", ", steps));
                if (Time.frameCount == frame) return;
                frame = Time.frameCount;
                if (flow.MoveNext()) return;
            }
            catch (Exception ex)
            {
                Complete(ex.ToString());
                return;
            }
            Complete(null);
        }

        static IEnumerator Exercise()
        {
            Require(SceneManager.GetActiveScene().path == ScenePath, "Wrong active scene.");
            while (ZSRGame.Instance == null) yield return null;
            var game = ZSRGame.Instance;
            Require(game.State == ZSRState.Menu && game.Level == 1 && game.UnlockedLevel == 1 &&
                    !PlayerPrefs.HasKey("zsr40_coins"), "Expected a fresh level-one menu.");
            steps.Add("scene, bootstrap, fresh menu");
            while (!Click("ИГРАТЬ")) yield return null;
            for (int page = 0; page < 2; page++)
            {
                double until = Time.realtimeSinceStartupAsDouble + .4;
                do
                {
                    yield return null;
                    Require(game.State == ZSRState.Briefing && game.Elapsed == 0, "Run advanced during briefing.");
                } while (Time.realtimeSinceStartupAsDouble < until);
                while (!Click(page == 0 ? "ДАЛЕЕ  ›" : "НАЧАТЬ ЗАБЕГ")) yield return null;
                steps.Add("manual briefing page " + (page + 1));
            }
            Require(game.IsRunning && game.Hero != null && game.Hero.Health > 0, "Hero did not enter run.");
            while (game.Elapsed < .15f) yield return null;
            while (!Click("Ⅱ")) yield return null;
            Require(game.State == ZSRState.Paused, "Pause button did not pause.");
            float elapsed = game.Elapsed;
            for (int i = 0; i < 5; i++) yield return null;
            Require(game.State == ZSRState.Paused && game.Elapsed == elapsed, "Course advanced during pause.");
            while (!Click("ПРОДОЛЖИТЬ")) yield return null;
            Require(game.IsRunning, "Resume button did not resume.");
            while (game.Elapsed <= elapsed) yield return null;
            steps.Add("playing, pause, resume");
            game.HurtPlayer(10000);
            while (game.State == ZSRState.Playing) yield return null;
            Require(game.State == ZSRState.Defeat && game.Hero.Health == 0 &&
                    PlayerPrefs.GetInt("zsr40_coins", -1) == game.Coins, "Defeat or saved payout missing.");
            while (!Click("ПОВТОРИТЬ")) yield return null;
            Require(game.State == ZSRState.Briefing && game.Level == 1 && game.Hero.Health == game.Hero.MaxHealth,
                    "Retry did not rebuild level one.");
            while (!Click("ДАЛЕЕ  ›")) yield return null;
            while (!Click("НАЧАТЬ ЗАБЕГ")) yield return null;
            while (game.Elapsed <= 0) yield return null;
            Require(game.IsRunning, "Retry did not advance.");
            steps.Add("lethal gameplay damage, defeat, saved payout, level-one retry running");
            yield return null;
        }

        static bool Click(string label)
        {
            var obj = GameObject.Find("BUTTON: " + label);
            if (obj == null || !obj.TryGetComponent<Button>(out var button) || !button.IsInteractable() ||
                EventSystem.current == null) return false;
            var click = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            return ExecuteEvents.Execute(obj, click, ExecuteEvents.pointerClickHandler);
        }

        static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
        }

        static void Complete(string failure)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= RecordError;
            SessionState.SetBool(Active, false);
            int code = failure == null ? 0 : 1;
            try
            {
                string path = Environment.GetEnvironmentVariable("ZSR_SMOKE_RESULT");
                using var xml = XmlWriter.Create(path, new XmlWriterSettings { Indent = true, CheckCharacters = false });
                xml.WriteStartElement("testsuite");
                xml.WriteAttributeString("name", "ZSR native Editor Play Mode");
                xml.WriteAttributeString("tests", "1");
                xml.WriteAttributeString("failures", code.ToString());
                xml.WriteStartElement("testcase");
                xml.WriteAttributeString("name", "MainScene_DefeatAndRetry");
                if (failure != null) xml.WriteElementString("failure", failure);
                xml.WriteElementString("system-out", Application.unityVersion + Environment.NewLine + string.Join(Environment.NewLine, steps));
                xml.WriteEndElement();
                xml.WriteEndElement();
            }
            catch (Exception ex) { Debug.LogException(ex); code = 2; }
            EditorApplication.Exit(code);
        }
    }
}
