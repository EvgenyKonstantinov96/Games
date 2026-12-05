extern alias engine;
global using Vector3 = engine::UnityEngine.Vector3;
global using DefaultExecutionOrder = engine::UnityEngine.DefaultExecutionOrder;
using RealMath = engine::UnityEngine.Mathf;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using UnityEngine;

// Stand-ins for scene state, clock, renderers, particles and camera noise.
// Per-frame decisions, projectiles and damage queries are compiled from the game.
namespace UnityEngine
{
    class MonoBehaviour {}
    class Transform
    {
        public Vector3 position;
        public Quaternion rotation;
        public int PoseCount { get; private set; }
        public void SetPositionAndRotation(Vector3 point, Quaternion value)
        {
            position = point;
            rotation = value;
            PoseCount++;
        }
    }
    struct Quaternion
    {
        public Vector3 Forward;
        public static Quaternion Euler(float x,float y,float z) => default;
        public static Quaternion LookRotation(Vector3 forward) => new() { Forward = forward.normalized };
    }
    class CameraObserver
    {
        public float aspect = .45f, fieldOfView = 56f;
        public Transform transform = new();
    }
    class GameObject { public Transform transform = new(); public bool activeInHierarchy = true;
        public void SetActive(bool value) => activeInHierarchy = value; }
    static class Object { public static void Destroy(GameObject obj) {} }
    class LineRenderer { public bool enabled; public int positionCount => 6; public void SetPosition(int i,Vector3 position) {} }
    static class Time { public static int frameCount; public static float unscaledTime,unscaledDeltaTime; }
    static class Mathf
    {
        public static float Max(float a,float b) => RealMath.Max(a,b);
        public static int Max(int a,int b) => RealMath.Max(a,b);
        public static float Min(float a,float b) => RealMath.Min(a,b);
        public static int Min(int a,int b) => RealMath.Min(a,b);
        public static float Abs(float x) => RealMath.Abs(x);
        public static float Lerp(float a,float b,float t) => RealMath.Lerp(a,b,t);
        public static float Clamp(float x,float a,float b) => RealMath.Clamp(x,a,b);
        public static int RoundToInt(float x) => RealMath.RoundToInt(x);
        public static float PerlinNoise(float x,float y) => .5f;
        public const float Deg2Rad = RealMath.Deg2Rad, Rad2Deg = RealMath.Rad2Deg;
        public static float Asin(float x) => RealMath.Asin(x);
        public static float Atan(float x) => RealMath.Atan(x);
        public static float Atan2(float a, float b) => RealMath.Atan2(a, b);
        public static float Cos(float x) => RealMath.Cos(x);
        public static float Exp(float x) => RealMath.Exp(x);
        public static float Sin(float x) => RealMath.Sin(x);
        public static float Sqrt(float x) => RealMath.Sqrt(x);
        public static float Tan(float x) => RealMath.Tan(x);
    }
}

namespace ZombieSurvivalRun
{
    enum ZSRDamageKind { Acid }
    class HeroState { public int Health = 5; public Transform transform = new();
        public float PositionX => transform.position.x;
        public Vector3 ItemOrigin => transform.position + new Vector3(0,1.35f,.3f); }
    class ZSRZombie
    {
        public GameObject gameObject = new(); public Transform transform => gameObject.transform;
        public Vector3 AimPoint => transform.position + Vector3.up;
        public float DistanceZ => 0f; public Vector3 TravelVelocity => Vector3.zero;
        public bool Alive = true; public int Hits;
        public void TakeHit(int damage,Vector3 at) { Hits++; Alive = false; }
    }
    class Music { public void Mix(int state,float time) {} }
    class Audio { public void PlayOneShot(object clip,float volume) {} }
    static class ZSRCombatArt { public static object Surface => null; }
    static class ZSRVisuals
    {
        public static object OrangeGlow => null;
        public static GameObject MeshPart(string model,string name,Transform parent,Vector3 at,Vector3 scale,object material) => new();
        public static void Sphere(string name,Transform parent,Vector3 at,Vector3 scale,object material) {}
    }
    partial class ZSRCombatEffects
    {
        public int Explosions,SpitImpacts; public Vector3 LastExplosion;
        public LineRenderer GrenadeTrail(Transform t) => new();
        public void Explode(Vector3 at,float radius,float ratio)
        { ZSRGame.Instance.Events.Add("grenade"); Explosions++; LastExplosion = at; }
        void ToxicBurst(Vector3 at) { ZSRGame.Instance.Events.Add("acid"); SpitImpacts++; }
        public void ArmFinalSpit(float step,float speed,float x)
        {
            spits[0] = new SpitSlot { Line=new LineRenderer{enabled=true}, Mark=new LineRenderer{enabled=true},
                Landing=new Vector3(x,.16f,SpitSeconds*speed), From=new Vector3(x,1f,2f),
                HalfDepth=.16f, Age=SpitSeconds-step*.5f, Scroll=(SpitSeconds-step*.5f)*speed,
                LaunchFrame=Time.frameCount-1 };
        }
    }

    partial class ZSRGame
    {
        internal static ZSRGame Instance;
        internal readonly List<string> Events = new();
        internal readonly HeroState Hero = new();
        readonly List<ZSRZombie> enemies = new();
        readonly List<ZSRGrenadeFlight> grenadesInFlight = new();
        readonly ZSRCombatEffects combatEffects = new();
        readonly Audio audioSource = new(); readonly object boomAudio = new();
        readonly Music music = new();
        bool IsRunning = true, IsBossLevel, bossSpawned;
        ZSRZombie boss;
        bool BossAlive => boss != null && boss.Alive;
        float LevelLength=5, Elapsed, FrameStep=.05f, PavementSpeed=2f, DepthRatio=.17f, shake;
        (bool unused,float BossOvertime) Plan = (false,2f);
        int State => IsRunning ? 1 : 0;
        readonly CameraObserver camera3D = new();
        (float Scale, bool unused) pace = (1f, false);
        float runCameraX;
        int cameraFrames => camera3D.transform.PoseCount;
        int finishes;
        bool victory;
        void Notify(string message,float seconds) {}
        ZSRZombie FindTarget() => null;
        void Finish(bool win) { Events.Add("finish"); victory = win; IsRunning=false; finishes++; }
        public void HurtPlayer(int damage,ZSRDamageKind kind,float x) => Hero.Health=Math.Max(0,Hero.Health-damage);
        static void Need(bool condition,string detail) { if (!condition) throw new Exception(detail); }

        public bool isActiveAndEnabled = true;
        readonly ZSRRunFrame dispatch = new();
        static readonly MethodInfo LateCallback = typeof(ZSRRunFrame).GetMethod("LateUpdate",
            BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly int resultOrder = (int)typeof(ZSRRunFrame).GetCustomAttributesData()
            .Single(attribute => attribute.AttributeType == typeof(DefaultExecutionOrder)).ConstructorArguments[0].Value;

        void EndStep(Action obstacleContact = null)
        {
            Time.frameCount++;
            Time.unscaledTime+=FrameStep;
            Time.unscaledDeltaTime=FrameStep;
            var dispatchCall = LateCallback.CreateDelegate<Action>(dispatch);
            // Register in reverse order. The production component's actual attribute,
            // not our insertion order, must put final damage before the result.
            var callbacks = new (int order,Action callback)[] {
                (resultOrder,dispatchCall),
                (CallbackOrders.ZSRObstacle,() => { if (IsRunning) obstacleContact?.Invoke(); })
            };
            foreach (var callback in callbacks.OrderBy(entry => entry.order)) callback.callback();
        }

        static ZSRGame NewGame()
        {
            var g=new ZSRGame();
            Instance=g;
            g.dispatch.Bind(g);
            return g;
        }

        static void CheckFinalHits()
        {
            foreach (bool bossRoom in new[] { false,true })
            foreach (bool contact in new[] { false,true })
            foreach (bool acidHits in new[] { false,true })
            {
                var g=NewGame(); g.IsBossLevel=bossRoom; g.bossSpawned=true;
                g.Elapsed=g.LevelLength;
                g.combatEffects.ArmFinalSpit(g.FrameStep,g.PavementSpeed,acidHits?0:3f);
                g.EndStep(() => { if (contact) g.Hero.Health=0; });
                Need(g.combatEffects.SpitImpacts==1 && g.finishes==1 && g.cameraFrames==0, "End-of-frame dispatch");
                Need(g.victory==(!contact && !acidHits), "Fatal final contact/spit did not precede victory");
                g.EndStep();
                Need(g.finishes==1 && g.combatEffects.SpitImpacts==1, "Inactive run advanced twice");
            }
            foreach (bool spawned in new[] { false,true })
            {
                var g=NewGame(); g.IsBossLevel=true; g.bossSpawned=spawned;
                if (spawned) g.boss=new ZSRZombie();
                g.Elapsed=g.LevelLength; g.EndStep();
                Need(g.IsRunning && g.cameraFrames==1, "Missing/living boss won at base timeout");
                g.Elapsed=g.LevelLength+g.Plan.BossOvertime; g.EndStep();
                Need(g.finishes==1 && !g.victory, "Living or missing boss passed overtime");
            }
        }

        static void CheckMovingGrenade(int fps, bool simultaneousAcid)
        {
            var g=NewGame(); g.FrameStep=1f/fps;
            g.IsBossLevel=true; g.bossSpawned=true;
            var entering=new ZSRZombie(); var leaving=new ZSRZombie();
            g.boss=entering; g.enemies.Add(entering); g.enemies.Add(leaving);
            var hand=g.Hero.ItemOrigin;
            var flight=new ZSRGrenadeFlight(new Transform(),g.combatEffects,hand,1,g.DepthRatio);
            g.grenadesInFlight.Add(flight);
            // Empty-lane throw has the shipped 22-course-unit presentation time.
            float duration=Mathf.Clamp(.44f+new Vector3(0,hand.y-.12f,22f).magnitude*.008f,.52f,.81f);
            float impactTime=.22f+duration;
            g.LevelLength=impactTime;
            float landingZ=Mathf.Max(.75f, hand.z+22f*g.DepthRatio-g.PavementSpeed*duration);
            float rim=GrenadeRadius(1)*g.DepthRatio;
            float start=landingZ+rim;
            float t=0f;
            int steps=0;
            while (g.IsRunning && t < impactTime+g.FrameStep)
            {
                bool shouldLand = t < impactTime && t+g.FrameStep >= impactTime;
                // Two tangent paths bracket the moving boundary. On the final
                // actor Update the boss enters the ellipse while its neighbour exits.
                entering.transform.position=new Vector3(0,0,start+(shouldLand?-.018f:.018f));
                leaving.transform.position=new Vector3(0,0,start+(shouldLand?.018f:-.018f));
                if (shouldLand && simultaneousAcid) g.combatEffects.ArmFinalSpit(g.FrameStep,g.PavementSpeed,0f);
                t+=g.FrameStep; steps++; g.Elapsed=t; g.EndStep();
                if (t+.000001f<impactTime)
                    Need(g.combatEffects.Explosions==0 && g.grenadesInFlight.Count==1 && g.IsRunning,
                         "A flight advanced more than once or finished prematurely");
            }
            Need(Math.Abs(steps-(int)Math.Ceiling(impactTime*fps))<=1 && Math.Abs(g.combatEffects.LastExplosion.z-landingZ)<.0002f,
                 $"Wrong number of flight steps/endpoint at {fps} Hz");
            Need(g.finishes==1 && g.victory==!simultaneousAcid && entering.Hits==1 && leaving.Hits==0, "Explosion sampled prior actor positions or adjudicated late");
            string expected = simultaneousAcid ? "grenade,acid,finish" : "grenade,finish";
            Need(string.Join(",",g.Events)==expected,"Wrong ordering of last-frame impacts and result");
            Need(g.combatEffects.Explosions==1 && g.grenadesInFlight.Count==0,"Grenade impact was repeated");
        }

        static void CheckHitchDebt()
        {
            // A 140 ms frame would lose 90 ms with the old clamp. Repay the
            // difference on later frames while giving contacts one bounded tick.
            foreach (int hz in new[] { 30, 60, 120 })
            {
                ZSRFrameClock clock = default;
                var game = NewGame();
                float regular = 1f / hz;
                float rendered = 0f;
                for (int frameIndex = 0; frameIndex < hz; frameIndex++)
                {
                    float delta = frameIndex is 1 or 5 ? .14f : regular;
                    rendered += delta;
                    game.FrameStep = clock.Advance(delta);
                    Need(game.FrameStep > 0f && game.FrameStep <= .050001f, "Hitch exceeded contact step cap");
                    Need(game.FrameStep <= delta * 1.25f + .000001f, "Recovery ran the scene too fast for this render frame");
                    game.Elapsed += game.FrameStep;
                    game.EndStep();
                }
                Need(Math.Abs(game.Elapsed - rendered) < .00001f && game.cameraFrames == hz,
                    $"Hitch time lost or duplicate late callback at {hz} Hz");
                // Zero scaled time cannot consume debt. A new play session must
                // start with its own frame budget instead of borrowing the old one.
                Need(clock.Advance(.14f) == .05f && clock.Advance(0f) == 0f,
                    "Stopped simulation advanced with debt");
                game.FrameStep = 0f;
                game.Elapsed = game.LevelLength;
                game.EndStep();
                Need(game.finishes == 0, "A zero-step frame adjudicated stale contacts");
                Need(clock.Advance(regular) > regular, "Zero-time frame cleared the running debt");
                clock = default;
                Need(clock.Step == 0f && Math.Abs(clock.Advance(regular) - regular) < .000001f,
                    "Reset carried stale step/debt into the next play session");
            }
            ZSRFrameClock saturated = default;
            for (int i = 0; i < 12; i++) Need(saturated.Advance(.4f) == .05f, "Unbounded stall catch-up");
            float fast = saturated.Advance(.006f);
            Need(Math.Abs(fast - .0075f) < .000001f, "A quick recovery frame stepped the gait more than 25% ahead");
            float recovered = 0f;
            for (int i = 0; i < 90; i++) recovered += saturated.Advance(1f / 60f);
            Need(Math.Abs((fast + recovered) - (.006f + 1.5f + .25f)) < .00001f, "Debt did not saturate at the quarter-second budget");
            Console.WriteLine("CLOCK PASS: paired 140 ms hitches at 30/60/120 Hz conserve their short debt within 50 ms steps and 25% relative recovery, including a 6 ms follow-up; one late callback per render frame.");
        }

        static Vector3 Project(CameraObserver camera, Vector3 point)
        {
            Vector3 forward = camera.transform.rotation.Forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 up = Vector3.Cross(forward, right);
            Vector3 ray = point - camera.transform.position;
            float depth = Vector3.Dot(ray, forward);
            float halfHeight = depth * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
            return new Vector3(Vector3.Dot(ray, right) / (halfHeight * camera.aspect),
                Vector3.Dot(ray, up) / halfHeight, 0f);
        }

        static void CheckRunCamera()
        {
            float maxAnchorError = 0f, maxLag = 0f;
            foreach (float aspect in new[] { 390f / 844, 1080f / 2400, 414f / 1000, 16f / 9 })
            foreach (float scale in new[] { .248f, 1f, 1.18f })
            foreach (int hz in new[] { 20, 30, 60, 120, 0 })
            {
                var game = NewGame();
                var reference = NewGame();
                game.camera3D.aspect = reference.camera3D.aspect = aspect;
                game.pace.Scale = reference.pace.Scale = scale;
                game.FrameRunCamera(0f);
                float elapsed = 0f, previousX = 0f;
                bool settledWhileReleased = false;
                for (int i = 0; i < 240; i++)
                {
                    float dt = hz == 0 ? (i % 2 == 0 ? 1f / 20f : 1f / 120f) : 1f / hz;
                    elapsed += dt;
                    float x = elapsed <= .45f ? elapsed * 6.2f : elapsed <= .9f ? 2.79f :
                        Math.Max(-4.3f, 2.79f - (elapsed - .9f) * 6.2f);
                    float shake = i % 2 == 0 ? .022f : -.022f;
                    game.FrameRunCamera(x, shake, dt);
                    reference.FrameRunCamera(x, shake);
                    var anchor = new Vector3(x, RunCameraAnchorHeight, 0f);
                    float error = (Project(game.camera3D, anchor) - Project(reference.camera3D, anchor)).magnitude;
                    float lag = Mathf.Abs(game.runCameraX - reference.runCameraX);
                    maxAnchorError = Math.Max(maxAnchorError, error);
                    maxLag = Math.Max(maxLag, lag);
                    Need(error < .00001f && lag <= RunCameraMaximumLag + .00001f &&
                        game.camera3D.fieldOfView == reference.camera3D.fieldOfView,
                        "Camera altered the anchor, pace framing, or lag bound.");
                    if (elapsed > .5f && elapsed < .8f && Mathf.Abs(game.runCameraX - previousX) > .0001f)
                        settledWhileReleased = true;
                    previousX = game.runCameraX;
                }
                Need(settledWhileReleased, "No camera smoothing during a released lane hold.");
                game.FrameRunCamera(0f);
                Need(game.camera3D.transform.position.x == 0f && game.runCameraX == 0f, "Camera kept its lag on restart.");
            }
            Console.WriteLine($"CAMERA PASS: 60 aspect/pace/frame-sequence routes, reversal and release; max anchor NDC error {maxAnchorError:G5}, max lag {maxLag:F3} m, preserved FOV and reset. Managed projection, no native rendering.");
        }

        public static void Main()
        {
            foreach (int order in new[] { CallbackOrders.ZSRPickup,CallbackOrders.ZSRBonusGate,
                                          CallbackOrders.ZSRObstacle,CallbackOrders.ZSRBundledCharacter })
                Need(order < resultOrder, "Run completed before contacts and posed anchors");
            Need(resultOrder < CallbackOrders.ZSRCombatEffects, "Carried effects ran before the result");
            var inactive=NewGame();
            inactive.Elapsed=inactive.LevelLength;
            inactive.isActiveAndEnabled=false;
            inactive.EndStep();
            Need(inactive.finishes==0, "Disabled owner dispatched a frame");
            inactive.isActiveAndEnabled=true;
            inactive.dispatch.Bind(null);
            inactive.EndStep();
            Need(inactive.finishes==0, "Unbound component dispatched a frame");
            CheckHitchDebt();
            CheckRunCamera();
            CheckFinalHits();
            foreach (int fps in new[] { 20,30,60,120 })
                foreach (bool simultaneous in new[] { false,true }) CheckMovingGrenade(fps,simultaneous);
            Console.WriteLine("FRAME COMPLETION PASS: actual ZSRRunFrame.LateUpdate (order 30), LateRunFrame, CompleteRunFrame, grenade flight/tick/detonation and toxic TickSpits with scene observers. Inactive/unbound owners skip dispatch; default-order contacts precede results and order-40 effects follow. Eight finish/contact/acid combinations, missing/living boss overtime, and one grenade advance at 20/30/60/120 Hz; moving targets enter/leave the real blast boundary before the last-frame boss outcome; a simultaneous fatal spit overrides the boss kill. Managed test, no PlayMode.");
        }
    }
}
