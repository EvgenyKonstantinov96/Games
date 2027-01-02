extern alias engine;
global using Vector2 = engine::UnityEngine.Vector2;
global using Vector4 = engine::UnityEngine.Vector4;
global using Vector3 = engine::UnityEngine.Vector3;
global using Color = engine::UnityEngine.Color;
global using Mathf = engine::UnityEngine.Mathf;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using ZombieSurvivalRun;

// Managed scene stand-ins. Unity vector math and the extracted gameplay methods
// are used as shipped. This probe does not drive PlayMode or validate a shader.
namespace UnityEngine
{
    public sealed class Transform
    {
        public Vector3 position, localEulerAngles, localPosition, localScale;
        public void Rotate(float x,float y,float z) {}
        public GameObject gameObject => owner ??= new();
        GameObject owner;
        public Quaternion rotation, localRotation;
        public void SetParent(Transform parent, bool worldPositionStays) {}
    }
    public struct Quaternion
    {
        public static Quaternion Euler(float x, float y, float z) => default;
        public static Quaternion identity => default;
    }
    public class MonoBehaviour
    {
        public GameObject gameObject = new GameObject();
        public Transform transform => gameObject.transform;
    }
    public sealed class GameObject
    {
        public GameObject(string name = "") {}
        public readonly Transform transform = new Transform();
        public bool active = true;
        public bool activeInHierarchy => active;
        public void SetActive(bool value) => active = value;
        public T AddComponent<T>() where T : MonoBehaviour, new() => new T { gameObject = this };
    }
    static class Shader { public static int PropertyToID(string key) => key == "_Zone" ? 1 : 2; }
    public sealed class MaterialPropertyBlock
    {
        public Vector4 Zone;
        public Color Ink;
        public void SetVector(int id, Vector4 value) { if (id == 1) Zone = value; }
        public void SetColor(int id, Color value) { if (id == 2) Ink = value; }
    }
    public class Renderer
    {
        public bool enabled;
        public readonly Transform transform = new();
        public Vector4 Zone;
        public Color Ink;
        public void SetPropertyBlock(MaterialPropertyBlock block) { Zone = block.Zone; Ink = block.Ink; }
    }
    public sealed class MeshRenderer : Renderer {}
    public sealed class LineRenderer : Renderer
    {
        public readonly Vector3[] Points;
        public LineRenderer(int count=2) { Points = new Vector3[count]; }
        public bool loop;
        public float widthMultiplier;
        public float startWidth, endWidth;
        public Color startColor, endColor;
        public int numCapVertices;
        public void SetPosition(int index, Vector3 point) => Points[index] = point;
    }
    public sealed class ParticleSystem
    {
        public sealed class Velocity { public float z; }
        public readonly Velocity velocityOverLifetime = new Velocity();
        public bool isPaused;
        public void Pause() => isPaused = true;
        public void Play() => isPaused = false;
    }
    public class AudioClip {}
    public class AudioSource { public void PlayOneShot(AudioClip sound, float gain) {} }
    public static class Time
    {
        public static int frameCount;
        public static float deltaTime;
    }
}

namespace UnityEngine.InputSystem
{
    public sealed class Keyboard
    {
        public static Keyboard current => null;
        public Keyboard escapeKey => this;
        public Keyboard qKey=>this;
        public Keyboard digit1Key=>this;
        public Keyboard digit2Key=>this;
        public Keyboard digit3Key=>this;
        public bool wasPressedThisFrame => false;
    }
}

namespace ZombieSurvivalRun
{
    sealed class ZSRSupportDrone { public Vector3 Muzzle; public bool CanReach(Vector3 at) => true; }
    sealed class ZSRHero : MonoBehaviour
    {
        public int Health = 200, MaxHealth = 200;
        public void UseItem(bool medkit){}
        public bool IsUsingItem;
        public float? StartOfStepX;
        public float PreviousX => StartOfStepX ?? PositionX;
        public Vector3 VisualFeet => transform.position;
        public float PositionX => transform.position.x;
        public Vector3 ItemOrigin => transform.position;
        public Vector3 Muzzle => transform.position + Vector3.up * 1.55f;
        public Transform MuzzleAnchor => transform;
        public void Hit() {}
        public void Fire(Vector3 aim) {}
        public void Reload(float seconds) {}
    }
    sealed class ZSRBundledCharacter {}
    sealed class ZSRProductionArt
    {
        public ZSRBundledCharacter Bundled => null;
        public Vector3 MouthPosition => ZSRGame.Instance.First.AimPoint;
        public int Attacks;
        public void Attack() => Attacks++;
        public float Cadence;
        public void Tick(bool running, float cadence) => Cadence = cadence;
        public void SetZombieMovementStyle(ZombieType kind) {}
        public void PlayRun(float phase) {}
        public void Die() {}
        public void Hit() {}
    }
    sealed class ZSRSkinnedArt
    {
        public readonly Transform transform = new Transform();
        public void PlayRun() {}
        public void SetRunningSpeed(float speed) {}
        public void Die() {}
        public void Hit() {}
    }
    public sealed partial class ZSRZombie
    {
        internal bool Frozen=>frozen>0;
        internal void Mutate(Strain next){ strain=next; frozen=burn=burnTick=rush=0; exploded=alerted=false; }
        public static int Built;
        public void Construct(ZombieType type)
        {
            Built++;
            Kind = type;
            body = torso = armL = armR = legL = legR = head = new Transform();
            production = new ZSRProductionArt();
            poseOnBones = true;
            rigged = null;
            phase = 0f;
        }
        public void Step() => Update();
        public int Attacks => production.Attacks;
        public float Cadence => production.Cadence;
        public float Windup => attackTimer;
        public float HitPoints => hitPoints;
    }
    partial class ZSRObstacle
    {
        readonly ZSRHazardFootprint footprint;
        readonly float solidBaseY = 0f, solidRoofY;

        internal ZSRObstacle(Vector3 center, float width, float roof, float yaw)
        {
            transform.position = center;
            footprint = new ZSRHazardFootprint(yaw, -width, width, -.75f, .75f);
            solidRoofY = roof;
        }
    }
    sealed partial class ZSRCombatEffects
    {
        object lineMaterial = new object();
        readonly ParticleSystem particles = new ParticleSystem();
        public int Allocated { get; private set; }
        public int Active => spits.Count(slot => slot.Line != null && slot.Line.enabled);
        public Vector3 Head => spits[0].Head;
        public Vector3 Tail => spits[0].Line.Points[0];
        public float Age => spits[0].Age;
        public readonly List<MeshRenderer> Zones = new();
        readonly MaterialPropertyBlock zoneProperties = new();
        public bool OutlineOnly;
        public LineRenderer Outline;
        DangerZone MakeZone(string name)
        {
            if (OutlineOnly) return new DangerZone(Outline = new LineRenderer(4));
            var mesh = new MeshRenderer();
            Zones.Add(mesh);
            return new DangerZone(mesh, zoneProperties);
        }
        public Vector3 Corner(int sign) => Zones[0].transform.position + sign *
            new Vector3(Zones[0].transform.localScale.x, 0, Zones[0].transform.localScale.z);
        public bool MarkVisible => Zones[0].enabled;
        public bool Paused => particles.isPaused;
        public readonly List<Vector3> ShotEnds = new();
        public void Streak(Vector3 start, Vector3 end, Color color, float width, Transform muzzle=null) => ShotEnds.Add(end);
        public void Hit(Vector3 at,bool armor){}
        public int RoundBursts;
        public void BlastRound(Vector3 at) => RoundBursts++;
        public void Crumble(Vector3 at) { }
        public int Blasts;
        public void Discharge(Vector3 at,Vector3 target,bool shotgun,bool suppressed){}
        public void Explode(Vector3 at,float radius,float ratio)=>Blasts++;
        public void BonusPickup(Vector3 at,Color tint){}
        public void HideSource() => lineMaterial = null;
        LineRenderer MakeLine(string name, int count)
        {
            if (name == "Toxic spit") Allocated++;
            return new LineRenderer(count);
        }
        public void ToxicBurst(Vector3 at) {}
        public void PlayerHit(Vector3 at, float sourceX, bool acid) {}
        public void ShieldImpact(Vector3 at) {}
        public void UpdateShield(float dt, float seconds, Vector3 feet) {}
    }
    sealed partial class ZSRGame
    {
        // This stand exercises active gameplay without an ad or rescue overlay.
        sealed class AdState { public bool Busy => false; }
        readonly AdState Ads = new();
        bool RescuePending => false;
        void PollAds() {}
        void DeclineRescue() => throw new Exception("Unexpected rescue in gameplay");
        internal readonly ExpeditionRun Run=new();
        internal float SteeringStep;
        float PaceScale=>pace.Scale*Run.speed;
        public int Earned,Eliminated,Medkits,Grenades,Drones;
        void UseMedkit(){}
        void ThrowGrenade(){}
        void UseDrone(){}
        void FieldEvents(float dt){}
        readonly List<object> road = new();
        readonly ZSRBreach breach = new();
        sealed class ZSRBreach
        {
            public void Advance(float travel) {}
            public bool Show(List<object> chunks,float x,float z,float open)=>false;
        }
        readonly Transform marker=new(),vehicle=new(),rotorcraft=new(),rotor=new(),bot=new();
        readonly MonoBehaviour lamp=new();
        bool blackout;
        void HealHero(int amount,bool kit)=>Hero.Health=Math.Min(Hero.MaxHealth,Hero.Health+amount);
        internal void TestBlast(Vector3 p) => Blast(p,4f,100);
        internal void StepField(float dt)=>UpdateField(dt);
        internal void SetTime(float t)=>Elapsed=t;
        internal void Rescue() => ResolveEvent(5, Run.eventX);
        internal void Supply(bool surge)
        {
            if (surge) pace.TryChange(ZSRPace.Surge);
            ResolveEvent(6,Run.eventX);
        }
        internal bool ObjectiveMet()=>ModeClear();
        internal bool Free=>FreeAmmo;
        readonly AudioClip boomAudio=new(),winAudio=new();
        internal ZombieType PreparedKind(int wave,int i)=>WaveKind(wave,i);
        internal int Packs=>packs.Count;
        public static ZSRGame Instance { get; private set; }
        public ZSRState State { get; private set; } = ZSRState.Playing;
        internal readonly ZSRHero Hero = new ZSRHero();
        internal readonly ZSRCombatEffects combatEffects = new ZSRCombatEffects();
        internal readonly ZSRRunPace pace = new ZSRRunPace();
        ZSRFrameClock frameClock;
        readonly List<ZSRZombie> enemies = new List<ZSRZombie>();
        readonly Dictionary<ZombieType, Queue<ZSRZombie>> pools = new Dictionary<ZombieType, Queue<ZSRZombie>>();
        readonly List<ZSRObstacle> obstacles = new();
        readonly GameObject worldRoot = new GameObject();
        readonly ParticleSystem chapterAir = new ParticleSystem();
        internal readonly ZSRLevelPlan Plan;
        ZSRZombie boss;
        bool bossSpawned;
        public float DamageFlash, DamageOffsetX;
        public ZSRDamageKind LastDamageKind;
        readonly AudioSource audioSource = new();
        readonly AudioClip biteAudio = new(), clawAudio = new(), acidAudio = new(), hitAudio = new(), spitAudio = new();
        float hitRecovery, droneTimer, shieldTimer = 0f;
        float reloadDuration, shootTimer, rapidTimer = 0f, reloadTimer;
        string notice = "";
        float noticeTimer;
        ZSRNoticePriority noticePriority;
        bool reloading;
        float doubleTimer = 0f;
        int runWeaponRank = 1, SelectedHero = 0;
        ZSRZombie gunTarget;
        public ZSRZombie TrackedTarget;
        public float RemainingReload => reloadTimer;
        public float RemainingInterval => shootTimer;
        public void SetLoadout(int hero, bool rapid)
        {
            SelectedHero = hero;
            rapidTimer = rapid ? 12f : 0f;
        }
        internal ZSRZombie DroneAcquire(float x, ZSRSupportDrone turret) => FindTarget(x, .65f, turret);
        public ZSRZombie Acquire(float x, bool gun = true) => FindTarget(x, .6f, gun: gun);
        readonly AudioClip[] weaponAudio = { new(), new(), new(), new() };
        readonly AudioClip[,] weaponVariations = new AudioClip[4, 2];
        readonly int[] weaponReportCursor = new int[4];
        public int Ammo = 4;
        public WeaponType Weapon;
        public int Magazine => ZSRWeaponProfile.For(Weapon).Magazine;
        public bool Reloading => reloading;
        public readonly List<(float x, float width, bool aimed)> Warnings = new();
        public readonly List<float> Strikes = new();
        public readonly List<Vector3> Impacts = new();
        public ZSRGame(int level)
        {
            Plan = new ZSRLevelPlan(level);
            Instance = this;
        }
        void Finish(bool victory) => State = victory ? ZSRState.Victory : ZSRState.Defeat;
        public float Elapsed { get; private set; }
        int ItemLevel(ItemType item) => 1;
        public float Armor;
        float ArmorReduction(int level) => Armor;
        public void Protect() => shieldTimer=3f;
        static void Destroy(GameObject obj) => obj.SetActive(false);
        int waveIndex, preparedSlots;
        public void Prepare() => PrepareWaveSlot();
        public void StartWave() => SpawnWave();
        public bool AllParked => pools.Values.All(q => q.All(z => !z.gameObject.active));
        public int Retained => pools.Values.Sum(queue => queue.Count);
        void CancelGesture() {}
        void HandleInput(float dt) {}
        void UpdateGrenades(float dt) {}
        public void WarnBossStrike(float x, float z, float width, float phase, bool aimed) => Warnings.Add((x, width, aimed));
        public void BossStrike(float x, float z) => Strikes.Add(x);
        public void SpawnImpact(Vector3 at, bool armor, Vector3 incoming = default) => Impacts.Add(at);
        public void OnZombieKilled(ZSRZombie zombie) {Eliminated++;RewardKill(zombie);}
        public void Spawn(ZombieType kind, float z, float x = 0f)
        {
            SpawnEnemy(kind, x, z);
            if (kind == ZombieType.Boss) bossSpawned = boss != null;
        }
        public int Live => enemies.Count;
        public ZSRZombie First => enemies[0];
        public ZSRZombie Last => enemies[enemies.Count - 1];
        public ZSRZombie Boss => boss;
        public int CrowdChecks;
        public ZSRZombie Actor(int index) => enemies[index];
        public void UpdateCrowd() { CrowdChecks = 0; PrepareCrowdSteering(); }
        public void AddMissingCrowdActor() => enemies.Insert(0, null);
        public void Fire(ZSRZombie target) => Shoot(target);
        internal ZSRObstacle AddCover(Vector3 center, float width, float roof, float yaw = 0f)
        {
            var cover = new ZSRObstacle(center, width, roof, yaw);
            obstacles.Add(cover);
            return cover;
        }
        public void BeginFrame(float dt)
        {
            Time.deltaTime = dt;
            Time.frameCount++;
            Update();
        }
        public void EndFrame() => LateRunFrame();
    }
}

static class ToxicSpitProbe
{
    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static void CheckWeaponClock(int hz)
    {
        float dt = 1f / hz;
        foreach (WeaponType weapon in Enum.GetValues(typeof(WeaponType)))
        foreach (int hero in new[] { 0, 1 })
        foreach (bool rapid in new[] { false, true })
        {
            var profile = ZSRWeaponProfile.For(weapon);
            var game = new ZSRGame(4) { Weapon = weapon, Ammo = 2 };
            game.SetLoadout(hero, rapid);
            game.Spawn(ZombieType.Armored, 20f);
            game.AddCover(Vector3.forward * 3f, 2f, 3f);
            void Step() { game.BeginFrame(dt); game.EndFrame(); }

            Step();
            game.TrackedTarget = game.First;
            Step();
            float interval = profile.ShotInterval(hero) * (rapid ? ZSRGame.RapidFireInterval : 1f);
            Require(game.Ammo == 1 && Math.Abs(game.RemainingInterval - interval) < .00001f,
                "Ready weapon fires on acquisition without an idle polling delay or shot debt");
            game.Hero.IsUsingItem = true;
            for (int i = 0; i < hz; ++i) Step();
            Require(game.Ammo == 1 && game.RemainingInterval == 0f, "Item use cannot accumulate shots");
            game.Hero.IsUsingItem = false;
            Step();
            Require(game.Ammo == 0 && game.Reloading && game.RemainingReload == (profile.Reload * (hero==1 ? .9f : 1f)),
                "Last round starts a full reload without double spending the frame");
            int frames = 0;
            while (game.Reloading && ++frames <= hz * 4) Step();
            Require(frames * dt >= (profile.Reload * (hero==1 ? .9f : 1f)) - .0001f && frames * dt <= (profile.Reload * (hero==1 ? .9f : 1f)) + dt + .0001f &&
                game.Ammo == profile.Magazine - 1, "Reload ends on the first eligible shot frame");
            int next = 0;
            while (game.Ammo == profile.Magazine - 1 && ++next <= hz) Step();
            float expected = (profile.Reload * (hero==1 ? .9f : 1f)) + interval;
            Require((frames + next) * dt >= expected - .0001f && (frames + next) * dt <= expected + dt + .0001f &&
                game.Ammo == profile.Magazine - 2, $"Second round uses the weapon cadence after reload {weapon} {hero} {rapid} {hz} Hz, t={(frames + next)*dt}, expected {expected}, ammo {game.Ammo}");
        }
        Console.WriteLine($"WEAPON CLOCK PASS {hz} Hz: four weapons, two heroes, standard/rapid, acquisition, item, reload and follow-up.");
    }

    static void CheckSustainedFire(int hz)
    {
        var g = new ZSRGame(4){Weapon=WeaponType.Minigun, Ammo=80};
        g.SetLoadout(1,true);
        g.Spawn(ZombieType.Armored, 52f);
        g.AddCover(Vector3.forward*3f, 2f, 3f);
        g.TrackedTarget = g.First;
        for(int i=0;i<=hz;i++) { g.BeginFrame(1f/hz); g.EndFrame(); }
        int expected=1+(int)(1f/(ZSRWeaponProfile.For(WeaponType.Minigun).ShotInterval(1)*ZSRGame.RapidFireInterval));
        Require(80-g.Ammo==expected && g.combatEffects.ShotEnds.Count<=hz+1,
            $"Sustained rotary gun at {hz}Hz, {80-g.Ammo} vs {expected}");
        Console.WriteLine($"SUSTAINED PASS {hz} Hz: {expected} scheduled rounds in the first second, bounded presentation.");
    }

    static void CheckNotices(int hz)
    {
        var game = new ZSRGame(4);
        float dt = 1f / hz;
        void Advance(float seconds)
        {
            for (int i = 0; i < Mathf.CeilToInt(seconds * hz); i++)
                game.BeginFrame(dt);
        }

        game.Notify("КОМБО", 4f);
        game.Hero.transform.position = Vector3.right * 1.8f;
        game.HurtPlayer(15, ZSRDamageKind.Collision, 1f);
        game.Hero.transform.position = Vector3.zero;
        Require(Math.Abs(game.DamageOffsetX + .8f) < .00001f, "Impact side must use the runner position at contact");
        string damage = game.CurrentNotice;
        Require(damage.StartsWith("СТОЛКНОВЕНИЕ") && damage.Contains("HP"),
            "Actual damage must replace an ordinary HUD notice");
        game.Notify("ДРОН В БОЮ", 4f);
        Require(game.CurrentNotice == damage, "An ordinary status must not cover an active damage notice");
        game.TogglePause();
        Advance(1.2f);
        Require(game.CurrentNotice == damage, "HUD damage timeout must freeze during pause");
        game.TogglePause();
        Advance(.6f);
        Require(game.CurrentNotice == damage, "Rejected status must not shorten the damage timeout");
        Advance(.6f);
        Require(game.CurrentNotice == "", "Expired damage should clear without replaying rejected statuses");
        game.Notify("НОВЫЙ СТАТУС", 4f);
        Require(game.CurrentNotice == "НОВЫЙ СТАТУС", "Damage priority should release on expiry");

        game.NotifyThreat("ТОКСИН — СМЕНИ ПОЛОСУ", .4f);
        string threat = game.CurrentNotice;
        int health = game.Hero.Health;
        game.HurtPlayer(8, ZSRDamageKind.Claw);
        game.Notify("ПОДОБРАН БОНУС", 4f);
        Require(threat == "ТОКСИН — СМЕНИ ПОЛОСУ" && game.CurrentNotice == threat && game.Hero.Health < health,
            "An active threat must keep its warning while damage and ordinary status updates still occur");
        Advance(.5f);
        Require(game.CurrentNotice == "", "Expired threat should clear without replaying a lower priority notice");
        game.Notify("НОВЫЙ СТАТУС", 4f);
        Require(game.CurrentNotice == "НОВЫЙ СТАТУС", "Threat priority should release on expiry");

        game = new ZSRGame(4) { Weapon = WeaponType.Pistol, Ammo = 1 };
        game.Spawn(ZombieType.Armored, 20f);
        game.Fire(game.First);
        Require(game.Reloading && game.Ammo == 0 && game.CurrentNotice == "",
            "Actual last-shot reload must start without a center banner");
        var profile = ZSRWeaponProfile.For(game.Weapon);
        Advance(profile.Reload * .5f);
        Require(game.Reloading && game.CurrentNotice == "", "Reload must remain local to the weapon HUD");
        Advance(profile.Reload * .5f + .1f);
        Require(!game.Reloading && game.Ammo == profile.Magazine && game.CurrentNotice == "",
            "Actual reload completion must restore the magazine without a center banner");
        Console.WriteLine($"HUD NOTICE PASS {hz} Hz: damage and threat priority, pause, expiry and banner-free actual reload.");
    }

    static (float windup, float flight) Attack(int hz, int level, bool lateralDodge, bool paceDodge)
    {
        var game = new ZSRGame(level);
        game.Spawn(ZombieType.Toxic, 28f);
        var actor = game.First;
        var fx = game.combatEffects;
        var dt = 1f / hz;

        void Step()
        {
            game.BeginFrame(dt);
            if (actor.gameObject.active) actor.Step();
            game.EndFrame();
        }

        void Pause()
        {
            var before = (game.Elapsed, actor.transform.position, actor.Windup, fx.Head, fx.Age, fx.Active);
            game.TogglePause();
            Require(game.State == ZSRState.Paused && fx.Paused, "Pause state");
            for (int i = 0; i < hz; i++) Step();
            Require(before == (game.Elapsed, actor.transform.position, actor.Windup, fx.Head, fx.Age, fx.Active),
                "Run clock, pursuit, wind-up and shot must freeze together");
            game.TogglePause();
            Require(game.IsRunning && !fx.Paused, "Resume state");
        }

        for (int i = 0; i < 4 * hz && actor.Attacks == 0; i++) Step();
        Require(actor.Attacks == 1 && fx.Active == 0 && game.Hero.Health == 200, "Wind-up before release");
        Require(game.AcidThreat, "Warn while the living attacker charges against the current lane");
        float chargeTime = game.Elapsed;
        Pause();
        if (lateralDodge) game.Hero.transform.position = Vector3.right * 3f;
        for (int i = 0; i < hz && fx.Active == 0; i++) Step();
        Require(fx.Active == 1 && fx.Age == 0 && fx.Tail == fx.Head && game.Hero.Health == 200,
            "One shot released, no advancement or damage on launch frame");
        Require(game.AcidThreat == !lateralDodge && fx.Zones[0].Zone.x == 0f && fx.Zones[0].Zone.y == 1f,
            "The live warning follows the locked lane, independently of the shooter");
        Require(fx.MarkVisible && Math.Abs(fx.Corner(-1).x+.83f)<.0001f &&
            Math.Abs(fx.Corner(1).x-.83f)<.0001f &&
            Math.Abs(fx.Corner(-1).z-(game.PavementSpeed*.48f-.95f*game.DepthRatio))<.0001f,
            "Ground footprint initialized at the damage width and road-relative landing on release");
        float releaseTime = game.Elapsed;
        if (paceDodge) Require(game.pace.TryChange(ZSRPace.Walk), "Walk pace entered");
        for (int i = 0; i < hz && fx.Age < .12f; i++) Step();
        Require(fx.Age >= .12f && fx.Active == 1 && Vector3.Distance(fx.Tail, fx.Head) <= .951f &&
            game.Hero.Health == 200, "Visible arc before any damage");
        float sweep = fx.Zones[0].Zone.x;
        Require(Math.Abs(sweep - fx.Age / .48f) < .0001f, "Ground sweep uses projectile time");
        Pause();
        Require(sweep == fx.Zones[0].Zone.x, "Paused charge must not change");
        for (int i = 0; i < hz && fx.Active > 0; i++) Step();
        Require(fx.Active == 0 && Math.Abs(fx.Head.x) < .0001f && fx.Age > .479f,
            "Completed flight aims at the lane chosen during wind-up");
        Require(!game.AcidThreat && !fx.MarkVisible && Math.Abs(fx.Corner(-1).z-(fx.Head.z-.95f*game.DepthRatio))<.0001f,
            "Footprint follows the road and clears on impact");
        Require(paceDodge ? Math.Abs(fx.Head.z) > .95f*game.DepthRatio : Math.Abs(fx.Head.z) < .001f, "Road-relative landing");
        int expected = lateralDodge || paceDodge ? 200 : 200 - (game.Plan.HitDamage(16,true,0f)+3)/4;
        Require(game.Hero.Health == expected, "Exactly one hit on a stationary target, no hit after evasion");
        Require((game.DamageFlash > 0f) == (expected < 200), "Hit feedback only on successful contact");
        if (expected < 200) Require(game.CurrentNotice.StartsWith("КИСЛОТА"), "No stale warning obscures the hit");
        float flightTime = game.Elapsed - releaseTime;
        // Bound cleanup by the remaining physical
        // distance to the actual recycle plane and the slowest pavement speed;
        // the toxic's own forward pursuit can only shorten this bound.
        float minimumPavement = ZSRHeroGait.SurfaceSpeed(game.Plan.Speed) * ZSRRunPace.WalkScale;
        int recycleFrames = (int)Math.Ceiling(Math.Max(0f, actor.transform.position.z + 2.2f) /
            minimumPavement / dt) + 2;
        for (int i = 0; i < recycleFrames && actor.gameObject.active; i++) Step();
        for(int i=0;i<3*hz;i++) Step();
        Require(fx.Active == 0 && actor.Attacks == 1 && !actor.gameObject.active &&
            game.Live == 0 && game.Hero.Health == (expected == 200 ? 200 : 200 - game.Plan.HitDamage(16,true,0f)),
            $"Single attack and clean recycle after passing: {hz}Hz level{level} lateral{lateralDodge} pace{paceDodge}; " +
            $"active{actor.gameObject.active} live{game.Live} z{actor.transform.position.z:F3} attacks{actor.Attacks} hp{game.Hero.Health}/{expected}");
        return (releaseTime - chargeTime, flightTime);
    }

    static void CheckPools(int hz)
    {
        var game = new ZSRGame(5);
        for (int i = 0; i < 46; i++) game.Spawn(ZombieType.Walker, 40f);
        Require(game.Run.encounters==(1<<(int)ZombieType.Walker),"Only live walkers recorded");
        game.Spawn(ZombieType.Brute,40f);
        Require(game.Run.encounters==(1<<(int)ZombieType.Walker),"Rejected spawn must not count");
        Require(game.Live == 43, "Hold one slot for the boss");
        game.Spawn(ZombieType.Boss, 43f);
        Require(game.Live == 44 && game.Boss != null, "Boss occupies the reserved slot");
        Require((game.Run.encounters&(1<<Expedition.BossStart))!=0,"Active boss recorded");
        var reused = game.First;
        game.RecycleZombie(reused);
        Require(!reused.gameObject.active && game.Live == 43, "Return entity to its kind pool");
        game.Spawn(ZombieType.Walker, 38f);
        Require(game.Live == 44 && reused.gameObject.active, "Boss plus normal encounter cap");
        game = new ZSRGame(4);
        for (int i = 0; i < 46; i++) game.Spawn(ZombieType.Walker, 40f);
        reused = game.First;
        game.RecycleZombie(reused);
        game.Spawn(ZombieType.Walker, 38f);
        var plan = game.Plan;
        float pursuit = ZSRDepthMap.CoursePursuit(ZombieType.Walker, plan.EnemySpeedScale);
        var spawnMap = ZSRDepthMap.Infected(plan.Speed, ZombieType.Walker, pursuit, plan.EnemySpeedScale, .62f, .62f);
        Require(game.Live == 44 && reused.gameObject.active && reused.DistanceZ == 38f &&
            Math.Abs(reused.transform.position.z - spawnMap.ToMeters(38f)) < .0001f,
            "Ordinary levels honor cap and reactivate a pooled enemy");

        while (game.Live > 0) game.RecycleZombie(game.First);
        Require(game.Retained == 12, "Bound inactive high-detail actor pool");
        var fx = game.combatEffects;
        var from = new Vector3(0, 1.5f, 11f);
        for (int i = 0; i < 8; i++) fx.LaunchSpit(from, 0f, game.PavementSpeed, game.DepthRatio);
        Require(fx.Active == 6 && fx.Allocated == 6 && fx.Zones.Count == 6, "Projectile pool holds six visible shots");
        for (int i = 0; i < hz; i++) { game.BeginFrame(1f / hz); game.EndFrame(); }
        Require(fx.Active == 0 && game.Hero.Health == 189 && game.Run.hits == 1,
            "Six overlapping projectiles resolve but share the early hit recovery window");
        game.HurtPlayer(8);
        Require(game.Hero.Health == 175 && game.Run.hits == 2, "Recovery must end before a separate hit");
        fx.LaunchSpit(from, 0f, game.PavementSpeed, game.DepthRatio);
        Require(fx.Allocated == 6 && fx.Active == 1 && fx.Zones.Count == 6 && fx.Zones[0].Zone.x == 0f, "Reuse disabled line with no extra allocation");
        var hidden = new ZSRCombatEffects();
        hidden.HideSource();
        hidden.LaunchSpit(from, 0f, game.PavementSpeed, game.DepthRatio);
        Require(hidden.Active == 0 && hidden.Allocated == 0, "Rendering unavailable: no invisible projectile");
    }

    static void CheckAcidCrossings()
    {
        int cases = 0;
        foreach (int hz in new[] {20,30,60,120})
        foreach (float side in new[] {-1f, 1f})
        foreach (bool entering in new[] {true,false})
        {
            var game = new ZSRGame(5);
            var fx = game.combatEffects;
            float dt = 1f / hz;
            const float speed = 10f;
            fx.LaunchSpit(Vector3.forward * 10, 0, speed, 1);
            // Put impact one quarter into the last render interval.
            float remaining = .48f - .25f * dt;
            while (remaining > .00001f)
            {
                float step = Math.Min(remaining, dt);
                game.BeginFrame(step);
                game.EndFrame();
                remaining -= step;
            }
            float halfTravel = (entering ? 1f : -1f) * 4f * dt;
            game.Hero.StartOfStepX = side * (.83f + halfTravel);
            game.Hero.transform.position = Vector3.right * (side * (.83f - halfTravel));
            game.BeginFrame(dt);
            game.EndFrame();
            Require(fx.Active == 0 && (game.Hero.Health == 200) == entering,
                $"Acid must test the actual impact instant at {hz} Hz, entering={entering}, side={side}");
            cases++;
        }
        var fatal = new ZSRGame(4);
        fatal.Hero.Health = 3;
        fatal.HurtPlayer(8, ZSRDamageKind.Acid, -1);
        fatal.HurtPlayer(16, ZSRDamageKind.Claw, 1);
        Require(fatal.Hero.Health == 0 && fatal.LastDamageKind == ZSRDamageKind.Acid &&
            fatal.CurrentNotice == "КИСЛОТА  -3 HP" && fatal.DamageOffsetX == -1,
            "Report only the HP lost and preserve the first fatal cause");
        Console.WriteLine($"ACID CROSSING PASS: {cases} entries and exits inside the impact frame at 20–120 Hz, fatal damage clamp and cause.");
    }

    static void CheckDangerZones()
    {
        var game = new ZSRGame(15);
        var fx = game.combatEffects;
        fx.WarnBossStrike(4.2f,8,1.18f,.5f,true);
        var zone = fx.Zones.Single();
        Require(zone.enabled && zone.Zone.y == 0 && zone.Zone.x == .5f &&
            Math.Abs(fx.Corner(1).x - ZSRRoadChunk.RailX) < .00001f &&
            Math.Abs(fx.Corner(-1).x - 3.02f) < .00001f, "Clip only the unreachable side of a boss strip");
        fx.LaunchSpit(Vector3.forward*8,0,10);
        Require(fx.Zones.Count == 2 && fx.Zones[1].Zone.y == 1 && zone.Zone.y == 0 && zone.Zone.x == .5f,
            "Concurrent marks must keep independent properties");
        fx.WarnBossStrike(0,8,2.9f,.81f,false);
        Require(fx.Zones.Count == 2 && Math.Abs(zone.Zone.z-5.8f)<.001f && zone.Ink.g<.3f,
            "Reuse boss quad for the wide strike");
        fx.ClearBossWarning();
        Require(!zone.enabled && fx.Zones[1].enabled, "Clearing boss strip leaves the toxic landing intact");
        var fallback = new ZSRCombatEffects { OutlineOnly = true };
        fallback.LaunchSpit(Vector3.forward*8,1,10);
        Require(fallback.Outline.enabled && Math.Abs(fallback.Outline.Points[0].x-.17f)<.0001f &&
            fallback.Outline.Points[2].z>5f, "Fallback has a visible outline at the physical footprint");

        game = new ZSRGame(5);
        game.Spawn(ZombieType.Toxic,15f);
        for (int i=0; i<120 && !game.AcidThreat; i++)
        {
            game.BeginFrame(1f/60f); game.First.Step(); game.EndFrame();
        }
        Require(game.AcidThreat && game.combatEffects.Active == 0, "Cancellation test needs an actual wind-up");
        game.First.TakeHit(100000, Vector3.zero, game.First.AimPoint);
        Require(!game.AcidThreat, "Death must cancel the warning before release");
        Console.WriteLine("DANGER PASS: clipped strip, concurrent sweeps, charge, reuse, fallback, cancelled wind-up.");
    }

    static void CheckHitStride(int hz)
    {
        var game = new ZSRGame(4);
        game.Spawn(ZombieType.Walker, 30f);
        var actor = game.First;
        game.BeginFrame(1f / hz);
        actor.Step();
        game.EndFrame();
        float cadence = actor.Cadence;
        actor.TakeHit((int)(actor.HitPoints * .85f), Vector3.zero, actor.AimPoint);
        game.BeginFrame(1f / hz);
        actor.Step();
        game.EndFrame();
        Require(actor.Alive && -actor.TravelVelocity.z < game.PavementSpeed &&
            cadence > 0f && actor.Cadence == cadence, "Knockback must not reverse the walk cycle");
        Console.WriteLine($"STRIDE PASS {hz} Hz: walker pushed backwards without reversing gait.");
    }

    static void Melee(int hz)
    {
        // Capture the first frame reaching the player after a full run-in.
        // The character's LateUpdate samples one step on the warning frame.
        foreach (var type in new[] { ZombieType.Walker, ZombieType.Runner, ZombieType.Brute,
                                      ZombieType.Armored, ZombieType.Crawler })
        {
            var game = new ZSRGame(4);
            game.Spawn(type, 12f);
            var enemy = game.First;
            int warning = -1, contact = -1;
            for (int step = 0; step < hz * 2 && enemy.gameObject.active; step++)
            {
                game.BeginFrame(1f / hz);
                enemy.Step();
                game.EndFrame();
                if (warning < 0 && enemy.Attacks > 0) warning = step;
                if (game.Hero.Health < 200) { contact = step; break; }
            }
            float peak = type == ZombieType.Brute ? .378f : .324f;
            Require(warning >= 0 && contact > warning && enemy.Attacks == 1 &&
                    Math.Abs((contact - warning + 1f) / hz - peak) <= 1f / hz + .0001f,
                $"{type} at {hz} Hz: contact {contact}, warning {warning}, expected peak {peak}");
        }
        foreach (var type in new[] { ZombieType.Walker, ZombieType.Runner, ZombieType.Brute })
        foreach (float offset in new[] { 0f, 2f })
        {
            var game = new ZSRGame(4);
            game.Hero.transform.position = Vector3.right * offset;
            game.Spawn(type, 3.7f);
            var enemy = game.First;
            for (int step = 0; step < hz*2; step++)
            {
                game.BeginFrame(1f/hz);
                if (enemy.gameObject.active) enemy.Step();
                game.EndFrame();
            }
            int contactDamage = type == ZombieType.Brute ? 42 : type == ZombieType.Runner ? 20 : 14;
            Require(game.Hero.Health == (offset == 0 ? 200 - contactDamage : 200),
                "Swept melee contact in the occupied lane only");
            if (offset == 0)
                Require(game.LastDamageKind == (type == ZombieType.Walker ? ZSRDamageKind.Bite : ZSRDamageKind.Claw),
                    "Visible damage cause");
        }
    }

    static void CheckWaveCulling()
    {
        var random = new System.Random(938);
        var game = new ZSRGame(4);
        for (int i = 0; i < 44; i++)
            game.Spawn(i == 43 ? ZombieType.Boss : (ZombieType)(i % 6), 20f);
        Require(game.Live == 44, "Full crowd including boss");
        int tested = 0, pairs = 0;
        for (int frame = 0; frame < 240; frame++)
        {
            var expected = new float[44];
            for (int i = 0; i < game.Live; i++)
            {
                var actor = game.Actor(i);
                actor.gameObject.SetActive(frame % 5 != 0 || random.Next(4) != 0);
                float z = (frame % 4) switch
                {
                    0 => (i / 4) * 4f,
                    1 => 12f,
                    2 => (float)random.NextDouble() * 45f,
                    _ => (i % 4) * 1.02f
                };
                actor.transform.position = new Vector3(frame % 7 == 0 ? 0f : (float)random.NextDouble(), 0, z);
            }
            for (int i = 0; i < game.Live; i++)
            for (int j = i + 1; j < game.Live; j++)
            {
                var a = game.Actor(i);
                var b = game.Actor(j);
                if (!a.gameObject.activeInHierarchy || !b.gameObject.activeInHierarchy) continue;
                var delta = a.transform.position - b.transform.position;
                float push = ZSRInfectedMotion.CrowdPush(delta.x, delta.z, a.CrowdRadius + b.CrowdRadius);
                if (a.Kind != ZombieType.Boss) expected[i] += push;
                if (b.Kind != ZombieType.Boss) expected[j] -= push;
                pairs++;
            }
            game.UpdateCrowd();
            tested += game.CrowdChecks;
            for (int i = 0; i < game.Live; i++)
                Require(game.Actor(i).CrowdSteering == expected[i], "Broad phase changed push, order, boss or inactive state");
        }
        Require(tested > 0 && tested < pairs * .8f, "Wave culling must reduce pair evaluations across mixed layouts");
        Console.WriteLine($"WAVE CULLING PASS: 240 mixed frames, 44 actors, {tested}/{pairs} pair checks, identical steering.");
    }

    static void CheckCrowdRejection()
    {
        var random = new System.Random(20261212);
        int pairs = 0, outside = 0;
        float[] radii = { .37f, .47f, .61f, 1.12f };
        // Compare the shipped push with the previous unculled response.
        void Compare(float dx, float dz, float clearance)
        {
            float depth = 1f - Math.Abs(dz) / (clearance + .28f);
            float lane = 1f - Math.Abs(dx) / clearance;
            float expected = depth <= 0f || lane <= 0f ? 0f :
                (dx > 0f ? 1f : -1f) * lane * depth * 1.15f;
            Require(ZSRInfectedMotion.CrowdPush(dx, dz, clearance) == expected,
                "Rejecting separated waves changed the crowd response");
            pairs++;
            if (Math.Abs(dx) >= clearance || Math.Abs(dz) >= clearance + .28f) outside++;
        }
        foreach (float a in radii)
        foreach (float b in radii)
        foreach (float x in new[]{-1f, -.9999f, 0f, .9999f, 1f})
        foreach (float z in new[]{-1f, -.9999f, 0f, .9999f, 1f})
            Compare(x * (a+b), z * (a+b+.28f), a+b);

        var actors = new (float x, float z, float r)[44];
        for (int sample=0; sample<100; sample++)
        for (int i=0; i<actors.Length; i++)
        {
            // Alternate a tightly packed group and actors spread along the road.
            float x = (float)random.NextDouble() * 8.6f - 4.3f;
            float z = (float)random.NextDouble() * (sample % 2 == 0 ? 2f : 36f);
            float r = radii[random.Next(3)];
            actors[i] = (x,z,r);
            for (int j=0; j<i; j++) Compare(x-actors[j].x, z-actors[j].z, r+actors[j].r);
        }
        Console.WriteLine($"CROWD REJECTION PASS: {pairs} comparisons, {outside} outside the contact rectangle, identical push throughout.");
    }

    static void SpecialCombat()
    {
        var g = new ZSRGame(24);
        g.Spawn(ZombieType.Armored, 8);
        var target = g.First;
        g.Spawn(ZombieType.Armored, 8);
        var near = g.Last;
        g.Spawn(ZombieType.Armored, 8);
        var far = g.Last;
        near.transform.position = target.transform.position + Vector3.forward*(1.9f*g.DepthRatio);
        far.transform.position = target.transform.position + Vector3.forward*(2.5f*g.DepthRatio);
        float hp=near.HitPoints;
        g.Run.powers[(int)Power.Blast]=1;
        g.HitEffects(target,target.AimPoint,20);
        Require(g.combatEffects.RoundBursts==1 && far.HitPoints==hp && near.HitPoints==hp-10,
            "Explosive round inside/outside depth-scaled radius");
        g.Run.route=Route.Hunt;
        g.Spawn(ZombieType.Boss,30);
        g.RewardKill(g.Last);
        Require(g.Run.bosses==1 && g.Run.nextEvent==Math.Max(36f,g.Elapsed+3.25f), "Hunt rests after the actual kill");
        foreach(int id in new[]{4,6,7,8,10})
        {
            var toolGame=new ZSRGame(24);
            toolGame.Run.slots[0]=id;toolGame.Run.charges[0]=2;
            toolGame.UseSlot(0);toolGame.Hero.IsUsingItem=false;toolGame.UseSlot(0);
            Require(toolGame.Stock(0)==1,"No wasted charge refreshing tool "+id);
        }
        Console.WriteLine("SPECIAL COMBAT PASS: depth-aware explosive rounds, boss respite, five tool guards.");
    }

    static void SideRoutes()
    {
        var g = new ZSRGame(10);
        g.SpawnVariant(Strain.Hunter,0,8);
        Require(g.Run.encounters==1<<9,"Mutation alone must not reveal the underlying runner");
        g.Spawn(ZombieType.Boss,12);
        Require(g.Run.encounters==((1<<9)|(1<<17)),"Story boss matched");
        int storyFights=0;
        for (int level=1;level<ZSRLevelPlan.Count;level++)
        {
            if (!new ZSRLevelPlan(level).IsBoss) continue;
            Require(Expedition.StoryBoss(level)==storyFights%3,"Boss rotation over every arc");
            storyFights++;
        }
        Require(storyFights==45,"Story boss count before the finale");
        foreach (var level in new[]{5,10,15,1000})
        {
            g = new ZSRGame(level);
            g.Spawn(ZombieType.Boss,12);
            Require(g.Run.encounters == 1 << (16 + Array.IndexOf(new[]{5,10,15,1000},level)),"Distinct campaign encounter");
        }
        for(int mode=1;mode<=7;mode++)
        {
            g = new ZSRGame(10);
            g.Run.route=(Route)mode;
            g.Spawn(ZombieType.Boss,12);
            g.SpawnVariant(Strain.Siren,0,15);
            g.Spawn(ZombieType.Walker,18);
            Require(g.Run.encounters==0,"No side-mode intelligence");
        }
        g = new ZSRGame(5);
        g.Run.route=Route.Endless;
        g.Run.distance=1000;
        g.StepField(.01f);
        g.StepField(.01f);
        Require(g.Run.milestones==1 && g.Run.charge==25 && g.Earned==100 && g.Run.Dark,"Night milestone pays once");
        g.Hero.Health=100;g.Run.distance=2000;
        g.StepField(.01f);
        Require(g.Run.milestones==2 && g.Hero.Health==115 && g.Earned==220,"Day milestone");
        g=new ZSRGame(15);g.Run.route=Route.LastMag;
        g.Ammo=0;
        g.Supply(false);Require(g.Ammo==0,"No ammo without surge");
        g.Supply(true);Require(g.Ammo==(g.Magazine+1)/2 && g.Run.supplies==1,"Resupply only by surge");
        g.Supply(true);Require(g.Ammo==g.Magazine,"Ammo capped");
        g=new ZSRGame(5);g.Run.route=Route.Survival;
        g.SetTime(30);g.StepField(.01f);g.StepField(.01f);
        Require(g.Run.phase==1 && g.Run.charge==20 && g.Run.WaveFactor(g.Elapsed,g.LevelLength)>2,"Front one respite");
        g.SetTime(60);g.StepField(.01f);
        Require(g.Run.phase==2 && g.Run.charge==40,"Final survival phase");
        for (int s=0;s<6;s++)
        {
            g=new ZSRGame(5);
            g.Run.route=Route.Rescue;g.Run.stage=s;
            int windows=0;
            for(float t=g.Run.FirstEvent;t<=g.LevelLength-6;t+=g.Run.EventInterval)windows++;
            Require(windows==Expedition.RescueZones(s) && g.Run.RescueTarget<windows,"Rescue window budget");
            g.Run.rescued=g.Run.RescueTarget-1; Require(!g.ObjectiveMet(),"One rescue short");
            g.Run.rescued++; Require(g.ObjectiveMet(),"Rescue threshold");
        }
        for(int s=0;s<5;s++) for(int d=0;d<3;d++)
        {
            g=new ZSRGame(5);g.Run.route=Route.Daily;g.Run.day=d;g.Run.stage=s;
            Require(g.ObjectiveMet()==(g.Run.DailyKind==1),"Different daily goals");
            g.Eliminated=g.Run.best=g.Run.DailyTarget;Require(g.ObjectiveMet(),"Reach daily goal");
        }
        Console.WriteLine("TRAIL COMBAT PASS: 4 bosses, 7 side exclusions, 2 km, truck, 3 fronts, 6 rescue and 15 daily targets.");
    }

    static void LastMagazine()
    {
        var g = new ZSRGame(4);
        g.Run.route = Route.LastMag;
        g.Spawn(ZombieType.Armored, 25f);
        Require(g.Acquire(0) == null && g.Acquire(0, false) == g.First, "Conserve rounds without restricting grenades");
        g = new ZSRGame(4);
        g.Run.route = Route.LastMag;
        g.Spawn(ZombieType.Armored, 9f);
        Require(g.Acquire(2) == null && g.Acquire(0) == g.First, "Track threats on the running line");
        g.AddCover(Vector3.forward * 3f, 1f, 2f);
        Require(g.Acquire(0) == null, "Hold a limited shot at cover");
        g.Run.route = Route.Campaign;
        Require(g.Acquire(0) == g.First, "Restore ordinary cover firing");
        Console.WriteLine("LAST MAGAZINE PASS: range, line, cover, grenade and campaign isolation.");
    }

    static void CoverAndCrowd()
    {
        var game = new ZSRGame(4) { Weapon = WeaponType.Pistol };
        game.Spawn(ZombieType.Armored, 25f);
        var target = game.First;
        target.transform.position = Vector3.forward * 8f;
        var expectedImpact = target.ShotSurface(game.Hero.Muzzle);
        var startingHp = target.HitPoints;
        game.AddCover(Vector3.forward * 6f, 1f, 2f);
        var near = game.AddCover(Vector3.forward * 3f, 1f, 2f, .21f);
        near.TraceShot(game.Hero.Muzzle, expectedImpact, out float contact);
        var expectedCover = Vector3.Lerp(game.Hero.Muzzle, expectedImpact, contact);
        game.Fire(target);
        Require(target.HitPoints == startingHp && game.Ammo == 3 && game.Impacts.Single() == expectedCover &&
            game.combatEffects.ShotEnds.Single() == expectedCover, "Nearest rotated cover blocks damage but consumes one round");
        Require(game.DamageFlash == 0f, "Automatic fire cannot trigger the damage indicator");
        near.gameObject.SetActive(false);
        game.Fire(target);
        Require(target.HitPoints == startingHp && game.Impacts.Last().z > expectedCover.z,
            "Retired cover is skipped and active cover behind it remains solid");

        game = new ZSRGame(4) { Weapon = WeaponType.Pistol, Ammo = 1 };
        game.Spawn(ZombieType.Armored, 25f);
        target = game.First;
        target.transform.position = Vector3.forward * 8f;
        expectedImpact = target.ShotSurface(game.Hero.Muzzle);
        startingHp = target.HitPoints;
        game.AddCover(Vector3.forward * 3f, 1f, .5f);
        game.AddCover(Vector3.forward * 9f, 1f, 2f);
        game.Fire(target);
        Require(target.HitPoints < startingHp && game.Ammo == 0 && game.Reloading &&
            game.Impacts.Single() == expectedImpact && game.combatEffects.ShotEnds.Single() == expectedImpact &&
            expectedImpact.z < target.AimPoint.z, "Low trap and cover behind the target never intercept a high shot");

        game = new ZSRGame(4);
        game.Spawn(ZombieType.Armored, 25f, -1.25f);
        game.Spawn(ZombieType.Armored, 25f, 1.25f);
        game.First.transform.position = new Vector3(-1.25f,0,8);
        game.Last.transform.position = new Vector3(1.25f,0,8);
        Require(game.Acquire(-.1f) == game.First && game.Acquire(.1f) == game.First,
            "Near ties must not whip the shoulders left and right");
        Require(game.Acquire(.1f,false) == game.Last && game.Acquire(.1f) == game.First,
            "Grenade selection must not rewrite gun lock");
        Require(game.Acquire(1f) == game.Last, "A clear change of lane must switch targets");
        game.AddCover(new Vector3(.625f,0f,4f),.35f,2f);
        Require(game.Acquire(1f) == game.First, "Pick exposed flank over nearer blocked target");
        var drone = new ZSRSupportDrone { Muzzle = game.Hero.Muzzle };
        Require(game.DroneAcquire(1f, drone) == game.First, "Drone must prefer a clear shot over nearer cover");
        drone.Muzzle = new Vector3(0, 3.2f, 0);
        Require(game.DroneAcquire(1f, drone) == game.Last && game.Acquire(1f) == game.First,
            "Drone uses its own height and does not change player targeting");
        Console.WriteLine("DRONE COVER PASS: low muzzle picks exposed flank, high muzzle sees over cover, gun lock independent.");
        game.First.gameObject.SetActive(false);
        Require(game.Acquire(1f) == game.Last, "Retain cover hit when no exposed flank remains");
        drone.Muzzle = game.Hero.Muzzle;
        Require(game.DroneAcquire(1f, drone) == null && game.Acquire(1f, false) == game.Last,
            "Drone holds fire when all lanes are blocked, grenade can still arc over cover");
        game.RecycleZombie(game.Last);
        Require(game.Acquire(0f) == null, "No stale gun lock on pooled or inactive enemies");
        Console.WriteLine("TARGET PASS: tracking across a tie, grenade isolation, cover, lane change, retirement.");

        game = new ZSRGame(4) { Weapon = WeaponType.Shotgun };
        game.Spawn(ZombieType.Armored, 25f);
        target = game.First;
        target.transform.position = Vector3.forward * 8f;
        game.Spawn(ZombieType.Armored, 25f, 1.25f);
        var secondary = game.Last;
        secondary.transform.position = new Vector3(1.25f, 0f, 8f);
        game.AddCover(Vector3.forward * 4f, .35f, 2f);
        startingHp = target.HitPoints;
        var secondaryHp = secondary.HitPoints;
        game.Fire(target);
        Require(target.HitPoints == startingHp && secondary.HitPoints < secondaryHp &&
            game.combatEffects.ShotEnds.Count == 3 && game.Ammo == 3,
            "Spread checks each secondary ray independently from blocked primary aim");
        Require(game.combatEffects.ShotEnds[1] == secondary.ShotSurface(game.Hero.Muzzle) &&
            game.combatEffects.ShotEnds[2].z < 4f,
            "The right tracer must reach the exposed torso while the left pellet clips cover");

        game.Spawn(ZombieType.Armored, 25f);
        var opposite = game.Last;
        opposite.transform.position = new Vector3(-1.25f, 0f, 8f);
        game.Spawn(ZombieType.Armored, 25f);
        var behind = game.Last;
        behind.transform.position = new Vector3(1.50f, 0f, 8f);
        var behindHp = behind.HitPoints;
        game.Spawn(ZombieType.Armored, 25f);
        var hidden = game.Last;
        hidden.transform.position = new Vector3(-1.1f, 0f, 7.9f);
        hidden.gameObject.SetActive(false);
        var hiddenHp = hidden.HitPoints;
        game.combatEffects.ShotEnds.Clear();
        game.Fire(target);
        Require(hidden.HitPoints == hiddenHp && behind.HitPoints < behindHp && game.combatEffects.ShotEnds.Count == 3 &&
            game.combatEffects.ShotEnds[1] == secondary.ShotSurface(game.Hero.Muzzle) &&
            game.combatEffects.ShotEnds[2] == opposite.ShotSurface(game.Hero.Muzzle),
            "Each tracer shows the nearest hit on its flank and inactive actors take no damage");

        game = new ZSRGame(4);
        game.Spawn(ZombieType.Walker, 40f);
        game.Spawn(ZombieType.Walker, 40f);
        var left = game.First;
        var right = game.Last;
        game.AddMissingCrowdActor();
        for (int i = 0; i < 24; i++)
        {
            game.BeginFrame(1f / 60f);
            game.UpdateCrowd();
            left.Step();
            right.Step();
            game.EndFrame();
        }
        Require(left.X < -.12f && right.X > .12f && Math.Abs(left.X + right.X) < .0001f &&
            left.DistanceZ == right.DistanceZ, "Same-position crowd splits symmetrically without changing its approach depth");
        Console.WriteLine("COVER/CROWD PASS: actual Shoot consumes ammo and clips nearest visible solid, low and rear cover miss, shotgun tracers match nearest flank hits and skip inactive actors, 24 movement updates separate a stacked pair symmetrically.");
    }

    static void BossPatterns(int hz, int level, bool dodge)
    {
        var game = new ZSRGame(level);
        game.Spawn(ZombieType.Boss, 12f);
        float dt = 1f / hz;
        int lastAttack = 0, firstWarningFrame = -1;
        float velocity = 0f;
        (float x, float width, bool aimed) warning = default;
        for (int frame = 0; frame < hz * 16 && game.Strikes.Count < 4; frame++)
        {
            game.BeginFrame(dt);
            if (dodge && firstWarningFrame >= 0)
            {
                float direction = warning.x >= 0f ? -1f : 1f;
                float x = ZSRHeroGait.MoveHeldLaterally(game.Hero.PositionX, direction, ref velocity,
                    ZSRHeroGait.LateralLimit(ZSRRunPace.WalkScale), dt, 4.3f);
                game.Hero.transform.position = Vector3.right * x;
            }
            int previousWarnings = game.Warnings.Count;
            game.Boss.Step();
            if (game.Warnings.Count > previousWarnings)
            {
                var current = game.Warnings.Last();
                Require(game.TryGetBossStrike(out var strip, out float seconds) && seconds == game.Boss.Windup &&
                    strip.Center == current.x && strip.HalfWidth == current.width && strip.Aimed == current.aimed,
                    "HUD and warning on pavement must use the same clock, lane and width");
                int side = strip.EscapeDirection(game.Hero.PositionX, 4.3f, 0);
                Require((side == 0) == !strip.Hits(game.Hero.PositionX) && (side == 0 || !strip.Hits(side * 4.3f)),
                    "Boss HUD suggests a reachable exit only while inside the strike");
                if (firstWarningFrame < 0)
                {
                    firstWarningFrame = frame;
                    warning = current;
                    bool expectedAimed = level >= 10 && (lastAttack % 2 == 1 || level == 1000 && lastAttack == 2);
                    Require(warning.aimed == expectedAimed, "Story boss warning pattern");
                }
                else Require(current == warning, "Warning never tracks the player mid-windup");
            }
            if (game.Strikes.Count > lastAttack)
            {
                Require(!game.TryGetBossStrike(out _, out _), "HUD must clear on the strike frame");
                float warningTime = (frame - firstWarningFrame) * dt;
                Require(firstWarningFrame >= 0 && warningTime >= ZSRBossStrike.WarningSeconds(warning.aimed) - dt - .0001f &&
                    game.Strikes.Last() == warning.x, "Boss damage check uses the same locked strip after a visible warning");
                Require(!dodge || Math.Abs(game.Hero.PositionX - warning.x) >= warning.width,
                    "Held lateral escape clears the locked warning even at walking speed");
                firstWarningFrame = -1;
                velocity = 0f;
                lastAttack = game.Strikes.Count;
            }
            game.EndFrame();
        }
        Require(game.Packs == (level == 1000 ? 2 : level == 15 ? 1 : 0), "Reinforcements per four attacks");
        int expectedHealth = 200 - (dodge ? 0 : 4 * game.Plan.HitDamage(level >= 15 ? 18 : 15,true,0f));
        Require(game.Strikes.Count == 4 && game.Boss.Attacks == 4 && game.Hero.Health == expectedHealth,
            "Four telegraphed attacks launch and only a player in the strike strip takes damage");
    }

    static void CheckRoute()
    {
        int cases=0;
        foreach(int level in new[]{1,2,15,250,501,1000})
        foreach(int hz in new[]{20,30,60,120})
        foreach(var mode in new[]{ZSRPace.Walk,ZSRPace.Surge})
        foreach(int kind in new[]{0,1,2})
        {
            var game = new ZSRGame(level);
            var run = game.Run;
            run.gap=run.MaxGap;
            run.eventKind=kind;
            run.eventX=2.45f;
            run.eventStart=run.eventDepth=game.PavementSpeed*3;
            float depth=run.eventStart;
            for(int i=0;i<6*hz && run.eventKind>=0;i++)
            {
                if(i==hz/2)Require(game.pace.TryChange(mode),"Pace input not applied");
                float step=(i%2==0?.85f:1.15f)/hz;
                game.BeginFrame(step);
                depth-=game.PavementSpeed*game.FrameStep;
                game.EndFrame();
                Require(Math.Abs(depth-run.eventDepth)<.0002f,"Approach slipped on pavement");
                Require((depth>0)==(run.eventKind>=0),"Wrong crossing instant");
                if(depth>0)
                    Require(Math.Abs(game.combatEffects.Zones[0].transform.position.z-depth)<.0002f,"Warning drift");
            }
            Require(run.eventKind<0 && game.Hero.Health==200,"Could not evade on free lane");
            cases++;
        }
        Console.WriteLine($"FIELD TEMPO PASS: {cases} free-lane dodges across 6 campaign levels with mid-approach walk/surge and uneven frames.");
        cases=0;
        foreach(int hz in new[]{20,30,60,120})
        foreach(int kind in new[]{0,1,2,5,6,9})
        foreach(float side in new[]{-1f,1f})
        foreach(float fraction in new[]{.25f,.75f})
        foreach(bool entering in new[]{false,true})
        {
            var g=new ZSRGame(25);
            var r=g.Run;
            r.gap=r.MaxGap;
            r.eventTime=(1f+fraction)/hz;
            r.eventStart=3f*g.PavementSpeed;
            r.eventDepth=r.eventTime*g.PavementSpeed;
            r.eventX=side*2.45f;
            r.eventKind=kind;
            if(kind==6)g.pace.TryChange(ZSRPace.Surge);
            g.BeginFrame(1f/hz);g.EndFrame();
            var zones=g.combatEffects.Zones;
            Require(zones.Count==1 && zones[0].enabled && Math.Abs(zones[0].Zone.z-2.5f)<.00001f &&
                zones[0].Zone.y==(kind==0?4:kind==9?5:kind<=2?2:3),"Zone surface width and approach sign");
            var before=(r.eventTime,zones[0].transform.position);
            g.TogglePause();g.BeginFrame(1f/hz);g.EndFrame();
            Require(before==(r.eventTime,zones[0].transform.position),"Zone moved during pause");
            g.TogglePause();
            g.BeginFrame(1f/hz);
            float delta=(entering?1:-1)*3.5f/hz;
            g.Hero.StartOfStepX=r.eventX+side*(1.25f+delta);
            g.Hero.transform.position=Vector3.right*(r.eventX+side*(1.25f-delta));
            g.EndFrame();
            bool inside=entering==(fraction>.5f);
            Require(!zones[0].enabled && r.eventKind<0 && r.eventTime==0,"Event did not close");
            Require((g.Hero.Health<200)==(kind<=2 && inside),"Danger crossed at wrong sub-frame");
            if(kind<=2 && inside)
                Require(g.LastDamageKind==(kind==0?ZSRDamageKind.Collapse:kind==1?ZSRDamageKind.Aircraft:ZSRDamageKind.Explosion),"Wrong impact feedback");
            if(kind==1 && inside)Require(g.Hero.Health==40,"Aircraft costs exactly 80% max HP");
            Require((r.rescued==1)==(kind==5 && inside),"Rescue crossed at wrong sub-frame");
            Require((g.Medkits==1)==(kind==6 && inside),"Surge pickup on wrong side");
            Require((g.Earned==300)==(kind==9 && inside),"Risk supply award");
            var result=(g.Earned,r.rescued,g.Hero.Health,g.Medkits);
            g.BeginFrame(1f/hz);g.EndFrame();
            Require(result==(g.Earned,r.rescued,g.Hero.Health,g.Medkits),"Duplicate field event");
            r.eventTime=3;r.eventKind=5;
            g.BeginFrame(1f/hz);g.EndFrame();
            Require(zones.Count==1 && zones[0].enabled && zones[0].Zone.y==3,"Surface not reused");
            cases++;
        }
        Console.WriteLine($"FIELD CONTACT PASS: {cases} left/right crossings, entry/exit at 25/75% through the frame at 20–120 Hz. Pause, one resolution, pooled surface and width.");
    }

    static void CheckField()
    {
        foreach (float x in new[] { 0f, 2f, 4f, 4.01f })
        {
            var field = new ZSRGame(1000);
            field.Spawn(ZombieType.Brute, 24, x);
            var target = field.First;
            float hp = target.HitPoints;
            field.TestBlast(new Vector3(0,0,target.transform.position.z));
            int expected = x == 0 ? 100 : x == 2 ? Mathf.RoundToInt(72.5f) : x == 4 ? 45 : 0;
            Require(hp - target.HitPoints == expected, $"blast falloff at {x} got {hp-target.HitPoints}");
        }
        Console.WriteLine("BLAST RADIUS PASS: centre, midpoint, edge, outside.");

        foreach (int hz in new[] { 24, 30, 60, 120 })
        foreach (ZombieType kind in Enum.GetValues(typeof(ZombieType)))
        {
            var frozen = new ZSRGame(1000);
            frozen.Spawn(kind, kind == ZombieType.Boss ? 36 : 20);
            frozen.First.Chill(3);
            float start = frozen.First.transform.position.z;
            frozen.Run.haste = 2;
            frozen.BeginFrame(1f / hz);
            frozen.First.Step();
            float travel = kind == ZombieType.Boss ? 0 : frozen.PavementSpeed * frozen.FrameStep;
            Require(Math.Abs(start - frozen.First.transform.position.z - travel) < .00002f,
                "Frozen actor drifts against asphalt: " + kind + " at " + hz);
        }
        Console.WriteLine("FROST PASS: grounded actors and stationary boss at 24/30/60/120 Hz with haste.");
        foreach(int id in new[]{3,4,5,6,7,8,9,10,11,12})
        {
            var game=new ZSRGame(100);
            game.Run.slots[0]=id; game.Run.charges[0]=1;
            if(id==9 || id==12)
            {
                game.UseSlot(0);
                Require(game.Stock(0)==1,"No target should preserve charge");
            }
            game.Spawn(ZombieType.Walker,5);
            game.UseSlot(0);
            Require(game.Stock(0)==0,"One charge per field tool");
            bool acted=id switch
            {
                3=>game.Run.gap==game.Run.MaxGap,4=>game.Run.fire==6,5=>game.First.Frozen,
                6=>game.Run.haste>0,7=>game.Run.turret==10,8=>game.IsShielded,10=>game.Run.robot>0,
                11=>game.combatEffects.Blasts==3,_=>game.Impacts.Count>0
            };
            Require(acted,"Tool effect "+id);
        }
        var boat = new ZSRGame(991);
        boat.Run.events=1;boat.Run.finalRoute=1;
        boat.Rescue();
        Require(boat.Earned==100 && boat.Run.rescued==1 && boat.CurrentNotice.Contains("ЛОДКА"),"boat arrival");
        var van = new ZSRGame(991);
        van.Run.events=1;van.Run.finalRoute=2;
        van.Supply(false);
        Require(van.Earned==0,"delivery without surge");
        van.Supply(true);
        Require(van.Earned==150 && van.CurrentNotice.Contains("ВАКЦИНА"),"clinic delivery");
        Console.WriteLine("STORY CONTACT PASS: rescue, missed surge, successful supply run.");
        var volley=new ZSRGame(50);
        volley.Spawn(ZombieType.Brute,15f);
        volley.GainPower((int)Power.Ice);volley.GainPower((int)Power.Fire);
        int linkedDamage=volley.ModifiedDamage(volley.First,100);
        volley.Run.Tick(4,1,0,4);
        volley.Run.shot=0;
        int baseDamage=volley.ModifiedDamage(volley.First,100);
        Require(Math.Abs(linkedDamage-baseDamage*1.15f)<1f,"volley expiry");
        var g=new ZSRGame(50);
        g.Run.gap=g.Run.MaxGap;
        g.Hero.Health=15;g.GainPower(0);
        Require(!g.Run.Active(Power.Triple) && g.Hero.Health==15,"Refuse fatal trade");
        g.Hero.Health=100;
        for(int i=0;i<10;i++){g.GainPower(i);Require(g.Run.Active((Power)i),"Gate "+i);}
        Require(g.Earned==5*ExpeditionRun.LinkCoins && g.Run.charge==60,"Ten compatible gates, five rewards");
        g.GainPower(0);
        Require(g.Hero.Health==85 && g.Free,"One HP trade, free shots");
        g.Spawn(ZombieType.Brute,10);g.Spawn(ZombieType.Brute,11);
        int ammo=g.Ammo;
        g.Fire(g.First);
        Require(g.Ammo==ammo && g.First.Frozen && g.Impacts.Count>=2,"Combined gate shot");
        g.Run.charge=100;g.Skill();
        Require(g.Run.special==6 && g.Run.charge==0 && g.Ammo==g.Magazine,"Rage");
        g=new ZSRGame(15);
        g.SetLoadout(1,false);g.Run.charge=100;g.Skill();
        Require(g.Run.special==5 && g.Run.Slow(1)<1,"Focus");
        g.BeginFrame(.025f);
        Require(g.SteeringStep>=.02499f && g.FrameStep<.015f,"Focus preserves steering response");
        g.Run.route=Route.LastMag;
        g.GainPower(1);
        Require(!g.Free,"Last magazine cannot be bypassed");
        g.Run.route=Route.Rescue;
        Require(!g.ObjectiveMet(),"Insufficient rescues");
        g.Run.rescued=3;
        Require(g.ObjectiveMet(),"Rescue objective");
        g.Run.route=Route.Hunt;
        Require(!g.ObjectiveMet(),"Hunt clock is not victory");
        for(int i=0;i<3;i++){g.Spawn(ZombieType.Boss,12);g.Last.TakeHit(100000,Vector3.zero);}
        Require(g.ObjectiveMet(),"Three real boss deaths");
        g=new ZSRGame(100);
        foreach(bool recovering in new[]{true,false})
        {
            var encounter=new ZSRGame(100);
            if(recovering)encounter.HurtPlayer(8,ZSRDamageKind.Claw);
            int before=encounter.Hero.Health;
            encounter.SpawnVariant(Strain.Parasite,0,.1f);
            encounter.BeginFrame(1f/60);
            encounter.First.Step();
            Require((encounter.Hero.Health<before)==!recovering && (encounter.Run.parasite>0)==!recovering,
                "Parasite slow must match actual HP loss");
        }
        g=new ZSRGame(100);
        g.SpawnVariant(Strain.Guard,0,7);
        g.SpawnVariant(Strain.Nest,1,7);
        Require(g.Protect(g.Last,30)==20,"Guard covers nest");
        g.Last.TakeHit(100000,Vector3.zero);
        Require(g.Packs==1,"Nest schedules one pack");
        g.SpawnVariant(Strain.Siren,0,6);
        g.BeginFrame(.03f);g.Last.Step();
        Require(g.Packs==2,"Siren calls pack");
        g=new ZSRGame(5);
        g.Spawn(ZombieType.Runner,5);
        g.First.Chill(3);
        for(int i=0;i<40 && g.Live>0;i++){g.BeginFrame(.025f);g.First.Step();}
        Require(g.Hero.Health==200 && g.Live==0,"Stunned attacker must pass and recycle");
        Console.WriteLine("FIELD PASS: 10 tools, 10 gates, skill timers, last magazine, rescue/hunt, guard, nest, siren, freeze and recycling.");
    }
    static void Main()
    {
        CheckRoute();
        CheckField();
        foreach (int level in new[] { 1, 5, 24, 25, 500, 1000 })
        {
            var game = new ZSRGame(level);
            for (int wave = 0; wave < 30; wave++)
            {
                int count = game.Plan.WaveSize(wave);
                for (int slot = 0; slot < count + 2; slot++)
                {
                    int prior = ZSRZombie.Built;
                    game.Prepare();
                    Require(ZSRZombie.Built - prior <= 1 && game.Live == 0 && game.AllParked,
                        "Prefetch instantiated a burst or exposed a target");
                }
                int prepared = ZSRZombie.Built;
                game.StartWave();
                Require(ZSRZombie.Built == prepared && game.Live == count, "Cold rig on prepared wave");
                for (int j=0; j<count; j++)
                {
                    var unit = game.Plan.WaveUnit(wave, j);
                    Require(game.First.Kind == game.PreparedKind(wave,j) && game.First.Alive && game.First.gameObject.active &&
                        Math.Abs(game.First.X - unit.x) < .0001f, "Prefetch reordered the wave");
                    game.RecycleZombie(game.First);
                }
            }
        }
        Console.WriteLine("WARMUP PASS: 180 waves, at most one new rig per preparation, no live targets before spawn, none constructed on prepared spawn frame.");
        CheckCrowdRejection();
        CheckWaveCulling();
        CheckDangerZones();
        CheckAcidCrossings();
        foreach(int hz in new[]{20,30,60,120})
        {
            foreach(int max in new[]{100,115,120,135})
            {
                var crash=new ZSRGame(1000){Armor=.42f};
                crash.Hero.MaxHealth=crash.Hero.Health=max;
                crash.HurtPlayer(8);
                int start=crash.Hero.Health;
                crash.HurtPlayer(0,ZSRDamageKind.Aircraft);
                Require(crash.Hero.Health==Math.Max(0,start-max*4/5),"Aircraft after melee");
            }
            var g=new ZSRGame(1000){Armor=.42f};
            g.HurtPlayer(16,ZSRDamageKind.Acid);
            int after=g.Hero.Health;
            g.TogglePause();
            for(int i=0;i<hz;i++)g.BeginFrame(1f/hz);
            g.TogglePause();
            Require(after==g.Hero.Health,"Pause freezes burn");
            for(int i=1;i<=3*hz;i++)
            {
                int before=g.Hero.Health;
                g.BeginFrame(1f/hz);
                Require((g.Hero.Health<before)==(i%(hz/2)==0),"Acid tick interval");
            }
            Require(g.Hero.Health==200-g.Plan.HitDamage(16,true,.42f) && g.Run.hits==1,"Armour once, one hit");
            g.HurtPlayer(16,ZSRDamageKind.Acid);
            after=g.Hero.Health;
            g.Protect();g.HurtPlayer(0,ZSRDamageKind.Aircraft);
            g.BeginFrame(1f/hz);
            Require(g.Hero.Health==after && g.Run.AcidDamage(4f)==0,"Shield blocks crash and clears acid");
            Console.WriteLine($"DAMAGE PASS {hz} Hz: aircraft, armour, shield, six acid ticks, pause.");
        }
        LastMagazine();
        SideRoutes();
        SpecialCombat();
        CoverAndCrowd();
        foreach (int hz in new[] { 20, 30, 60, 120 })
        {
            CheckWeaponClock(hz);
            CheckSustainedFire(hz);
            CheckNotices(hz);
            var first = Attack(hz, 5, false, false);
            Attack(hz, 5, true, false);
            var late = Attack(hz, 1000, false, false);
            Attack(hz, 1000, true, false);
            Attack(hz, 1000, false, true);
            CheckPools(hz);
            CheckHitStride(hz);
            Melee(hz);
            BossPatterns(hz, 5, false);
            BossPatterns(hz, 10, true);
            BossPatterns(hz, 15, true);
            BossPatterns(hz, 1000, true);
            BossPatterns(hz, 1000, false);
            Console.WriteLine($"BOSS PASS {hz} Hz: 4 patterns x 4 strikes, reinforcement timing, centre/edge escape at walking speed.");
            Console.WriteLine($"MELEE PASS {hz} Hz: five attack peaks within one step of contact, three close spawns with single damage, no adjacent-lane hits, distinct bite/claw cause.");
            float dt = 1f / hz;
            Require(new[] { first.windup, late.windup }.All(t => t >= .42f - .0001f && t <= .42f + dt + .0001f),
                "Bounded wind-up duration");
            Require(new[] { first.flight, late.flight }.All(t => t >= .48f - .0001f && t <= .48f + dt + .0001f),
                "Bounded flight duration");
            Console.WriteLine($"TOXIC PASS {hz} Hz: wind-up {first.windup:F3}s, flight {first.flight:F3}s, 5 scenarios, pause, 6 shot / 44 enemy caps.");
        }
    }
}
