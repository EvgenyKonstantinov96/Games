using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Xml;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ZombieSurvivalRun.EditorTools
{
    public static class ZSRNativeSmoke
    {
        const string ScenePath = "Assets/Scenes/ZSR_Main.unity";
        const string Active = "ZSR.NativeSmoke.Active";
        const string FirstError = "ZSR.NativeSmoke.FirstError";
        const string CaseName = "MainScene_KeyboardPaceTraceDefeatAndRetry";
        static readonly List<string> steps = new();
        static IEnumerator flow;
        static double started;
        static int frame = -1;
        static Keyboard smokeKeyboard;
        static InputSettings.EditorInputBehaviorInPlayMode previousInputRouting;
        static bool previousRunInBackground;
        static bool changedInputRouting;
        static ZSRGame controlledGame;
        static readonly Dictionary<FieldInfo, float> spawnTimers = new();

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
            var controls = ExerciseKeyboard(game);
            while (controls.MoveNext()) yield return null;
            while (!Click("Ⅱ")) yield return null;
            Require(game.State == ZSRState.Paused, "Pause button did not pause.");
            float elapsed = game.Elapsed;
            for (int i = 0; i < 5; i++) yield return null;
            Require(game.State == ZSRState.Paused && game.Elapsed == elapsed, "Course advanced during pause.");
            while (!Click("ПРОДОЛЖИТЬ")) yield return null;
            Require(game.IsRunning, "Resume button did not resume.");
            while (game.Elapsed <= elapsed) yield return null;
            steps.Add("playing, pause, resume");
            float lethalDeadline = game.Elapsed + 2f;
            while (game.IsRunning && game.Hero.Health > 0)
            {
                // A contact during the longer input checks can leave the normal
                // hit-recovery gate active. Wait through it via the real method.
                game.HurtPlayer(10000);
                yield return null;
                Require(game.Elapsed < lethalDeadline, "Lethal damage did not pass the normal recovery gate.");
            }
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

        // Drive the real Input System event queue and normal player frames.
        // Calling Steer/RequestPace directly would miss the keyboard integration.
        static IEnumerator ExerciseKeyboard(ZSRGame game)
        {
            EventSystem.current.SetSelectedGameObject(null);
            // Hold the fresh scene's natural encounters while testing input.
            // A separate, explicit encounter below exercises actual shooting.
            controlledGame = game;
            foreach (string name in new[] { "waveTimer", "coinTimer", "gateTimer", "carTimer" })
            {
                var field = typeof(ZSRGame).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                Require(field != null && field.FieldType == typeof(float), "Missing smoke fixture timer: " + name);
                spawnTimers.Add(field, (float)field.GetValue(game));
                field.SetValue(game, float.PositiveInfinity);
            }
            // Input System discards queued events without Game View focus in
            // this routing mode unless the application can run in background.
            previousInputRouting = InputSystem.settings.editorInputBehaviorInPlayMode;
            previousRunInBackground = Application.runInBackground;
            changedInputRouting = true;
            Application.runInBackground = true;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            smokeKeyboard = InputSystem.AddDevice<Keyboard>("ZSR isolated smoke keyboard");
            var projection = ExerciseSteeringProjection(game);
            while (projection.MoveNext()) yield return null;
            foreach (Key key in new[] { Key.D, Key.LeftArrow })
            {
                float before = game.Hero.PositionX;
                float limit = game.Elapsed + .50f;
                float direction = key == Key.D ? 1f : -1f;
                InputSystem.QueueStateEvent(smokeKeyboard, new KeyboardState(key));
                var pressed = AwaitKey(key, true);
                while (pressed.MoveNext()) yield return null;
                double laneDeadline = EditorApplication.timeSinceStartup + 5;
                while ((game.Hero.PositionX - before) * direction < 2.9f)
                {
                    Require(game.IsRunning && smokeKeyboard[key].isPressed && game.Elapsed < limit &&
                        EditorApplication.timeSinceStartup < laneDeadline,
                        "Held key did not move the real hero 2.9 m within 0.50 game seconds: " + key);
                    yield return null;
                }
                Require(game.Elapsed <= limit + .00001f, "Adjacent lane was reached too late: " + key);
                InputSystem.QueueStateEvent(smokeKeyboard, new KeyboardState());
                var released = AwaitKey(key, false);
                while (released.MoveNext()) yield return null;
                float stopped = game.Hero.PositionX;
                for (int i = 0; i < 5; i++)
                {
                    yield return null;
                    Require(Mathf.Abs(game.Hero.PositionX - stopped) < .00001f,
                        "Real hero drifted after processed keyboard release.");
                }
            }
            steps.Add("real queued D/left-arrow holds, 2.9 m in 0.50 game seconds on each side, exact release stops");

            float reversalOrigin = game.Hero.PositionX;
            float rightLimit = game.Elapsed + .25f;
            InputSystem.QueueStateEvent(smokeKeyboard, new KeyboardState(Key.D));
            var rightKey = AwaitKey(Key.D, true);
            while (rightKey.MoveNext()) yield return null;
            double pushDeadline = EditorApplication.timeSinceStartup + 5;
            while (game.Hero.PositionX - reversalOrigin < .10f)
            {
                Require(game.IsRunning && game.Elapsed < rightLimit &&
                    EditorApplication.timeSinceStartup < pushDeadline, "Rightward push before reversal did not start.");
                yield return null;
            }
            // The same event releases D and presses LeftArrow. Do not let the
            // old steering speed settle during a synthetic neutral frame.
            InputSystem.QueueStateEvent(smokeKeyboard, new KeyboardState(Key.LeftArrow));
            var leftKey = AwaitKey(Key.LeftArrow, true);
            while (leftKey.MoveNext()) yield return null;
            Require(!smokeKeyboard[Key.D].isPressed, "Reversal event left the previous key held.");
            float reversalX = game.Hero.PositionX;
            float reversalLimit = game.Elapsed + .20f;
            double reversalDeadline = EditorApplication.timeSinceStartup + 5;
            while (reversalX - game.Hero.PositionX < .10f)
            {
                Require(game.IsRunning && game.Hero.PositionX <= reversalX + .00001f &&
                    game.Elapsed < reversalLimit && EditorApplication.timeSinceStartup < reversalDeadline,
                    "Hero continued in the previous direction after a keyboard reversal.");
                yield return null;
            }
            Require(game.Elapsed <= reversalLimit + .00001f, "Reverse motion started too late.");
            InputSystem.QueueStateEvent(smokeKeyboard, new KeyboardState());
            var reversalRelease = AwaitKey(Key.LeftArrow, false);
            while (reversalRelease.MoveNext()) yield return null;
            steps.Add("single keyboard event reverses right to left without residual rightward travel");

            float normal = game.PavementSpeed;
            foreach (Key key in new[] { Key.W, Key.S })
            {
                float pressed = game.Elapsed;
                InputSystem.QueueStateEvent(smokeKeyboard, new KeyboardState(key));
                var arrived = AwaitKey(key, true);
                while (arrived.MoveNext()) yield return null;
                bool reached = false;
                while (game.Elapsed < pressed + .7f)
                {
                    yield return null;
                    float expected = key == Key.W ? 1.26f : .155f;
                    reached |= Mathf.Abs(game.PavementSpeed / normal - expected) < .0001f;
                }
                InputSystem.QueueStateEvent(smokeKeyboard, new KeyboardState());
                var released = AwaitKey(key, false);
                while (released.MoveNext()) yield return null;
                Require(reached, "Queued keyboard pace command did not change actual pavement speed: " + key);
                while (game.Elapsed < pressed + 2.6f) yield return null;
                Require(Mathf.Abs(game.PavementSpeed - normal) < .001f,
                    "Pace did not return to ordinary running after the action.");
                // Let the actual common cooldown finish before testing the other action.
                while (game.Elapsed < pressed + 4.5f) yield return null;
            }
            steps.Add("real queued W/S, actual pavement speed, two-second expiry/recovery and common cooldown");

            var spawn = typeof(ZSRGame).GetMethod("SpawnEnemy", BindingFlags.Instance | BindingFlags.NonPublic);
            Require(spawn != null, "Cannot prepare the isolated shooting encounter.");
            int ammoBefore = game.Ammo;
            spawn.Invoke(game, new object[] { ZombieType.Armored, game.Hero.PositionX, 18f });
            float deadline = game.Elapsed + 3f;
            bool framedTrace = false;
            while (game.Elapsed < deadline && !framedTrace)
            {
                yield return null;
                // Contact slashes share the effect pool. An actual magazine
                // decrement ties this observation to a weapon shot.
                if (game.Ammo >= ammoBefore) continue;
                foreach (var line in UnityEngine.Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None))
                {
                    if (line.name != "Pooled bullet tracer" || !line.enabled ||
                        !line.gameObject.activeInHierarchy || line.positionCount != 2) continue;
                    var camera = Camera.main;
                    Require(camera != null, "Gameplay camera is missing.");
                    Vector3 a = camera.WorldToViewportPoint(line.GetPosition(0));
                    Vector3 b = camera.WorldToViewportPoint(line.GetPosition(1));
                    framedTrace = a.z > camera.nearClipPlane && b.z > camera.nearClipPlane &&
                        b.x > 0f && b.x < 1f && b.y > 0f && b.y < 1f &&
                        line.endWidth > 0f && line.endColor.a > .1f;
                    if (framedTrace) break;
                }
            }
            Require(framedTrace, "No enabled, camera-framed tracer was observed during a real shooting encounter.");
            steps.Add("actual shooting encounter, enabled tracer geometry inside gameplay camera; not pixel/occlusion acceptance");
            RestoreInput();
            RestoreSpawnTimers();
        }

        static IEnumerator ExerciseSteeringProjection(ZSRGame game)
        {
            const float dt = 1f / 30f;
            const float width = 390f;
            const float height = 844f;
            var camera = Camera.main;
            Require(camera != null, "Missing run camera during steering.");
            Transform model = null;
            // These names contain a slash, so Transform.Find would interpret them as paths.
            foreach (Transform child in game.Hero.transform)
                if (child.gameObject.activeInHierarchy &&
                    (child.name == "MAX / skeletal character" || child.name == "EVA / skeletal character"))
                    model = child;
            Require(model != null && model.GetComponentInChildren<SkinnedMeshRenderer>() != null,
                "Missing active skeletal model for steering projection.");

            float ProjectModel()
            {
                // Use the presentation parent at chest height. Bone sway should
                // not count as a camera bounce. Unity applies the live lens here.
                Vector3 p = camera.WorldToViewportPoint(model.position + Vector3.up * 1.2f);
                Require(p.z > camera.nearClipPlane && p.y > 0f && p.y < 1f && Mathf.Abs(2f * p.x - 1f) < .84f,
                    $"Hero left the safe portrait frame at {p}.");
                return width * p.x;
            }

            float previousStep = Time.captureDeltaTime;
            float maxReturn = 0f, maxStep = 0f, maxOffset = 0f;
            try
            {
                Time.captureDeltaTime = dt;
                camera.aspect = width / height;
                // Drain any simulation debt left by importing and entering the scene.
                for (int i = 0; i < 32; i++) yield return null;
                float screenX = ProjectModel();
                int lastFrame = Time.frameCount;
                // Each push lasts 300 ms. A change of sign without a zero in
                // between queues the key-up and opposite key-down together.
                foreach (int direction in new[] { 1, 0, -1, 0, 1, -1, 0, -1, 1, 0 })
                {
                    float startX = game.Hero.PositionX;
                    float startPixel = screenX;
                    float previousX = startX;
                    int lastSign = 0;
                    int turns = 0;
                    InputSystem.QueueStateEvent(smokeKeyboard, direction == 0 ? new KeyboardState() :
                        new KeyboardState(direction > 0 ? Key.D : Key.A));
                    for (int i = 0; i < (direction == 0 ? 15 : 9); i++)
                    {
                        yield return null;
                        Require(game.IsRunning && Time.frameCount == lastFrame + 1 &&
                            Mathf.Abs(Time.deltaTime - dt) < .00001f && Mathf.Abs(game.FrameStep - dt) < .00001f,
                            "Steering replay requires every consecutive 30 Hz game frame.");
                        lastFrame = Time.frameCount;
                        Require(smokeKeyboard[Key.D].isPressed == (direction > 0) &&
                            smokeKeyboard[Key.A].isPressed == (direction < 0), "Unexpected keyboard state during projection.");
                        float x = game.Hero.PositionX;
                        float pixel = ProjectModel();
                        float delta = pixel - screenX;
                        maxStep = Mathf.Max(maxStep, Mathf.Abs(delta));
                        maxOffset = Mathf.Max(maxOffset, Mathf.Abs(model.position.x - x));
                        if (direction == 0)
                        {
                            Require(Mathf.Abs(x - startX) < .00001f, "Root drifted during model settling.");
                            maxReturn = Mathf.Max(maxReturn, Mathf.Abs(pixel - startPixel));
                            if (Mathf.Abs(delta) > .05f)
                            {
                                int sign = Math.Sign(delta);
                                if (lastSign != 0 && lastSign != sign) turns++;
                                lastSign = sign;
                                Require(turns <= 1, "The model oscillated after release.");
                            }
                        }
                        else Require((x - previousX) * direction > 0f, "The root did not follow the current key.");
                        previousX = x;
                        screenX = pixel;
                    }
                    if (direction == 0)
                        Require(Mathf.Abs(model.position.x - startX) < .001f, "Model failed to settle within 500 ms.");
                    else
                        Require(Mathf.Abs((previousX - startX) * direction - 2.403f) < .005f,
                            "Incorrect 300 ms steering displacement.");
                }
                steps.Add($"30 Hz A/D model projection at 390x844, peak release {maxReturn:F2}px, " +
                    $"peak frame {maxStep:F2}px, model offset {maxOffset:F4}m.");
                Require(maxReturn <= 6f && maxStep <= 14f && maxOffset <= .26f,
                    $"Steering exceeded limits. Release {maxReturn:F2}px, step {maxStep:F2}px, offset {maxOffset:F4}m.");
            }
            finally
            {
                Time.captureDeltaTime = previousStep;
                camera.ResetAspect();
            }
        }

        static IEnumerator AwaitKey(Key key, bool pressed)
        {
            double deadline = EditorApplication.timeSinceStartup + 5;
            while (smokeKeyboard[key].isPressed != pressed || (pressed && Keyboard.current != smokeKeyboard))
            {
                Require(EditorApplication.timeSinceStartup < deadline,
                    "Input System did not consume the queued keyboard " + (pressed ? "press" : "release") + ": " + key);
                yield return null;
            }
        }

        static void RestoreInput()
        {
            if (smokeKeyboard != null && smokeKeyboard.added) InputSystem.RemoveDevice(smokeKeyboard);
            smokeKeyboard = null;
            if (!changedInputRouting) return;
            InputSystem.settings.editorInputBehaviorInPlayMode = previousInputRouting;
            Application.runInBackground = previousRunInBackground;
            changedInputRouting = false;
        }

        static void RestoreSpawnTimers()
        {
            if (controlledGame != null)
                foreach (var pair in spawnTimers) pair.Key.SetValue(controlledGame, pair.Value);
            spawnTimers.Clear();
            controlledGame = null;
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
            RestoreSpawnTimers();
            RestoreInput();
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
                xml.WriteAttributeString("name", CaseName);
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
