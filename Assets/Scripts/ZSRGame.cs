using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZombieSurvivalRun
{
    public enum ZSRState { Menu, Heroes, Arsenal, Bonuses, Items, Levels, Playing, Paused, Victory, Defeat, Briefing, Base, Modes, Journal }
    public enum ZSRDamageKind { Bite, Claw, Acid, Collision, Slam, Collapse, Explosion, Aircraft }
    public enum ItemType { Medkit, Grenade, Drone, Armor }
    internal enum ZSRNoticePriority { Status, Damage, Threat }

    // A test campaign inherits the current inventory, then keeps all edits in
    // this game instance. Leaving the session discards the overlay at once.
    internal sealed class ZSRProgressStore
    {
#if UNITY_EDITOR
        Dictionary<string, int> preview;
        internal bool Training { get; private set; }
        Dictionary<string,int> suspended;
        internal void ToggleTraining()
        {
            if(Training) { preview=suspended; suspended=null; }
            else { suspended=preview; preview=new Dictionary<string,int>(); }
            Training=!Training;
        }
        internal bool IsTesting => preview != null;
        internal void ToggleTestMode() => preview = IsTesting ? null : new Dictionary<string, int>();
#endif
        internal int GetInt(string key, int fallback)
        {
#if UNITY_EDITOR
            if (IsTesting && preview.TryGetValue(key, out int value)) return value;
            if (Training) return fallback;
#endif
            return PlayerPrefs.GetInt(key, fallback);
        }

        internal void SetInt(string key, int value)
        {
#if UNITY_EDITOR
            if (IsTesting)
            {
                preview[key] = value;
                return;
            }
#endif
            PlayerPrefs.SetInt(key, value);
        }

        internal void Save()
        {
#if UNITY_EDITOR
            if (IsTesting) return;
#endif
            PlayerPrefs.Save();
        }
    }

    /// <summary>
    /// Zombie Survival Run 0.6.0 premium 3D prototype.
    /// Self-contained vertical Unity prototype with a 1,000-level campaign, improved visuals,
    /// weapon progression and upgradable tactical items.
    /// </summary>
    [DefaultExecutionOrder(-90)]
    public sealed partial class ZSRGame : MonoBehaviour
    {
        public const int MaxLevels = ZSRLevelPlan.Count;
        public const int MaxUpgradeLevel = ZSRLevelPlan.MaximumRank;

        const float RunCameraHeight = 2.79f;
        const float RunCameraDepth = -6.48f;
        const float RunCameraLookHeight = .49f;
        const float RunCameraLookDepth = 15.8f;
        const float RunCameraFollow = .90f;
        const float RunCameraLead = .34f;
        const float RunCameraFov = 56f;
        const float RunCameraPaceFov = 1.4f;
        const float RunCameraSurgeFov = 3.6f;
        const float RunCameraReferenceAspect = .45f;
        const float RunCameraZoomResponse = 9f;
        internal const float RunLaneLimit = 4.3f;

        public static ZSRGame Instance { get; private set; }
        public ZSRState State { get; private set; } = ZSRState.Menu;
        public bool IsRunning => State == ZSRState.Playing;
        public ZSRHero Hero { get; private set; }
        internal ZSRLevelPlan Plan { get; private set; } = new ZSRLevelPlan(1);
        public int Level => Plan.Level;
        public int UnlockedLevel { get; private set; } = 1;
        internal int ClearedLevel { get; private set; }
        internal int Payout { get; private set; }
        internal bool Replaying { get; private set; }
        internal int ReplayLevel
        {
            get
            {
                int candidate = Mathf.Min(ClearedLevel, Level - 1);
                if (candidate > 1 && new ZSRLevelPlan(candidate).IsBoss) candidate--;
                return candidate;
            }
        }
        internal ZSRStory.Beat StoryBeat { get; private set; }
        internal bool HasStoryBeat { get; private set; }
        internal int DialogueIndex { get; private set; }
        internal ZSRStory.Beat Briefing { get; private set; }
        public int SelectedHero { get; private set; }
        public WeaponType Weapon { get; private set; } = WeaponType.Rifle;
        internal float HudTouchFloor;
        public float RunSpeed => Plan.Speed * PaceScale;
        public float PavementSpeed => ZSRHeroGait.SurfaceSpeed(Plan.Speed) * PaceScale;
        internal float DepthRatio => ZSRDepthMap.Surface(Plan.Speed).Ratio;
        internal float PaceScale => pace.Scale * Run.speed;
        internal ZSRPace Pace => pace.Mode;
        internal float SurgeStrength => pace.Surge;
        internal float PaceRecharge => pace.Recharge;
        internal float RunPaceMultiplier => Plan.SpawnDepthScale;
        // The road, enemies, pickups and obstacles must advance by the same capped step.
        ZSRFrameClock frameClock;
        public float FrameStep => IsRunning ? frameClock.Step : 0f;
        // A slow world gives the player time to dodge. Keep camera, hips and feet on
        // the same real-time lateral step, without spending debt on a fresh input.
        internal float SteeringStep {get; private set;}
        public float LevelLength => Expedition.Duration(Run.route,Plan.Duration,Run.stage);
        public float Elapsed { get; private set; }
        public float Progress => Mathf.Clamp01(Elapsed / LevelLength);
        public int Coins { get; private set; }
        public int Earned { get; private set; }
        public int Eliminated { get; private set; }
        public int Magazine { get; private set; } = 30;
        public int Ammo { get; private set; } = 30;
        internal const int GateHealAmount = 45;
        internal const float RapidFireInterval = .62f;
        internal float DamageFlash { get; private set; }
        internal float DamageOffsetX { get; private set; }
        internal ZSRDamageKind LastDamageKind { get; private set; }
        internal static string DamageName(ZSRDamageKind kind) => kind switch
        {
            ZSRDamageKind.Bite => "УКУС",
            ZSRDamageKind.Claw => "УДАР ЗОМБИ",
            ZSRDamageKind.Acid => "КИСЛОТА",
            ZSRDamageKind.Collision => "СТОЛКНОВЕНИЕ",
            ZSRDamageKind.Collapse => "ОБВАЛ",
            ZSRDamageKind.Explosion or ZSRDamageKind.Aircraft => "ВЗРЫВ",
            _ => "УДАР БОССА"
        };
        public bool IsShielded => shieldTimer > 0;
        internal float BonusDuration(BonusKind kind) => BaseBonusDuration(kind) +
            (kind is BonusKind.DoubleDamage or BonusKind.RapidFire or BonusKind.Shield or BonusKind.Magnet
                ? Expedition.GateSeconds(IsRunning ? Run.gateRank : GateRank) : 0f);
        float BaseBonusDuration(BonusKind kind) => kind switch
        {
            BonusKind.DoubleDamage => 10f + Chapter,
            BonusKind.RapidFire => 11f,
            BonusKind.Shield => ShieldSeconds(ItemLevel(ItemType.Armor)),
            BonusKind.Magnet => 12f,
            BonusKind.Turret => DroneDuration(ItemLevel(ItemType.Drone)),
            _ => 0f
        };
        internal float BonusRemaining(BonusKind kind) => kind switch
        {
            BonusKind.Shield => shieldTimer,
            BonusKind.Magnet => magnetTimer,
            BonusKind.Turret => droneTimer,
            BonusKind.DoubleDamage => doubleTimer,
            BonusKind.RapidFire => rapidTimer,
            _ => 0f
        };
        internal const float MagnetRadius = 3.6f;
        public bool MagnetActive => magnetTimer > 0;
        public bool IsReloading => reloading;
        float reloadDuration;
        internal float ReloadProgress => reloading && reloadDuration>0 ? Mathf.Clamp01(1f - reloadTimer / reloadDuration) : 0f;
        // Read after actor updates and projectile resolution. A killed
        // spitter cancels a wind-up, but cannot recall a released shot.
        internal bool AcidThreat
        {
            get
            {
                float x = Hero.PositionX;
                if (combatEffects.SpitApproaching(x)) return true;
                foreach (var actor in enemies)
                    if (actor != null && actor.ChargingSpitAt(x) && actor.gameObject.activeInHierarchy) return true;
                return false;
            }
        }

        public string CurrentNotice => noticeTimer > 0 ? notice : "";
        internal ZSRNoticePriority CurrentNoticePriority => noticeTimer > 0f ? noticePriority : ZSRNoticePriority.Status;
        public int Grenades { get; private set; }
        public int Medkits { get; private set; }
        public int Drones { get; private set; }
        public float DroneSeconds => droneTimer;
        public bool BossAlive => boss != null && boss.Alive && boss.gameObject.activeInHierarchy;
        internal bool TryGetBossStrike(out ZSRBossStrike strike, out float seconds)
        {
            if (BossAlive) return boss.TryGetStrike(out strike, out seconds);
            strike = default;
            seconds = 0f;
            return false;
        }
        public float BossHealthFraction => BossAlive ? boss.HealthFraction : 0f;
        public string LevelTitle => Level <= LevelNames.Length ? LevelNames[Level - 1] :
            Plan.District.ToUpperInvariant();
        public int Chapter => Plan.Environment;
        public int StageInChapter => Plan.Position;
        public bool IsBossLevel => Run.Campaign && Plan.IsBoss;
        public int WeaponLevel => WeaponLevelFor(Weapon);
        public int UpgradeCost => WeaponUpgradeCost(Weapon);
        internal int WeaponLevelFor(WeaponType weapon) =>
            Mathf.Clamp(progressStore.GetInt("zsr40_weapon_level_" + (int)weapon, 1), 1, MaxUpgradeLevel);
        internal int ItemUpgradeCap(ItemType item) =>
            ZSRLevelPlan.UpgradeCap(UnlockedLevel, item == ItemType.Medkit);
        internal int WeaponUpgradeCost(WeaponType weapon) => ZSRLevelPlan.WeaponRankCost(WeaponLevelFor(weapon));

        public static readonly string[] LevelNames =
        {
            "ПОСЛЕДНИЙ РУБЕЖ", "ТЁМНЫЙ ПРОСПЕКТ", "ОГНЕННАЯ ТРАССА", "ПАНИКА В ЦЕНТРЕ", "МУТАНТ У ВОРОТ",
            "РАЗРУШЕННЫЙ МОСТ", "ПРОРЫВ К КВАРТАЛАМ", "НЕОНОВЫЙ РАЙОН", "ШТУРМ БАШНИ", "КАРАТЕЛЬ КАНАЛОВ",
            "ЭВАКУАЦИЯ", "ВОЕННЫЙ КОРИДОР", "ПОСЛЕДНИЙ КОНВОЙ", "ПЕПЕЛ И СИРЕНЫ", "ПОВЕЛИТЕЛЬ ОРДЫ"
        };

        readonly ZSRProgressStore progressStore = new();
        readonly ZSRRunPace pace = new();
        readonly ZSRStrideGesture gesture = new();
        enum RunPointer { None, Touch, Mouse }
        RunPointer pointerSource;
        int steeringTouchId;
        double steeringTouchStart, ignoreThroughStart = -1;
        bool waitForPointerRelease;

        static RunPointer ActivePointer => Touchscreen.current?.primaryTouch.press.isPressed == true ? RunPointer.Touch :
            Mouse.current?.leftButton.isPressed == true ? RunPointer.Mouse : RunPointer.None;

        void CancelGesture()
        {
            gesture.Reset();
            steeringTouchId = 0;
            if (Hero != null) Hero.Steer(0f);
            waitForPointerRelease = ActivePointer != RunPointer.None;
        }

        readonly List<ZSRZombie> enemies = new(EnemyLimit);
        const int EnemyLimit = 44;
        readonly List<(ZSRZombie actor, Vector3 position, float radius)> crowd = new(EnemyLimit);
        const int CrowdGroup = 4;
        readonly Vector2[] crowdDepth = new Vector2[(EnemyLimit + CrowdGroup - 1) / CrowdGroup];
        readonly Dictionary<ZombieType, Queue<ZSRZombie>> pools = new Dictionary<ZombieType, Queue<ZSRZombie>>();
        readonly ZSRRunPool<ZSRPickup> pickupPool = new(1, 18);
        readonly ZSRRunPool<ZSRBonusGate> gatePool = new(16, 2);
        readonly ZSRRunPool<ZSRObstacle> obstaclePool = new(ZSRLevelPlan.WagonSlot + 1, 2);
        List<ZSRObstacle> obstacles => obstaclePool.Active;
        readonly List<float> trafficDepths = new List<float>(8);
        readonly List<Vector2> trafficSpans = new List<Vector2>(8);
        readonly List<ZSRRoadChunk> road = new List<ZSRRoadChunk>();
        readonly List<ZSRGrenadeFlight> grenadesInFlight = new();
        GameObject worldRoot, streetRoot, distantDeck;
        ZSRSupportDrone drone;
        ZSRCombatEffects combatEffects;
        ZSRRunMusic music;
        ZSRRadio radio;
        readonly AudioClip[] weaponAudio = new AudioClip[4];
        const int WeaponReportCount = 3;
        readonly AudioClip[,] weaponVariations = new AudioClip[4, WeaponReportCount - 1];
        readonly int[] weaponReportCursor = new int[4];
        Camera camera3D;
        ZSRRunnerPresentation cameraTrack;
        Light chapterKey, chapterFill;
        ParticleSystem chapterAir;
        VolumeProfile postProfile;
        Material chapterAirMaterial;
        AudioSource audioSource;
        AudioClip droneAudio, coinAudio, hitAudio, boomAudio, winAudio, biteAudio, clawAudio, acidAudio, spitAudio;
        public string MusicLabel => music != null ? music.Label : "МУЗЫКА";
        public void CycleMusic() { if (music != null) music.Cycle(); }
        ZSRZombie boss;
        float shootTimer, reloadTimer, waveTimer, coinTimer, gateTimer, carTimer;
        float doubleTimer, rapidTimer, shieldTimer, magnetTimer, droneTimer, noticeTimer, droneShotTimer, hitRecovery;
        int runWeaponRank = 1;
        ZSRZombie gunTarget;
        int waveIndex, coinIndex, gateIndex, obstacleIndex;
        int preparedSlots;
        bool reloading, bossSpawned;
        string notice = "";
        ZSRNoticePriority noticePriority;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindFirstObjectByType<ZSRGame>() != null) return;
            new GameObject("ZSR 0.7 ART DIRECTION ROOT").AddComponent<ZSRGame>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            gameObject.AddComponent<ZSRRunFrame>().Bind(this);
            // URP's runtime debug shortcut creates an opaque [Debug Canvas]
            // over Game View. Normal play starts with both debug panels closed.
            DebugManager.instance.displayRuntimeUI = false;
            DebugManager.instance.displayPersistentRuntimeUI = false;
            DebugManager.instance.enableRuntimeUI = false;
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
#if UNITY_ANDROID
            Screen.orientation = ScreenOrientation.Portrait;
#endif
            LoadProgress();
            ApplyQuality();
            ZSRVisuals.Init();
            BuildScene();
            gameObject.AddComponent<ZSRInterface>();
            OpenAds();


            music = gameObject.AddComponent<ZSRRunMusic>();
            radio = gameObject.AddComponent<ZSRRadio>();
            for (int i = 0; i < weaponAudio.Length; i++)
            {
                weaponAudio[i] = Resources.Load<AudioClip>("Audio/" + ((WeaponType)i)) ?? Synth("gun", .12f, 130, 63, .32f);
                weaponVariations[i, 0] = Resources.Load<AudioClip>("Audio/" + ((WeaponType)i) + "_B");
                weaponVariations[i, 1] = Resources.Load<AudioClip>("Audio/" + ((WeaponType)i) + "_C");
            }
            biteAudio = Resources.Load<AudioClip>("Audio/Bite");
            clawAudio = Resources.Load<AudioClip>("Audio/Claw");
            acidAudio = Resources.Load<AudioClip>("Audio/AcidHit");
            spitAudio = Resources.Load<AudioClip>("Audio/Spit");
            droneAudio = Resources.Load<AudioClip>("Audio/Drone") ?? weaponAudio[0];
            coinAudio = Synth("coin", .13f, 620, 1050, .33f);
            hitAudio = Synth("hit", .16f, 100, 65, .36f);
            boomAudio = Resources.Load<AudioClip>("Audio/Blast") ?? Synth("boom", .35f, 90, 32, .45f);
            winAudio = Synth("win", .28f, 360, 770, .32f);
        }

        void LoadProgress()
        {
            Coins = Mathf.Clamp(progressStore.GetInt("zsr40_coins", 2200), 0, 999999999);
            (UnlockedLevel, ClearedLevel) = ZSRLevelPlan.RestoreProgress(
                progressStore.GetInt("zsr40_unlocked", 1), progressStore.GetInt("zsr40_story_cleared", -1));
            SelectLevel(ClearedLevel + 1);
            SelectedHero = Mathf.Clamp(progressStore.GetInt("zsr40_hero", 0), 0, 1);
            Weapon = (WeaponType)Mathf.Clamp(progressStore.GetInt("zsr40_weapon", 0), 0, 3);
            Weapon = ZSRWeaponProfile.RestoreSelection(Weapon, UnlockedLevel, WeaponOwned(Weapon));
        }

        public int WeaponUnlockLevel(WeaponType t) => ZSRWeaponProfile.For(t).UnlockLevel;

        public int WeaponPrice(WeaponType t) => ZSRWeaponProfile.For(t).Price;

        public bool WeaponLevelUnlocked(WeaponType t) => UnlockedLevel >= WeaponUnlockLevel(t);

        public bool WeaponOwned(WeaponType t)
            => WeaponPrice(t) == 0 || progressStore.GetInt("zsr40_weapon_owned_" + (int)t, 0) == 1;

        public int ItemLevel(ItemType item) =>
            Mathf.Clamp(progressStore.GetInt("zsr40_item_level_" + (int)item, 1), 1, MaximumItemRank(item));
        internal static int MaximumItemRank(ItemType item) =>
            item == ItemType.Medkit ? ZSRLevelPlan.MedicalRank : MaxUpgradeLevel;

        public int ItemUpgradeCost(ItemType item)
        {
            int level = ItemLevel(item);
            int baseCost = item == ItemType.Medkit ? 950 : item == ItemType.Grenade ? 1100 : item == ItemType.Drone ? 1350 : 1500;
            return ZSRLevelPlan.UpgradeCost(baseCost, level);
        }

        public int ItemStartCount(ItemType item) => ItemStartCount(item, ItemLevel(item));

        internal static int ItemStartCount(ItemType item, int level) => item switch
        {
            ItemType.Medkit => 1 + Mathf.Min(level, 5) / 2 + BeyondFive(level),
            ItemType.Grenade => 1 + Mathf.Min(level, 5) / 2 + BeyondFive(level) / 4,
            ItemType.Drone => (level >= 4 ? 2 : 1) + BeyondFive(level) / 7,
            _ => 0
        };

        static int BeyondFive(int level) => Mathf.Max(0, level - 5);
        internal static int MedkitHealth(int level) => 40 + Mathf.Min(5, level) * 18;
        internal static int GrenadeDamage(int level) => 105 + Mathf.Min(5, level) * 38 + BeyondFive(level) * 22;
        internal static float GrenadeRadius(int level) => 4.6f + Mathf.Min(5, level) * .42f + BeyondFive(level) * .09f;
        internal static float DroneDuration(int level) => 10f + Mathf.Min(5, level) * 2f + BeyondFive(level) * .63f;
        internal static int DroneDamage(int level) => 22 + Mathf.Min(5, level) * 12 + BeyondFive(level) * 6;
        internal static float ShieldSeconds(int level) => 8f + (Mathf.Min(5, level) - 1) * 1.5f + BeyondFive(level) * .24f;
        internal static float ArmorReduction(int level) => (Mathf.Min(5, level) - 1) * .06f + BeyondFive(level) * .012f;

        public string ThemeName => ZSRCampaignStyle.For(Chapter).Title.ToUpperInvariant();

        void BuildScene()
        {
            worldRoot = new GameObject("3D WORLD / generated geometry, level props, characters");
            worldRoot.transform.SetParent(transform, false);
            combatEffects = worldRoot.AddComponent<ZSRCombatEffects>();

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .0125f;
            RenderSettings.fogColor = new Color(.24f, .28f, .35f);
            // Tri-lighting adds shape to the imported character models at minimal mobile cost.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.28f, .37f, .57f);
            RenderSettings.ambientEquatorColor = new Color(.25f, .29f, .40f);
            RenderSettings.ambientGroundColor = new Color(.15f, .17f, .22f);
            RenderSettings.skybox = null;

            // A new Unity scene can already contain the template directional light.
            // An unsaved template must use the same light rig as ZSR_Main.
            var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(activeScene.path))
            {
                foreach (var sceneRoot in activeScene.GetRootGameObjects())
                {
                    if (sceneRoot.name == "Directional Light" &&
                        sceneRoot.TryGetComponent<Light>(out var templateSun) &&
                        templateSun.type == LightType.Directional)
                        templateSun.enabled = false;
                }
            }

            var sun = new GameObject("Warm sunset key light").AddComponent<Light>();
            sun.transform.SetParent(worldRoot.transform, false);
            sun.type = LightType.Directional;
            chapterKey = sun;
            RenderSettings.sun = sun;
            sun.intensity = 1.36f;
            sun.color = new Color(1f, .64f, .39f);
            sun.transform.rotation = Quaternion.Euler(29, -136, 0);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .66f;
            sun.shadowBias = .02f;
            sun.shadowNormalBias = .12f;

            var cool = new GameObject("Blue fill light").AddComponent<Light>();
            cool.transform.SetParent(worldRoot.transform, false);
            cool.type = LightType.Directional;
            chapterFill = cool;
            cool.intensity = 1.10f;
            cool.color = new Color(.70f, .79f, 1f);
            cool.shadows = LightShadows.None;
            cool.transform.rotation = Quaternion.Euler(31, 27, 0);

            camera3D = Camera.main;
            if (camera3D == null)
            {
                var cam = new GameObject("Main Camera");
                cam.tag = "MainCamera";
                camera3D = cam.AddComponent<Camera>();
            }
            // Ensure this is a Base Camera that actually draws the 3D world in URP.
            camera3D.enabled = true;
            camera3D.cullingMask = ~0;
            camera3D.targetTexture = null;
            var cameraData = camera3D.GetUniversalAdditionalCameraData();
            cameraData.renderType = CameraRenderType.Base;
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            camera3D.allowHDR = true;
            camera3D.nearClipPlane = .1f;
            camera3D.farClipPlane = 230f;
            camera3D.clearFlags = CameraClearFlags.SolidColor;
            camera3D.backgroundColor = new Color(.14f, .18f, .25f);
            FrameRunCamera(0f);
            if (camera3D.GetComponent<AudioListener>() == null) camera3D.gameObject.AddComponent<AudioListener>();
            combatEffects.BindCamera(camera3D);
            roadLight = ZSRRoadLight.Create(this, worldRoot.transform);
            combatEffects.ground = roadLight?.Steps;

            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0;
            audioSource.volume = .40f;
            AddCinematicPostFX();
            AddAmbientParticles();

            var heroObject = new GameObject("PLAYABLE MAX / EVA");
            heroObject.transform.SetParent(worldRoot.transform, false);
            Hero = heroObject.AddComponent<ZSRHero>();
            // ResetHero builds the selected model once the player starts a run.
            Hero.gameObject.SetActive(false);
            worldRoot.SetActive(false);
        }

        // Modest URP post-processing to keep performance reasonable on mid-range Android devices.
        // Gameplay remains functional if post-processing is disabled by the device quality setting.
        void AddCinematicPostFX()
        {
            var post=new GameObject("Cinematic URP bloom + grading");
            post.transform.SetParent(worldRoot.transform,false);
            var volume=post.AddComponent<Volume>();
            volume.isGlobal=true;
            volume.priority=8;
            var profile=ScriptableObject.CreateInstance<VolumeProfile>();
            postProfile = profile;
            var bloom=profile.Add<Bloom>(true);
            bloom.threshold.Override(1.2f);
            bloom.intensity.Override(.26f);
            bloom.scatter.Override(.62f);
            var grade=profile.Add<ColorAdjustments>(true);
            grade.contrast.Override(7f);
            grade.saturation.Override(-1f);
            grade.postExposure.Override(.18f);
            var vignette=profile.Add<Vignette>(true);
            vignette.intensity.Override(.12f);
            vignette.smoothness.Override(.48f);
            volume.sharedProfile=profile;
        }

        void AddAmbientParticles()
        {
            var shader = Resources.Load<Shader>("ProductionArt/ZSRCombatFX");
            var texture = Resources.Load<Texture2D>("ProductionArt/ParticleSoft");
            if (shader == null || !shader.isSupported || texture == null) return;
            var node = ZSRVisuals.Pivot("Chapter air particles", worldRoot.transform, new Vector3(0f, 3.65f, 27f));
            chapterAir = node.gameObject.AddComponent<ParticleSystem>();
            chapterAir.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = chapterAir.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = Application.isMobilePlatform ? 72 : 122;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var shape = chapterAir.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(17f, 6.6f, 52f);
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(.94f, .23f), new GradientAlphaKey(0f, 1f) });
            var overLife = chapterAir.colorOverLifetime;
            overLife.enabled = true;
            overLife.color = fade;
            chapterAirMaterial = new Material(shader) { name = "Soft chapter weather" };
            chapterAirMaterial.SetTexture("_BaseMap", texture);
            var renderer = node.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = chapterAirMaterial;
            renderer.receiveShadows = false;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        void ApplyChapterAtmosphere(ZSRCampaignStyle style)
        {
            SetRoadReflection(style, false);
            chapterKey.color = style.Key;
            chapterKey.intensity = style.KeyIntensity;
            chapterFill.color = style.Fill;
            RenderSettings.fogColor = style.Fog;
            RenderSettings.fogDensity = style.FogDensity;
            RenderSettings.ambientSkyColor = Color.Lerp(new Color(.28f, .37f, .57f), style.Fog, .35f);
            RenderSettings.ambientEquatorColor = Color.Lerp(new Color(.25f, .29f, .40f), style.Fog, .36f);
            camera3D.backgroundColor = Color.Lerp(style.Fog, Color.black, .20f);
            if (chapterAir == null) return;

            chapterAir.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = chapterAir.main;
            main.startLifetime = Chapter == 1 ? new ParticleSystem.MinMaxCurve(2.5f, 4.2f) : new ParticleSystem.MinMaxCurve(3.8f, 5.3f);
            main.startSpeed = Chapter == 1 ? new ParticleSystem.MinMaxCurve(.28f, .79f) : new ParticleSystem.MinMaxCurve(.14f, .42f);
            main.gravityModifier = Chapter == 1 ? -.033f : .012f;
            main.startSize = Chapter == 2 ? new ParticleSystem.MinMaxCurve(.07f, .17f) : new ParticleSystem.MinMaxCurve(.034f, .083f);
            Color mist = Color.Lerp(style.Fog, Color.white, .40f);
            mist.a = Chapter == 2 ? .22f : .33f;
            Color ember = style.Accent;
            ember.a = Chapter == 1 ? .82f : .49f;
            main.startColor = new ParticleSystem.MinMaxGradient(mist, ember);
            var emission = chapterAir.emission;
            bool rain = Chapter == 0 && Plan.Sector % 2 == 0;
            var wind = chapterAir.velocityOverLifetime;
            wind.enabled = true;
            wind.space = ParticleSystemSimulationSpace.Local;
            wind.x = rain ? -.82f : Chapter==1 ? .57f : -.22f;
            wind.y = rain ? -6.4f : 0f;
            wind.z = rain ? -2.6f : -.46f;
            var particles = chapterAir.GetComponent<ParticleSystemRenderer>();
            particles.renderMode = rain ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            particles.velocityScale = rain ? .037f : 0f;
            particles.lengthScale = 1f;
            if (rain)
            {
                main.startLifetime = 1.12f;
                main.startSize = .032f;
                main.startColor = new Color(.62f,.78f,.98f,.54f);
            }
            emission.rateOverTime = (rain ? 96f : Chapter == 1 ? 17f : 11f) *
                (Application.targetFrameRate==30 ? .46f : Application.isMobilePlatform ? .74f : 1f);
            chapterAir.Play();
        }

        void OnDestroy()
        {
            CloseAds();
            breach?.Dispose();
            if (chapterAirMaterial != null) Destroy(chapterAirMaterial);
            if (postProfile != null) Destroy(postProfile);
        }

        ZSRParallaxCity parallaxCity;
        (int chapter, int district, bool boss) streetLayout;

        void RebuildRoad()
        {
            var style = ZSRCampaignStyle.For(Chapter);
            var layout = (Chapter, Plan.Sector, Plan.IsBoss);
            if (streetRoot != null && streetLayout == layout)
            {
                foreach (var chunk in road) chunk.ResetLayout();
                parallaxCity.ResetLayout();
                ApplyChapterAtmosphere(style);
                return;
            }

            if (streetRoot != null)
            {
                // Deferred destruction must not leave the old street in this frame.
                streetRoot.SetActive(false);
                Destroy(streetRoot);
                road.Clear();
            }
            if (distantDeck == null) distantDeck = ZSRTrackArt.BuildDistantDeck(worldRoot.transform);
            streetRoot = new GameObject("District street and skyline");
            streetRoot.transform.SetParent(worldRoot.transform, false);
            var skyline = ZSRVisuals.CityPanorama(streetRoot.transform, Chapter);
            parallaxCity = ZSRParallaxCity.Create(streetRoot.transform, Chapter, skyline, style.Fog, Plan.Sector);
            for (int i = 0; i < 4; i++)
            {
                var o = new GameObject("Infinite ruined highway segment " + i);
                o.transform.SetParent(streetRoot.transform, false);
                var r = o.AddComponent<ZSRRoadChunk>();
                r.Build(i, Level);
                road.Add(r);
            }
            streetLayout = layout;
            ApplyChapterAtmosphere(style);
        }

        public void StartLevel(int requested = 0)
        {
            if (requested < 0 || requested > UnlockedLevel) return;
            Weapon = ZSRWeaponProfile.RestoreSelection(Weapon, UnlockedLevel, WeaponOwned(Weapon));
            SaveSightings(true);
            if (requested != 0) SelectLevel(requested);
            PrepareExpedition();
            Ads.Start();
            AdError=false;

            Replaying = Level <= ClearedLevel;
            HasStoryBeat = ZSRStory.TryGet(Level, out var beat);
            HasStoryBeat &= Run.Campaign;
            StoryBeat = beat;
            bool hasBriefing = ZSRStory.TryBriefing(Level, out var briefing);
            hasBriefing &= Run.Campaign;
            Briefing = briefing;
            DialogueIndex = 0;
            ClearRun();
            worldRoot.SetActive(true);
            RebuildRoad();
            Hero.gameObject.SetActive(true);
            Hero.ResetHero(SelectedHero, Weapon);
            Hero.Fortify(Run.rooms[1]);
            BeginField();

            pace.Reset();
            CancelGesture();
            State = hasBriefing ? ZSRState.Briefing : ZSRState.Playing;
            if (hasBriefing && chapterAir != null) chapterAir.Pause();
            Elapsed = 0;
            Earned = Payout = 0;
            waveIndex = coinIndex = gateIndex = obstacleIndex = 0;
            preparedSlots = 0;
            Eliminated = 0;
            Grenades = ItemStartCount(ItemType.Grenade);
            Medkits = ItemStartCount(ItemType.Medkit)+Run.rooms[4];
            Drones = ItemStartCount(ItemType.Drone);
            // Arsenal changes are applied when entering a run. No formatted
            // PlayerPrefs key or storage lookup in the per-shot path.
            runWeaponRank = WeaponLevel;
            Magazine = ZSRWeaponProfile.For(Weapon).Magazine;
            Magazine=Expedition.Magazine(Magazine,Run.mods);
            Ammo = Magazine;
            shootTimer = .3f;
            reloadTimer = 0;
            waveTimer = .8f;
            coinTimer = 1.7f;
            gateTimer = 8.5f;
            carTimer = 9f;
            doubleTimer = rapidTimer = 0;
            shieldTimer = hitRecovery = DamageFlash = 0;
            noticeTimer = 0f;
            magnetTimer = 0;
            droneTimer = 0;
            reloading = false;
            bossSpawned = false;
            boss = null;
            Notify(Goal, 2.5f);
            FrameRunCamera(0f);
        }

        internal void SkipReplayDialogue()
        {
            if (State != ZSRState.Briefing || !Replaying || Level == 990 || DialogueIndex != 0) return;
            DialogueIndex = 1;
            AdvanceDialogue();
        }

        public void AdvanceDialogue()
        {
            if (State != ZSRState.Briefing) return;
            if (DialogueIndex == 0) { DialogueIndex = 1; return; }
            CancelGesture();
            State = ZSRState.Playing;
            if (chapterAir != null) chapterAir.Play();
            Notify(Goal, 2.5f);
        }

        void ClearRun()
        {
            EndField();
            roadLight?.ResetRun();
            frameClock = default;
            while (enemies.Count > 0) RecycleZombie(enemies[enemies.Count - 1]);
            boss = null;
            while (pickupPool.Active.Count > 0) RecyclePickup(pickupPool.Active[pickupPool.Active.Count - 1]);
            while (gatePool.Active.Count > 0) RecycleGate(gatePool.Active[gatePool.Active.Count - 1]);
            while (obstacles.Count > 0) RecycleObstacle(obstacles[obstacles.Count - 1]);
            ClearCombat();
        }

        void ClearCombat()
        {
            if (drone != null) { drone.gameObject.SetActive(false); Destroy(drone.gameObject); drone = null; }
            droneTimer = 0f;
            foreach (var grenade in grenadesInFlight) grenade.Discard();
            grenadesInFlight.Clear();
            combatEffects.Clear();
        }

        void Update()
        {
            PollAds();
            if(Ads.Busy)return;
            if(RescuePending && Keyboard.current?.escapeKey.wasPressedThisFrame==true)
            { DeclineRescue();return; }
            if (!IsRunning) frameClock = default;
            if ((State == ZSRState.Playing || State == ZSRState.Paused) &&
                Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                TogglePause();
                return;
            }
            if (State != ZSRState.Playing) return;
            // Contact damage can occur after the preceding game Update.
            // Finish before an input callback or an automatic shot can revive
            // or act with an already defeated survivor.
            if (Hero.Health <= 0) { Finish(false); return; }
            float dilation = Run.Slow(SelectedHero);
            float dt = frameClock.Advance(Time.deltaTime * dilation);
            SteeringStep = Mathf.Min(.05f, Mathf.Min(dt/dilation,Time.deltaTime));
            HandleInput(dt);
            if (!IsRunning || dt <= 0f) return;
            pace.Advance(dt);
            // Resolve haste and parasitic slow once before sampling the pavement.
            // Road, projectiles, contacts and gait must travel the same frame.
            Run.Tick(dt, PaceScale, Hero.PositionX - Hero.PreviousX, dt / dilation);
            Elapsed += dt;
            combatEffects.Tick(dt, PavementSpeed, Hero.ItemOrigin);

            foreach (var chunk in road) chunk.Tick(dt * PavementSpeed);
            combatEffects.SetClock(dt, Time.deltaTime);
            roadLight?.Steps.Advance(dt, dt * PavementSpeed);
            // All contact sources see the same recovery window, including
            // the pursuing horde. Never age a new hit twice on its first frame.
            TickBonuses(dt);
            hitRecovery = Mathf.Max(0, hitRecovery - dt);
            DamageFlash = Mathf.Max(0f, DamageFlash - dt);
            noticeTimer = Mathf.Max(0, noticeTimer - dt);
            TickAcid(dt);
            if (Hero.Health <= 0) return;
            UpdateField(dt);
            if (Hero.Health <= 0) return;

            waveTimer -= dt; coinTimer -= dt; gateTimer -= dt; carTimer -= dt;

            if (coinTimer <= 0) { SpawnCoins(); coinTimer += 2.4f + Plan.Roll(6, coinIndex) * 1.9f; }
            if (gateTimer <= 0 && Elapsed < LevelLength - 13f)
            {
                SpawnGates();
                gateTimer += GateInterval(gateIndex, Chapter);
            }
            if (carTimer <= 0 && Elapsed < LevelLength - 10f) { SpawnObstacle(); carTimer += Plan.HazardDelay(obstacleIndex); }
            if (Elapsed < LevelLength - (IsBossLevel ? 18f : 5f))
            {
                if (waveTimer <= 0)
                {
                    SpawnWave();
                    waveTimer += Plan.WaveDelay(Elapsed)*WaveScale();
                }
                else if (waveTimer <= .55f && dt <= 1f / 24f)
                    PrepareWaveSlot();
            }

            if (IsBossLevel && Elapsed > LevelLength - 18f && !bossSpawned)
            {
                SpawnEnemy(ZombieType.Boss, Plan.Level > 15 ? (Plan.Roll(13, 0) - .5f) * 2f : 0f, 43);
                bossSpawned = BossAlive;
                if (bossSpawned && Level >= 10)
                {
                    SpawnEnemy(ZombieType.Brute, -2.7f, 37f);
                    SpawnEnemy(ZombieType.Brute, 2.7f, 39.2f);
                }
                if (bossSpawned) NotifyThreat(Expedition.BossNames[Run.BossKind(Level)].ToUpperInvariant() + " НА ПОДХОДЕ", 2.6f);
            }

            PrepareCrowdSteering();
            var trackedTarget = FindTarget(Hero.PositionX, .6f, gun: true);
            if (trackedTarget != null) Hero.TrackAim(trackedTarget.AimPoint);
            TickWeapon(trackedTarget, dt);

            UpdateDrone(dt);

        }

        void CompleteRunFrame()
        {
            // Actors and projectiles must finish this frame before its result is
            // saved. A final contact takes priority over reaching the finish.
            if (Hero.Health <= 0) { Finish(false); return; }
            if (HuntComplete()) { Finish(true); return; }
            if (Elapsed >= LevelLength)
            {
                if (IsBossLevel && (!bossSpawned || BossAlive))
                {
                    Notify("УНИЧТОЖЬ БОССА!", 1f);
                    if (Elapsed >= LevelLength + Plan.BossOvertime) Finish(false);
                }
                else Finish(ModeClear());
            }
        }

        internal void LateRunFrame()
        {
            if (music != null) music.Mix(State, Time.unscaledDeltaTime, radio != null && radio.Speaking);
            if (IsRunning && FrameStep > 0f)
            {
                // World contacts and the final hand pose have now been sampled.
                // Advance each grenade once against current scene positions.
                CompleteFieldFrame(FrameStep);
                UpdateGrenades(FrameStep);
                combatEffects.TickSpits(FrameStep, PavementSpeed);
                // Both runner presentation and any gates collected this frame are final.
                combatEffects.UpdateShield(FrameStep, shieldTimer, Hero.VisualFeet);
                CompleteRunFrame();
                if (!IsRunning) return;
                FrameRunCamera(Hero.PositionX, SteeringStep);
            }
        }

        void FrameRunCamera(float heroX, float renderStep = 0f)
        {
            float aspect = Mathf.Max(.1f, camera3D.aspect);
            float baseFov = RunCameraFov + (pace.Scale > 1f
                ? RunCameraSurgeFov * SurgeStrength
                : (pace.Scale - 1f) * RunCameraPaceFov);
            float targetFov = aspect >= RunCameraReferenceAspect ? baseFov :
                2f * Mathf.Atan(Mathf.Tan(baseFov * Mathf.Deg2Rad * .5f) * (RunCameraReferenceAspect / aspect)) * Mathf.Rad2Deg;
            float targetX = heroX * RunCameraFollow;
            if (renderStep > 0f)
            {
                float step = Mathf.Min(renderStep, .05f);
                float previousX = cameraTrack.X;
                // Hits and explosions already have directional HUD, sound and
                // character feedback. Keep the horizon independent of combat.
                cameraTrack.Advance(targetX, step, camera: true);
                float currentFov = camera3D.fieldOfView;
                // A native degrees/radians round trip may leave a few ULPs.
                float fovError = Mathf.Abs(currentFov - targetFov);
                if (fovError > .00001f)
                    camera3D.fieldOfView = fovError < .0001f ? targetFov :
                        Mathf.Lerp(currentFov, targetFov, 1f - Mathf.Exp(-RunCameraZoomResponse * step));
                // Zoom can still change on a straight run. Leave the pose alone.
                if (previousX == cameraTrack.X) return;
            }
            else
            {
                cameraTrack.Reset(targetX);
                camera3D.fieldOfView = targetFov;
            }
            var position = new Vector3(cameraTrack.X, RunCameraHeight, RunCameraDepth);
            var focus = new Vector3(cameraTrack.X * (RunCameraLead / RunCameraFollow),
                RunCameraLookHeight, RunCameraLookDepth);
            camera3D.transform.SetPositionAndRotation(position,
                Quaternion.LookRotation(focus - position));
        }

        void HandleInput(float dt)
        {
            float lateral = 0f;
            bool keyboardSteering = false;
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                bool left = keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed;
                bool right = keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed;
                keyboardSteering = left || right;
                lateral = (right ? 1f : 0f) - (left ? 1f : 0f);
                bool surge = keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame;
                bool walk = keyboard.sKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame;
                if (surge != walk) RequestPace(surge ? ZSRPace.Surge : ZSRPace.Walk);
                if (keyboard.spaceKey.wasPressedThisFrame && Equipped(1)) ThrowGrenade();
                if (keyboard.hKey.wasPressedThisFrame && Equipped(0)) UseMedkit();
            }

            RunPointer source = ActivePointer;
            if (source == RunPointer.None) waitForPointerRelease = false;
            if (source != RunPointer.Touch) ignoreThroughStart = -1;
            if (source != pointerSource)
            {
                gesture.Reset();
                steeringTouchId = 0;
                pointerSource = source;
            }
            if (!waitForPointerRelease)
            {
                float width = Mathf.Max(1f, Screen.width);
                bool InField(float y) => y > (HudTouchFloor > 0 ? HudTouchFloor : Screen.height * .22f) && y < Screen.height * .80f;
                Vector2 point = Vector2.zero;
                bool held = false;
                if (source == RunPointer.Touch)
                {
                    // The synthetic primary touch can remain pressed after its
                    // finger lifts while another finger holds an item button.
                    var touches = Touchscreen.current.touches;
                    double latestStart = ignoreThroughStart;
                    for (int i = 0; i < touches.Count; i++)
                    {
                        var finger = touches[i];
                        if (!finger.press.isPressed) continue;
                        int id = finger.touchId.ReadValue();
                        double began = finger.startTime.ReadValue();
                        latestStart = System.Math.Max(latestStart, began);
                        if (steeringTouchId != 0)
                        {
                            if (id != steeringTouchId || began != steeringTouchStart) continue;
                        }
                        else
                        {
                            if (began <= ignoreThroughStart) continue;
                            var start = finger.startPosition.ReadValue();
                            if (!InField(start.y)) continue;
                            steeringTouchId = id;
                            steeringTouchStart = began;
                            gesture.Read(true, true, start / width);
                        }
                        point = finger.position.ReadValue();
                        held = true;
                        break;
                    }
                    if (!held && steeringTouchId != 0)
                    {
                        // Ignore fingers that were already down, but accept a
                        // fresh drag even while another finger holds an item.
                        steeringTouchId = 0;
                        ignoreThroughStart = latestStart;
                    }
                }
                else if (source == RunPointer.Mouse)
                {
                    point = Mouse.current.position.ReadValue();
                    held = true;
                }
                var input = gesture.Read(held, InField(point.y), point / width);
                if (!keyboardSteering && input.lateral != 0f) lateral = input.lateral;
                RequestPace(input.request);
            }
            Hero.Steer(lateral);
        }

        void RequestPace(ZSRPace request)
        {
            pace.TryChange(request);
        }

        ZSRZombie FindTarget() => FindTarget(Hero.PositionX, .6f);

        // Compute pair forces before any zombie moves this frame. Iterating
        // each unordered pair once avoids a bias from actor execution order.
        void PrepareCrowdSteering()
        {
            crowd.Clear();
            foreach (var enemy in enemies)
            {
                if (enemy == null) continue;
                enemy.CrowdSteering = 0f;
                if (!enemy.Alive || !enemy.gameObject.activeInHierarchy) continue;
                var position = enemy.transform.position;
                float radius = enemy.CrowdRadius;
                // Consecutive spawns tend to belong to one wave. Bound small
                // groups without sorting so exact overlaps keep their order.
                int group = crowd.Count / CrowdGroup;
                var range = new Vector2(position.z - radius, position.z + radius);
                if (crowd.Count % CrowdGroup != 0)
                {
                    range.x = Mathf.Min(range.x, crowdDepth[group].x);
                    range.y = Mathf.Max(range.y, crowdDepth[group].y);
                }
                crowdDepth[group] = range;
                crowd.Add((enemy, position, radius));
            }
            for (int i = 0; i < crowd.Count; i++)
            {
                var first = crowd[i];
                // Allow a millimetre for rounding at the edge of contact.
                float reach = first.radius + ZSRInfectedMotion.CrowdDepthMargin + .001f;
                for (int j = i + 1; j < crowd.Count; j++)
                {
                    if (j % CrowdGroup == 0)
                    {
                        var range = crowdDepth[j / CrowdGroup];
                        if (first.position.z + reach < range.x || first.position.z - reach > range.y)
                        {
                            j += CrowdGroup - 1;
                            continue;
                        }
                    }
                    var second = crowd[j];
                    Vector3 delta = first.position - second.position;
                    float steering = ZSRInfectedMotion.CrowdPush(delta.x, delta.z, first.radius + second.radius);
                    if (steering == 0f) continue;
                    if (first.actor.Kind != ZombieType.Boss) first.actor.CrowdSteering += steering;
                    if (second.actor.Kind != ZombieType.Boss) second.actor.CrowdSteering -= steering;
                }
            }
            crowd.Clear();
        }

        ZSRZombie FindTarget(float lateralCenter, float minDepth, ZSRSupportDrone turret = null, bool gun = false)
        {
            ZSRZombie best = null, behindCover = null;
            float score = float.MaxValue, coveredScore = float.MaxValue;
            bool droneTarget = turret != null;
            bool testCover = (gun || droneTarget) && obstacles.Count > 0;
            Vector3 muzzle = testCover ? (droneTarget ? turret.Muzzle : Hero.Muzzle) : default;
            foreach (var z in enemies)
            {
                if (z == null || !z.Alive || z.DistanceZ > 52 || !z.gameObject.activeInHierarchy) continue;
                var aim = droneTarget ? z.AimPoint : default;
                if ((droneTarget ? aim.z : z.DistanceZ) < minDepth) continue;
                float dist = Mathf.Abs((droneTarget ? aim.x : z.X) - lateralCenter);
                // Last magazine conserves rounds for threats near the runner's path.
                if (gun && Run.Limited && (z.DistanceZ > 13.5f || dist > 1.65f)) continue;
                if (dist > 7.3f || (droneTarget && !turret.CanReach(aim))) continue;
                // Hold a near tie through a lateral step, but always let a clear
                // shot beat a blocked one. Grenade and drone targeting stay independent.
                float candidate = z.DistanceZ + dist * .5f - (gun && z == gunTarget ? .38f : 0f);
                if (candidate >= score) continue;
                if (testCover && TryShotBlock(muzzle, z.ShotSurface(muzzle), out _))
                {
                    if (candidate < coveredScore) { coveredScore = candidate; behindCover = z; }
                    continue;
                }
                score = candidate;
                best = z;
            }
            if (gun) gunTarget = best == null && !Run.Limited ? behindCover : best;
            return gun ? gunTarget : best;
        }

        AudioClip NextWeaponReport(WeaponType weapon)
        {
            int index = (int)weapon;
            int take = weaponReportCursor[index];
            weaponReportCursor[index] = (take + 1) % WeaponReportCount;
            return take == 0 ? weaponAudio[index] : weaponVariations[index, take - 1] ?? weaponAudio[index];
        }

        void TickWeapon(ZSRZombie target, float dt)
        {
            // Accumulated float subtraction can leave a few microseconds
            // on an exact frame boundary (e.g. 3.1 s at 20 Hz).
            const float clockTolerance = .00001f;
            // Complete the previous interval before firing. A reload started
            // by this frame's last round must get its full duration.
            if (reloading)
            {
                reloadTimer -= dt;
                if (reloadTimer > clockTolerance) return;
                reloading = false;
                Ammo = Magazine;
                shootTimer = reloadTimer;
                reloadTimer = 0f;
            }
            else if (shootTimer > 0f) shootTimer -= dt;

            // Tracking already runs each frame. Keep an idle weapon ready
            // without polling delays or a backlog of shots during item use.
            if (shootTimer > clockTolerance) return;
            if (Ammo<=0 || target == null || Hero.IsUsingItem) { shootTimer = 0f; return; }
            Shoot(target);
            // At 20 Hz the fastest boosted gun can cross two shot instants.
            // Account for both rounds but present a single flash and sound.
            if (shootTimer <= clockTolerance && !reloading && Ammo > 0 && target.Alive && Hero.Health > 0)
                Shoot(target, false);
        }

        void Shoot(ZSRZombie target, bool present = true)
        {
            var profile = ZSRWeaponProfile.For(Weapon);
            float rate = profile.ShotInterval(SelectedHero);
            if (rapidTimer > 0f) rate *= RapidFireInterval;
            // Carry the fraction of the frame after the scheduled shot without
            // building a backlog during reloads, item use, or a pause.
            shootTimer = Mathf.Max(-FrameStep, shootTimer) + rate;
            Vector3 aim = target.AimPoint;
            if (present) Hero.Fire(aim);
            Vector3 muzzle = Hero.Muzzle;
            // Recorded reports retain their attack; the fast rotary gun needs more overlap headroom.
            if (present) audioSource.PlayOneShot(NextWeaponReport(Weapon), Run.Has(2) ? .21f-.03f*Expedition.Tier(Run.mods,2) : Weapon switch
            {
                WeaponType.Pistol => .58f, WeaponType.Rifle => .50f,
                WeaponType.Shotgun => .70f, _ => .26f
            });
            if (present) combatEffects.Discharge(muzzle,aim,Weapon==WeaponType.Shotgun,Run.Has(2));
            if(!FreeAmmo)Ammo--;
            int damage = profile.Damage(runWeaponRank) * (doubleTimer > 0f ? 2 : 1);
            damage=ModifiedDamage(target,damage);
            var hit = target.ShotSurface(muzzle);
            bool blocked = TryShotBlock(muzzle, hit, out var end);
            if (blocked)
            {
                if (present) SpawnImpact(end, true, end - muzzle);
            }
            else { target.TakeHit(damage, muzzle, end); HitEffects(target,end,damage); }
            var tracerColor = Run.Active(Power.Fire)?Color.red:Run.Active(Power.Ice)?Color.cyan:profile.Tracer;
            if (present) combatEffects.Streak(muzzle, end, tracerColor, profile.TracerWidth, Hero.MuzzleAnchor);
            if (Weapon == WeaponType.Shotgun)
            {
                Vector3 ray = (aim - muzzle).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, ray).normalized;
                if (right.sqrMagnitude < .001f) right = Vector3.right;
                Vector3 up = Vector3.Cross(ray, right).normalized;
                // Show the nearest actual impact on each side of the aim ray.
                // Only an empty side needs a separate cover-clipped tracer.
                Vector3 rightEnd = default, leftEnd = default;
                float rightRange = float.PositiveInfinity, leftRange = float.PositiveInfinity;
                foreach (var z in enemies)
                {
                    if (z == null || z == target || !z.Alive || !z.gameObject.activeInHierarchy ||
                        !InShotgunSpread(muzzle, aim, z.AimPoint, DepthRatio)) continue;
                    Vector3 pelletHit = z.ShotSurface(muzzle);
                    if (TryShotBlock(muzzle, pelletHit, out _)) continue;
                    z.TakeHit(damage / 3, muzzle, pelletHit);
                    Vector3 offset = pelletHit - muzzle;
                    float range = offset.sqrMagnitude;
                    if (Vector3.Dot(offset, right) >= 0f)
                    {
                        if (range < rightRange) { rightRange = range; rightEnd = pelletHit; }
                    }
                    else if (range < leftRange) { leftRange = range; leftEnd = pelletHit; }
                }
                if (float.IsPositiveInfinity(rightRange))
                    TryShotBlock(muzzle, aim + right * .58f + up * .16f + ray * (.22f * DepthRatio), out rightEnd);
                if (float.IsPositiveInfinity(leftRange))
                    TryShotBlock(muzzle, aim - right * .49f - up * .19f - ray * (.16f * DepthRatio), out leftEnd);
                combatEffects.Streak(muzzle, rightEnd, tracerColor, .006f, Hero.MuzzleAnchor);
                combatEffects.Streak(muzzle, leftEnd, tracerColor, .006f, Hero.MuzzleAnchor);
            }
            if (Ammo <= 0 && !Run.Limited)
            {
                reloading = true;
                reloadDuration = reloadTimer = profile.Reload * ReloadScale;
                Hero.Reload(reloadTimer);
            }
        }

        bool TryShotBlock(Vector3 from, Vector3 to, out Vector3 end)
        {
            float first = 1f;
            bool blocked = false;
            foreach (var obstacle in obstacles)
            {
                if (obstacle == null || !obstacle.gameObject.activeInHierarchy ||
                    !obstacle.TraceShot(from, to, out float fraction) || fraction >= first) continue;
                first = fraction;
                blocked = true;
            }
            end = Vector3.LerpUnclamped(from, to, first);
            return blocked;
        }

        internal static bool InShotgunSpread(Vector3 muzzle, Vector3 aim, Vector3 point, float depthRatio)
        {
            Vector3 ray = aim - muzzle;
            if (ray.sqrMagnitude < .000001f) return false;
            ray.Normalize();
            if (Vector3.Dot(point - muzzle, ray) <= 0f) return false;
            Vector3 delta = point - aim;
            float along = Vector3.Dot(delta, ray);
            Vector3 across = delta - ray * along;
            return Mathf.Abs(along) < 2.5f * Mathf.Max(.001f, depthRatio) && across.sqrMagnitude < 1.7f * 1.7f;
        }

        ZSRZombie CreateInfected(ZombieType type)
        {
            var go = new GameObject("ZOMBIE");
            go.transform.SetParent(worldRoot.transform, false);
            var enemy = go.AddComponent<ZSRZombie>();
            enemy.Construct(type);
            return enemy;
        }

        Queue<ZSRZombie> InactiveInfected(ZombieType type)
        {
            if (!pools.TryGetValue(type, out var queue))
                pools[type] = queue = new Queue<ZSRZombie>(type == ZombieType.Boss ? 1 : 12);
            return queue;
        }

        // An empty pool used to build up to six rigs on the same frame.
        // Prepare at most one missing actor per frame. Never delay a wave,
        // advance its index early, or put an idle actor in the target list.
        void PrepareWaveSlot()
        {
            if (preparedSlots >= Plan.WaveSize(waveIndex + Run.WaveOffset) ||
                enemies.Count + preparedSlots >= EnemyLimit - (IsBossLevel && !bossSpawned ? 1 : 0)) return;
            int slot = preparedSlots++;
            var kind = WaveKind(waveIndex, slot);
            var queue = InactiveInfected(kind);
            int needed = 1;
            for (int i = 0; i < slot; ++i)
                if (WaveKind(waveIndex, i) == kind) needed++;
            if (queue.Count >= needed) return;
            var actor = CreateInfected(kind);
            actor.gameObject.SetActive(false);
            queue.Enqueue(actor);
        }

        void SpawnWave()
        {
            preparedSlots = 0;
            int wave = waveIndex++;
            int count = Plan.WaveSize(wave + Run.WaveOffset);
            for (int i = 0; i < count; i++)
            {
                var unit = Plan.WaveUnit(wave + Run.WaveOffset, i, Run.Campaign);
                var strain=VariantFor(wave,i);
                if(strain==Strain.Normal)SpawnEnemy(unit.kind, unit.x, unit.z);
                else SpawnVariant(strain,unit.x,unit.z);
            }
        }

        void SpawnEnemy(ZombieType type, float x, float z, Strain strain = Strain.Normal)
        {
            bool waitingForBoss = (IsBossLevel && !bossSpawned) ||
                (Run.route == Route.Hunt && Run.bosses < 3 && !BossAlive);
            int limit = waitingForBoss && type != ZombieType.Boss ? EnemyLimit - 1 : EnemyLimit;
            if (enemies.Count >= limit) return;
            var queue = InactiveInfected(type);
            var enemy = queue.Count > 0 ? queue.Dequeue() : CreateInfected(type);
            enemy.Activate(x, z, Plan);
            enemy.Mutate(strain);
            enemies.Add(enemy);
            Run.Discover((int)type, strain, Level);
            if (type == ZombieType.Boss) boss = enemy;
        }

        void SpawnCoins()
        {
            float x = (Plan.Roll(7, coinIndex++) - .5f) * 6.6f;
            int amount = 5 + (StageInChapter >= 3 ? 1 : 0);
            for (int i = 0; i < amount; i++)
            {
                var pickup = pickupPool.Rent(0, worldRoot.transform, "Gold coin");
                pickup.Build(x, (36 + i * 2.4f) * RunPaceMultiplier, Plan.PickupValue);
                pickup.gameObject.SetActive(true);
            }
        }

        void SpawnGates()
        {
            int sequence = gateIndex++;
            float nextInterval=GateInterval(gateIndex,Chapter);
            bool canStartLink=nextInterval<ExpeditionRun.LinkSeconds && Elapsed+nextInterval<LevelLength-13f;
            var (first, second) = GateChoices(Level, sequence, Hero.Health, Hero.MaxHealth,
                shieldTimer > 0f, droneTimer > 0f, doubleTimer, rapidTimer, magnetTimer);
            if(Level>=3 && sequence%2==1 && (sequence%4==1 || !Run.Campaign))
            {
                int index=Run.ChoosePower((Level-3+sequence/2)%10, Hero.Health);
                if(index>=0)second=(BonusKind)(6+index);
            }
            float depth = AvailableTrafficDepth(Plan.GateDepth(ZSRRunPace.SurgeScale));
            var a = gatePool.Rent((int)first, worldRoot.transform, "Bonus gate");
            var b = gatePool.Rent((int)second, worldRoot.transform, "Bonus gate");
            a.Sister = b;
            b.Sister = a;
            a.Build(first, -2.5f, depth, canStartLink);
            b.Build(second, 2.5f, depth, canStartLink);
            a.gameObject.SetActive(true);
            b.gameObject.SetActive(true);
            Run.Offer(first, second);
            string offer = second == BonusKind.Triple ? "×3 ЗА 15 HP" : ZSRVeilGateView.Appearance(second).label;
            Notify("← " + ZSRVeilGateView.Appearance(first).label + "    •    " + offer + " →", 2f);
        }

        void SpawnObstacle()
        {
            int sequence = obstacleIndex++;
            float side = Plan.Roll(10, sequence) < .5f ? -1f : 1f;
            float desiredDepth = Plan.HazardDepth(ZSRRunPace.SurgeScale);
            bool split = Plan.SplitHazard(sequence);
            var first = RentObstacle(side * 2.9f, desiredDepth, Plan.ObstacleSlot(sequence));
            var second = split ? RentObstacle(-side * 2.9f, desiredDepth, Plan.ObstacleSlot(sequence + 900)) : null;
            float depth = AvailableTrafficDepth(desiredDepth, first, second);
            first.MoveToCourseDepth(depth);
            first.gameObject.SetActive(true);
            if (second != null)
            {
                second.MoveToCourseDepth(depth);
                second.gameObject.SetActive(true);
            }
        }

        ZSRObstacle RentObstacle(float x, float depth, int slot)
        {
            var view = obstaclePool.Rent(slot, worldRoot.transform, "Road hazard");
            view.Build(x, depth, Chapter, slot);
            return view;
        }

        internal void RecyclePickup(ZSRPickup pickup) => pickupPool.Return(pickup, 0);

        internal void RecycleGate(ZSRBonusGate gate)
        {
            if (gate.Sister != null && gate.Sister.Sister == gate) gate.Sister.Sister = null;
            gate.Sister = null;
            gatePool.Return(gate, (int)gate.Kind);
        }

        internal void RecycleObstacle(ZSRObstacle obstacle) => obstaclePool.Return(obstacle, obstacle.PoolSlot);

        float AvailableTrafficDepth(float desiredDepth, ZSRObstacle first = null, ZSRObstacle second = null, bool field = false)
        {
            trafficDepths.Clear();
            trafficSpans.Clear();
            if (!field && Run.eventKind is >= 0 and <= 2 && Run.eventDepth > 0)
            {
                trafficDepths.Add(Run.eventDepth / DepthRatio);
                trafficSpans.Add(new Vector2(Run.eventDepth - 2.2f, Run.eventDepth + 2.2f));
            }
            foreach (var gate in gatePool.Active)
            {
                if (gate.CourseZ > 0f) trafficDepths.Add(gate.CourseZ);
                if (gate.SceneDepthBounds.y >= 0f) trafficSpans.Add(gate.SceneDepthBounds);
            }
            foreach (var obstacle in obstacles)
            {
                if (obstacle == first || obstacle == second) continue;
                if (obstacle.CourseZ > 0f) trafficDepths.Add(obstacle.CourseZ);
                if (obstacle.SceneDepthBounds.y >= 0f) trafficSpans.Add(obstacle.SceneDepthBounds);
            }
            float candidate = SpaceTraffic(desiredDepth, Plan.Speed * ZSRRunPace.SurgeScale * 1.30f, trafficDepths);
            Vector2 bounds;
            if (first != null)
            {
                first.MoveToCourseDepth(candidate);
                bounds = first.SceneDepthBounds;
                if (second != null)
                {
                    second.MoveToCourseDepth(candidate);
                    Vector2 other = second.SceneDepthBounds;
                    bounds = new Vector2(Mathf.Min(bounds.x, other.x), Mathf.Max(bounds.y, other.y));
                }
            }
            else
            {
                float center = ZSRDepthMap.Surface(Plan.Speed).ToMeters(candidate);
                float halfDepth = field ? 2.2f : .35f;
                bounds = new Vector2(center - halfDepth, center + halfDepth);
            }
            return SpaceTrafficLayout(candidate, Plan.Speed * ZSRRunPace.SurgeScale * 1.30f,
                DepthRatio, bounds, trafficDepths, trafficSpans);
        }

        internal static float SpaceTrafficLayout(float courseDepth, float clearance, float ratio,
            Vector2 bounds, List<float> courses, List<Vector2> spans)
        {
            float result = courseDepth;
            // A physical shift can enter a later course-time reservation and
            // vice versa. Resolve the two monotone constraints together.
            for (int pass = 0; pass <= courses.Count + spans.Count + 2; pass++)
            {
                float next = SpaceTraffic(result, clearance, courses);
                float travel = (next - courseDepth) * ratio;
                var shifted = new Vector2(bounds.x + travel, bounds.y + travel);
                next = SpaceTrafficMeters(next, ratio, shifted, spans);
                if (next <= result + .00001f) return next;
                result = next;
            }
            return result;
        }

        internal static float SpaceTrafficMeters(float courseDepth, float ratio, Vector2 bounds, List<Vector2> occupied)
        {
            const float gap = .45f;
            float shift = 0f;
            // Full-size meshes have different contact anchors. Keep their physical
            // intervals apart as well as preserving the original course-time gap.
            for (int pass = 0; pass <= occupied.Count; pass++)
            {
                bool moved = false;
                foreach (var other in occupied)
                {
                    if (bounds.y + shift <= other.x - gap || bounds.x + shift >= other.y + gap) continue;
                    shift = other.y + gap - bounds.x;
                    moved = true;
                }
                if (!moved) break;
            }
            return courseDepth + shift / Mathf.Max(.001f, ratio);
        }

        internal static float SpaceTraffic(float depth, float clearance, List<float> occupied)
        {
            occupied.Sort();
            foreach (float other in occupied)
                if (Mathf.Abs(depth - other) < clearance) depth = other + clearance;
            return depth;
        }

        // Paired choices leave a short window to combine two effects.
        // Each pair occupies the same time as two old gate intervals.
        internal static float GateInterval(int spawned, int chapter) =>
            (spawned & 1) != 0 ? 8f : 24f + 4f * chapter;

        internal static (BonusKind left, BonusKind right) GateChoices(int level, int sequence,
            int health, int maximum, bool shieldActive, bool droneActive,
            float damage = 0f, float rapid = 0f, float magnet = 0f)
        {
            // Maintain a clear opening choice. Rotate the following offers,
            // never trade a useful gate for a heal on a full health bar.
            int phase = (sequence + (level - 1) / 25) % 3;
            bool injured = health < maximum;
            var left = health < maximum * .64f || (phase == 1 && injured)
                ? BonusKind.Heal : phase == 1 ? BonusKind.Magnet : BonusKind.DoubleDamage;
            var right = phase == 2 && level >= 5 && !droneActive ? BonusKind.Turret :
                phase != 1 && level >= 2 && !shieldActive ? BonusKind.Shield : BonusKind.RapidFire;
            // Prefer a complementary effect over a refresh when one is still useful.
            if (left != BonusKind.Heal)
            {
                if (damage > 0 && rapid <= 0 && right != BonusKind.RapidFire) left = BonusKind.RapidFire;
                else if (rapid > 0 && damage <= 0) left = BonusKind.DoubleDamage;
                else if (left == BonusKind.DoubleDamage && damage > 0 && magnet <= 0) left = BonusKind.Magnet;
                else if (left == BonusKind.Magnet && magnet > 0) left = BonusKind.DoubleDamage;
            }
            if (right == BonusKind.RapidFire && rapid > 0)
            {
                if (level >= 2 && !shieldActive) right = BonusKind.Shield;
                else if (level >= 5 && !droneActive) right = BonusKind.Turret;
                else if (left != BonusKind.Magnet && magnet <= 0) right = BonusKind.Magnet;
            }
            return (left, right);
        }

        public void ApplyBonus(BonusKind kind, bool canStartLink = true)
        {
            if (!IsRunning || Hero.Health <= 0 || (uint)kind >= 6) return;
            int previousCharge=Run.charge;
            audioSource.PlayOneShot(winAudio, .37f);
            bool linked = Run.LinkGate(kind, canStartLink);
            if (linked) Earned += ExpeditionRun.LinkCoins;
            var appearance = ZSRVeilGateView.Appearance(kind);
            combatEffects.BonusPickup(Hero.VisualFeet, appearance.tint);
            switch (kind)
            {
                case BonusKind.Shield:
                    shieldTimer = BonusDuration(kind);
                    break;
                case BonusKind.DoubleDamage:
                    doubleTimer = BonusDuration(kind);
                    break;
                case BonusKind.RapidFire:
                    rapidTimer = BonusDuration(kind);
                    break;
                case BonusKind.Magnet:
                    magnetTimer = BonusDuration(kind);
                    break;
                case BonusKind.Heal:
                    // A kit may have finished healing after the pair spawned.
                    if (Hero.Health >= Hero.MaxHealth)
                    {
                        if(Equipped(0))
                        {
                            Medkits++;
                            Notify(linked ? "АПТЕЧКА +1  •  +" + ExpeditionRun.LinkCoins + " МОНЕТ" : "АПТЕЧКА В ЗАПАС  +1", 1.65f);
                        }
                        else
                        {
                            Run.Gain(18);
                            string charge=Run.charge==previousCharge ? "НАВЫК ГОТОВ" : "ЗАРЯД +" + (Run.charge-previousCharge);
                            Notify(linked ? charge + "  •  +" + ExpeditionRun.LinkCoins + " МОНЕТ" : charge,1.3f);
                        }
                    }
                    else
                    {
                        int hp=Hero.Health;
                        HealHero(GateHealAmount + Expedition.ExtraHealing(Run.gateRank), false);
                        if (linked) Notify("+" + (Hero.Health-hp) + " HP  •  +" + ExpeditionRun.LinkCoins + " МОНЕТ", 1.65f);
                    }
                    return;
                case BonusKind.Turret:
                    StartDrone();
                    break;
            }
            bool combo = (kind == BonusKind.DoubleDamage || kind == BonusKind.RapidFire)
                && doubleTimer > 0f && rapidTimer > 0f;
            string result = combo ? "×2 УРОН + ТЕМП" : appearance.title.ToUpperInvariant();
            Notify(linked ? result + "  •  +" + ExpeditionRun.LinkCoins + " МОНЕТ" : result, 1.65f);
        }

        void TickBonuses(float dt)
        {
            doubleTimer = Mathf.Max(0f, doubleTimer - dt);
            rapidTimer = Mathf.Max(0f, rapidTimer - dt);
            shieldTimer = Mathf.Max(0f, shieldTimer - dt);
            magnetTimer = Mathf.Max(0f, magnetTimer - dt);
            droneTimer = Mathf.Max(0f, droneTimer - dt);
        }

        internal void WarnBossStrike(float x, float z, float halfWidth, float charge, bool aimed)
            => combatEffects.WarnBossStrike(x, z, halfWidth, charge, aimed);

        internal void Footstep(Vector3 ankle)
        {
            combatEffects.Footstep(new Vector3(ankle.x, .035f, ankle.z));
            roadLight?.Steps.Strike(ankle);
        }

        internal void BossStrike(float x, float z)
        {
            combatEffects.BossStrike(new Vector3(x, .14f, z));
        }

        internal void ToxicBurst(Vector3 at) => combatEffects.ToxicBurst(at);
        internal void LaunchToxicSpit(Vector3 at, float lane)
        {
            // Its wind-up and 0.48 s flight stay on the run clock; the mouth,
            // footprint and scrolling trail are all expressed in scene metres.
            combatEffects.LaunchSpit(at, lane, PavementSpeed, DepthRatio);
            if (spitAudio != null) audioSource.PlayOneShot(spitAudio, .6f);
        }

        public void ThrowGrenade()
        {
            if (!IsRunning || Hero.Health <= 0 || Grenades <= 0 || Hero.IsUsingItem) return;
            Grenades--;
            Hero.UseItem(false);
            grenadesInFlight.Add(new ZSRGrenadeFlight(worldRoot.transform, combatEffects,
                Hero.ItemOrigin, ItemLevel(ItemType.Grenade), DepthRatio));
        }

        void UpdateGrenades(float dt)
        {
            for (int i = grenadesInFlight.Count - 1; i >= 0; i--)
            {
                var grenade = grenadesInFlight[i];
                var aim = grenade.WillRelease(dt) ? FindTarget() : null;
                if (!grenade.Tick(dt, PavementSpeed, Hero.ItemOrigin, aim)) continue;
                Detonate(grenade.Position, grenade.ItemLevel);
                grenade.Discard();
                grenadesInFlight.RemoveAt(i);
            }
        }

        void Detonate(Vector3 position, int itemLevel)
        {
            audioSource.PlayOneShot(boomAudio, .85f);
            float radius = GrenadeRadius(itemLevel);
            int grenadeDamage = GrenadeDamage(itemLevel);
            float depthRatio = DepthRatio;
            combatEffects.Explode(position, radius, depthRatio);
            // Use the exact same physical ellipse for damage and its ground
            // marker; transverse reach and upgrade growth retain their values.
            Vector3 damageCenter = position + Vector3.up * .88f;
            int hits = 0;
            foreach (var zombie in enemies)
            {
                if (zombie == null || !zombie.Alive || !zombie.gameObject.activeInHierarchy) continue;
                float distance = ExplosionDistance(zombie.AimPoint, damageCenter, depthRatio);
                if (distance > radius) continue;
                float falloff = 1f - .52f * (distance / radius);
                zombie.TakeBlast(Mathf.Max(1, Mathf.RoundToInt(grenadeDamage * falloff)), damageCenter,
                    1f - .85f * distance / radius);
                hits++;
            }
            Notify("ГРАНАТА • " + hits + " ЦЕЛЕЙ", 1.6f);
        }

        internal static float ExplosionDistance(Vector3 point, Vector3 center, float depthRatio)
        {
            Vector3 delta = point - center;
            delta.z /= Mathf.Max(.001f, depthRatio);
            return delta.magnitude;
        }

        public void UseMedkit()
        {
            if (!IsRunning || Hero.Health <= 0 || Medkits <= 0 || Hero.Health >= Hero.MaxHealth || Hero.IsUsingItem) return;
            Medkits--;
            Run.kits++;
            Run.ClearAcid();
            Hero.UseItem(true);
            HealHero(MedkitHealth(ItemLevel(ItemType.Medkit)) + Expedition.KitBonus(ClearedLevel), true);
            audioSource.PlayOneShot(winAudio, .35f);
        }

        void HealHero(int amount, bool useKit)
        {
            if (!IsRunning || Hero.Health <= 0) return;
            int restored = Mathf.Max(0, Mathf.Min(amount, Hero.MaxHealth - Hero.Health));
            Hero.Health += restored;
            if (restored > 0)
                combatEffects.Heal(Hero.ItemOrigin, Hero.VisualFeet + Vector3.up * 1.15f, useKit, Hero.ItemAnchor);
            Notify(restored == 0 ? "ЗДОРОВЬЕ ПОЛНОЕ" :
                (useKit ? "АПТЕЧКА +" : "ЗДОРОВЬЕ +") + restored + " HP", 1.5f);
        }

        public void StartDrone()
        {
            if (drone == null)
            {
                drone = ZSRSupportDrone.Launch(worldRoot.transform, Hero.VisualFeet);
                droneShotTimer = .25f;
            }
            droneTimer = BonusDuration(BonusKind.Turret);
        }

        void UpdateDrone(float dt)
        {
            if (drone == null) return;
            if (droneTimer <= 0f)
            {
                Destroy(drone.gameObject);
                drone = null;
                return;
            }
            var target = FindTarget(drone.transform.position.x, drone.transform.position.z + .65f, drone);
            Vector3 aim = target != null ? target.AimPoint : drone.transform.position + Vector3.forward * 12f;
            drone.Tick(Hero.PositionX, aim, dt);
            droneShotTimer -= dt;
            if (droneShotTimer > 0f || target == null || !drone.IsOnTarget(aim)) return;
            int itemLevel = Run.droneRank;
            droneShotTimer = Mathf.Max(-dt, droneShotTimer) + Mathf.Max(.35f, .90f - itemLevel * .1f);
            Vector3 origin = drone.Muzzle;
            drone.Fire();
            bool blocked = TryShotBlock(origin, target.ShotSurface(origin), out var end);
            combatEffects.Streak(origin, end, new Color(.65f, .91f, 1f), .010f);
            audioSource.PlayOneShot(droneAudio, .41f);
            if (blocked) SpawnImpact(end, true, end - origin);
            else target.TakeHit(DroneDamage(itemLevel), origin, end);
        }

        public void UseDrone()
        {
            if (!IsRunning || Hero.Health <= 0 || Drones <= 0 || droneTimer > 0f) return;
            Drones--;
            StartDrone();
            Notify("ДРОН В БОЮ", 1.5f);
        }

        void TickAcid(float dt)
        {
            if (IsShielded || Hero.Health <= 0) { Run.ClearAcid(); return; }
            int loss = Mathf.Min(Hero.Health, Run.AcidDamage(dt));
            if (loss <= 0) return;
            Hero.Health -= loss;
            // Do not stagger, reset the combo, play a second attack or grant
            // invulnerability on every burn tick.
            if (DamageFlash <= .20f || LastDamageKind == ZSRDamageKind.Acid || Hero.Health == 0)
            {
                DamageFlash = .32f;
                DamageOffsetX = 0f;
                LastDamageKind = ZSRDamageKind.Acid;
                PostNotice(DamageName(LastDamageKind) + "  -" + loss + " HP", .48f, ZSRNoticePriority.Damage);
            }
        }

        public void HurtPlayer(int amount, ZSRDamageKind kind = ZSRDamageKind.Claw, float sourceX = 0f)
        {
            bool crash = kind == ZSRDamageKind.Aircraft;
            if (!IsRunning || Hero.Health <= 0 || (!crash && hitRecovery > 0f)) return;
            if (IsShielded)
            {
                combatEffects.ShieldImpact(Hero.VisualFeet);
                Notify("ЩИТ ПОГЛОТИЛ УРОН", .9f);
                return;
            }
            bool infected = kind is ZSRDamageKind.Bite or ZSRDamageKind.Claw or ZSRDamageKind.Acid or ZSRDamageKind.Slam;
            // A direct aircraft strike costs 80% of maximum health, including
            // infirmary upgrades. Shield or evade it. No armour or level scaling.
            int finalDamage = crash ? (Hero.MaxHealth * 4 + 2) / 5 :
                Plan.HitDamage(amount, infected, ArmorReduction(ItemLevel(ItemType.Armor)));
            if (kind == ZSRDamageKind.Acid)
            {
                int splash = (finalDamage + 3) / 4;
                Run.Burn(finalDamage - splash);
                finalDamage = splash;
            }
            hitRecovery = Level > 15 ? .26f : .18f;
            finalDamage = Mathf.Min(Hero.Health, finalDamage);
            Hero.Health -= finalDamage;
            Run.Hit();
            Hero.Hit();
            DamageFlash = .65f;
            // Hold the direction at impact, even if a dodge then crosses the attacker.
            DamageOffsetX = sourceX - Hero.PositionX;
            LastDamageKind = kind;
            AudioClip sound = kind == ZSRDamageKind.Bite ? biteAudio :
                kind == ZSRDamageKind.Acid ? acidAudio : clawAudio;
            // The impact already has its own sound. Avoid layering a zombie claw over it.
            if (!crash && kind != ZSRDamageKind.Explosion)
                audioSource.PlayOneShot(kind == ZSRDamageKind.Collapse ? hitAudio : sound != null ? sound : hitAudio, .86f);
            combatEffects.PlayerHit(Hero.VisualFeet, sourceX, kind == ZSRDamageKind.Acid);
            PostNotice(DamageName(kind) + "  -" + finalDamage + " HP", 1.1f, ZSRNoticePriority.Damage);
        }

        internal void SmashRubble(Vector3 at)
        {
            combatEffects.Crumble(at);
            combatEffects.Hit(at + Vector3.up * .32f, true, Vector3.forward);
            audioSource.PlayOneShot(boomAudio, .26f);
        }

        public void SpawnImpact(Vector3 position, bool armor, Vector3 incoming = default)
        {
            if (!IsRunning) return;
            combatEffects.Hit(position, armor, incoming);
            audioSource.PlayOneShot(hitAudio, .13f);
        }

        public void OnZombieKilled(ZSRZombie z)
        {
            if (z.Kind == ZombieType.Boss) combatEffects.ClearBossWarning();
            Eliminated++;
            RewardKill(z);
        }

        public void RecycleZombie(ZSRZombie zombie)
        {
            if (!enemies.Remove(zombie) || zombie == null) return;
            if (gunTarget == zombie) gunTarget = null;
            zombie.gameObject.SetActive(false);
            var queue = InactiveInfected(zombie.Kind);
            int keep = zombie.Kind == ZombieType.Boss ? 1 : 12;
            if (queue.Count < keep) queue.Enqueue(zombie);
            else Destroy(zombie.gameObject);
        }

        public void CollectCoin(int value, Vector3 at)
        {
            Earned += Run.PickupReward(value);
            audioSource.PlayOneShot(coinAudio, .22f);
            combatEffects.CoinPickup(at);
        }

        void Finish(bool victory)
        {
            if(!victory && OfferRescue())return;
            if (!victory) Hero.Die();
            State = victory ? ZSRState.Victory : ZSRState.Defeat;
            ClearCombat();
            Payout = Settle(victory);
            if(victory)Ads.Won(Run.Campaign ? Level : ClearedLevel);

            Coins = Mathf.Min(999999999, Coins + Payout);
            if (victory && Run.Campaign)
            {
                UnlockedLevel = Mathf.Max(UnlockedLevel, Mathf.Min(MaxLevels, Level + 1));
                // Persist the opt-in even if level 1 was entered directly via
                // the level grid, before the default changes for legacy saves.
                if (ClearedLevel==0) Write("lessons",Lessons);
                ClearedLevel = Mathf.Max(ClearedLevel, Level);
                progressStore.SetInt("zsr40_story_cleared", ClearedLevel);
                progressStore.SetInt("zsr40_unlocked", UnlockedLevel);
                audioSource.PlayOneShot(winAudio, .56f);
            }
            progressStore.SetInt("zsr40_coins", Coins);
            progressStore.Save();
        }

        public void Notify(string message, float seconds) => PostNotice(message, seconds, ZSRNoticePriority.Status);
        internal void NotifyThreat(string message, float seconds) => PostNotice(message, seconds, ZSRNoticePriority.Threat);

        void PostNotice(string message, float seconds, ZSRNoticePriority priority)
        {
            if (noticeTimer > 0 && priority < noticePriority) return;
            notice = message;
            noticeTimer = seconds;
            noticePriority = priority;
        }
        void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            SaveSightings(true);
            if (IsRunning) TogglePause();
        }
        void OnApplicationQuit() => SaveSightings(true);
        void OnApplicationFocus(bool focused)
        {
            if (focused) return;
#if UNITY_EDITOR
            // Selecting an Inspector or Scene tab must not put a Game View
            // keyboard test into a persistent gameplay pause.
            CancelGesture();
#else
            OnApplicationPause(true);
#endif
        }
        public void TogglePause()
        {
            if(RescuePending || Ads.Busy)return;
            if (State != ZSRState.Playing && State != ZSRState.Paused) return;
            bool pause = State == ZSRState.Playing;
            if (pause && Hero.Health <= 0) return;
            State = pause ? ZSRState.Paused : ZSRState.Playing;
            frameClock = default;
            CancelGesture();
            combatEffects.SetPaused(pause);
            if (chapterAir != null)
            {
                if (pause) chapterAir.Pause();
                else chapterAir.Play();
            }
        }
        public void GoMenu()
        {
            SaveSightings(true);
            // Keep the result screen tied to the completed run until the player leaves it.
            if (State == ZSRState.Victory && Run.Campaign && !Replaying && Level < UnlockedLevel)
                SelectLevel(Level + 1);
            ClearRun();
            Run.route = Route.Campaign;
            State = ZSRState.Menu;
            Hero.gameObject.SetActive(false);
            worldRoot.SetActive(false);
        }
        public void GoHeroes() { State = ZSRState.Heroes; }
        public void GoArsenal()
        {
            if (State == ZSRState.Defeat || State == ZSRState.Victory) GoMenu();
            State = ZSRState.Arsenal;
        }
        public void GoBonuses() { State = ZSRState.Bonuses; }
        public void GoItems() { State = ZSRState.Items; }
        public void GoLevels() { State = ZSRState.Levels; }

        public void SelectHero(int index)
        {
            SelectedHero = Mathf.Clamp(index, 0, 1);
            progressStore.SetInt("zsr40_hero", SelectedHero);
            progressStore.Save();
        }

        public void SelectLevel(int index) { Plan = new ZSRLevelPlan(Mathf.Clamp(index, 1, UnlockedLevel)); }

        public void SelectWeapon(WeaponType chosen)
        {
            if (!WeaponLevelUnlocked(chosen))
            {
                Notify("ОТКРОЕТСЯ НА УРОВНЕ " + WeaponUnlockLevel(chosen), 1.5f);
                return;
            }
            if (WeaponOwned(chosen))
            {
                Weapon = chosen;
                progressStore.SetInt("zsr40_weapon", (int)Weapon);
                progressStore.Save();
            }
            else if (Coins >= WeaponPrice(chosen))
            {
                Coins -= WeaponPrice(chosen);
                progressStore.SetInt("zsr40_weapon_owned_" + (int)chosen, 1);
                Weapon = chosen;
                progressStore.SetInt("zsr40_weapon", (int)Weapon);
                progressStore.SetInt("zsr40_coins", Coins);
                progressStore.Save();
            }
            else Notify("НУЖНО БОЛЬШЕ МОНЕТ", 1.3f);
        }

        public void UpgradeWeapon() => UpgradeWeapon(Weapon);

        internal void UpgradeWeapon(WeaponType weapon)
        {
            int level = WeaponLevelFor(weapon);
            if (level >= MaxUpgradeLevel || !WeaponOwned(weapon) ||
                UnlockedLevel < ZSRLevelPlan.WeaponRankLevel(WeaponUnlockLevel(weapon), level + 1)) return;
            int cost = ZSRLevelPlan.WeaponRankCost(level);
            if (Coins < cost) return;
            Coins -= cost;
            progressStore.SetInt("zsr40_weapon_level_" + (int)weapon, level + 1);
            progressStore.SetInt("zsr40_coins", Coins);
            progressStore.Save();
        }

        public void UpgradeItem(ItemType item)
        {
            int level = ItemLevel(item);
            int cost = ItemUpgradeCost(item);
            if (level >= ItemUpgradeCap(item) || Coins < cost) return;
            Coins -= cost;
            progressStore.SetInt("zsr40_item_level_" + (int)item, level + 1);
            progressStore.SetInt("zsr40_coins", Coins);
            progressStore.Save();
        }

        public string ItemDescription(ItemType item)
        {
            int lvl = ItemLevel(item);
            switch (item)
            {
                case ItemType.Medkit: return "Лечит на " + (MedkitHealth(lvl) + Expedition.KitBonus(ClearedLevel)) + " HP";
                case ItemType.Grenade: return "Урон гранаты: " + (GrenadeDamage(lvl));
                case ItemType.Drone: return "Длительность: " + (DroneDuration(lvl)) + " сек";
                default: return "Снижает входящий урон на " + Mathf.RoundToInt(ArmorReduction(lvl) * 100f) + "%";
            }
        }

        public void NextLevel() { StartLevel(Mathf.Min(MaxLevels, Level + 1)); }
        public void Retry() { pending=Run.route; pendingHorde=Run.horde; StartLevel(Level); }
#if UNITY_EDITOR
        internal bool IsTesting => progressStore.IsTesting;
        internal bool Training => progressStore.Training;
        int returnLevel,returnUnlocked;
        internal void ToggleTraining()
        {
            if(State!=ZSRState.Menu)return;
            if(!Training) {returnLevel=Level;returnUnlocked=UnlockedLevel;}
            progressStore.ToggleTraining();
            LoadProgress();
            if(!Training) {UnlockedLevel=returnUnlocked;SelectLevel(returnLevel);}
        }

        public void ToggleTestProgress()
        {
            if (State != ZSRState.Levels || Training) return;
            progressStore.ToggleTestMode();
            if (IsTesting) UnlockedLevel = MaxLevels;
            else LoadProgress();
        }
#endif

        static AudioClip Synth(string n, float duration, float startHz, float finishHz, float gain)
        {
            const int sampleRate = 22050;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] values = new float[count];
            System.Random rng = new System.Random(n.GetHashCode());
            float phase = 0;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)count;
                float frequency = Mathf.Lerp(startHz, finishHz, t);
                phase += 2 * Mathf.PI * frequency / sampleRate;
                float noise = ((float)rng.NextDouble() * 2 - 1);
                float env = Mathf.Pow(1 - t, 2.3f);
                values[i] = (Mathf.Sin(phase) * .35f + noise * .65f) * gain * env;
            }
            AudioClip clip = AudioClip.Create(n, count, 1, sampleRate, false);
            clip.SetData(values, 0);
            return clip;
        }
    }
}
