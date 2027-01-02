extern alias engine;
global using Color = engine::UnityEngine.Color;
global using Vector2 = engine::UnityEngine.Vector2;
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
        public Vector3 position, localPosition;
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
        float ratio = .45f, fov = 56f;
        public int AspectReads, FovWrites;
        public float aspect { get { AspectReads++; return ratio; } set => ratio = value; }
        public float fieldOfView { get => fov; set { fov = value; FovWrites++; } }
        public Transform transform = new();
    }
    class GameObject { public Transform transform = new(); public bool activeInHierarchy = true;
        public void SetActive(bool value) => activeInHierarchy = value; }
    static class Object { public static void Destroy(GameObject obj) {} }
    class LineRenderer { public bool enabled; public int positionCount => 6; public void SetPosition(int i,Vector3 position) {} }
    static class Time { public static int frameCount; public static float unscaledTime,unscaledDeltaTime,deltaTime; }
    static class Mathf
    {
        public static float Max(float a,float b) => RealMath.Max(a,b);
        public static int Max(int a,int b) => RealMath.Max(a,b);
        public static float Min(float a,float b) => RealMath.Min(a,b);
        public static int Min(int a,int b) => RealMath.Min(a,b);
        public static float Abs(float x) => RealMath.Abs(x);
        public static float Lerp(float a,float b,float t) => RealMath.Lerp(a,b,t);
        public static float MoveTowards(float a,float b,float delta) => RealMath.MoveTowards(a,b,delta);
        public static float InverseLerp(float a,float b,float value) => RealMath.InverseLerp(a,b,value);
        public static float SmoothStep(float a,float b,float value) => RealMath.SmoothStep(a,b,value);
        public static float Clamp01(float x) => RealMath.Clamp01(x);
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
    partial class HeroState { public int Health = 5; public Transform transform = new();
        readonly GameObject model = new();
        ZSRRunnerPresentation presentation;
        float VisibleTravelX;
        internal float Show(float x, float dt)
        {
            transform.position = Vector3.right * x;
            PresentRunner(dt);
            return x + model.transform.localPosition.x;
        }
        public float PositionX => transform.position.x;
        public float PreviousX => PositionX;
        public Vector3 VisualFeet => transform.position + model.transform.localPosition;
        public Vector3 ItemOrigin => transform.position + new Vector3(0,1.35f,.3f); }
    class ZSRZombie
    {
        public GameObject gameObject = new(); public Transform transform => gameObject.transform;
        public Vector3 AimPoint => transform.position + Vector3.up;
        public float DistanceZ => 0f; public Vector3 TravelVelocity => Vector3.zero;
        public bool Alive = true; public int Hits;
        public void TakeBlast(int damage,Vector3 at,float pressure) => TakeHit(damage,at);
        public void TakeHit(int damage,Vector3 at) { Hits++; Alive = false; }
    }
    class Music { public void Mix(int state,float time,bool speaking) {} }
    class Radio { public bool Speaking => false; }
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
        sealed class DangerZone
        {
            public void Show(Vector3 center,float w,float d,float t,bool acid,Color ink) {}
            public void Hide() {}
        }
        public int Explosions,SpitImpacts; public Vector3 LastExplosion;
        public Vector3 ShieldAnchor;
        public int ShieldUpdates;
        public void UpdateShield(float dt, float seconds, Vector3 feet)
        {
            if (seconds > 0f) { ShieldUpdates++; ShieldAnchor = feet; }
        }
        public LineRenderer GrenadeTrail(Transform t) => new();
        public void Explode(Vector3 at,float radius,float ratio)
        { ZSRGame.Instance.Events.Add("grenade"); Explosions++; LastExplosion = at; }
        void ToxicBurst(Vector3 at) { ZSRGame.Instance.Events.Add("acid"); SpitImpacts++; }
        public void ArmFinalSpit(float step,float speed,float x)
        {
            spits[0] = new SpitSlot { Line=new LineRenderer{enabled=true}, Mark=new DangerZone(),
                Landing=new Vector3(x,.16f,SpitSeconds*speed), From=new Vector3(x,1f,2f),
                HalfDepth=.16f, Age=SpitSeconds-step*.5f, Scroll=(SpitSeconds-step*.5f)*speed,
                LaunchFrame=Time.frameCount-1 };
        }
    }

    partial class ZSRGame
    {
        float SteeringStep=>FrameStep;
        // Field methods and the actual deadline are exercised by ToxicSpitProbe.
        void CompleteFieldFrame(float dt) {}
        bool ModeClear()=>true;
        bool HuntComplete()=>false;

        internal static ZSRGame Instance;
        internal readonly List<string> Events = new();
        internal readonly HeroState Hero = new();
        readonly List<ZSRZombie> enemies = new();
        readonly List<ZSRGrenadeFlight> grenadesInFlight = new();
        readonly ZSRCombatEffects combatEffects = new();
        readonly Audio audioSource = new(); readonly object boomAudio = new();
        readonly Music music = new();
        readonly Radio radio = new();
        bool IsRunning = true, IsBossLevel, bossSpawned;
        ZSRZombie boss;
        bool BossAlive => boss != null && boss.Alive;
        float LevelLength=5, Elapsed, FrameStep=.05f, PavementSpeed=2f, DepthRatio=.17f;
        (bool unused,float BossOvertime) Plan = (false,2f);
        int State => IsRunning ? 1 : 0;
        readonly CameraObserver camera3D = new();
        (float Scale, bool unused) pace = (1f, false);
        internal float SurgeStrength => Mathf.Clamp01((pace.Scale - 1f) / (ZSRRunPace.SurgeScale - 1f));
        float shieldTimer;
        int cameraFrames => camera3D.AspectReads;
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
            Time.deltaTime=Time.unscaledDeltaTime=FrameStep;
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

        static void CheckShieldAnchor()
        {
            var game = NewGame();
            game.shieldTimer = 2f;
            int frames = 0;
            foreach (float x in new[] { .08f, .27f, .49f, .31f, .08f, -.14f, -.14f })
            {
                float visible = game.Hero.Show(x, 1f / 30f);
                game.LateRunFrame();
                Need(game.combatEffects.ShieldUpdates == ++frames &&
                    Math.Abs(game.combatEffects.ShieldAnchor.x - visible) < .00001f,
                    "Shield lagged behind the rendered hero");
            }
            Console.WriteLine("SHIELD PASS: one visible-model anchor per frame through reversal and release.");
        }

        static void CheckVisibleRunner()
        {
            bool trace = Environment.GetEnvironmentVariable("ZSR_TRACE_STEERING") == "1";
            float afterRelease = 0f, peakReturn = 0f, peakStep = 0f, maxOffset = 0f, return30 = 0f;
            foreach (int hz in new[] { 20, 30, 60, 120 })
            foreach (float sign in new[] { -1f, 1f })
            foreach (float scale in new[] { ZSRRunPace.WalkScale, 1f, ZSRRunPace.SurgeScale })
            foreach (bool reverse in new[] { false, true })
            {
                var game = NewGame();
                game.camera3D.aspect = 390f / 844f;
                game.pace.Scale = scale;
                game.FrameRunCamera(0f);
                float step = 1f / hz;
                float x = 0f, velocity = 0f, last = 0f, maximum = float.MinValue;
                float atRelease = 0f, stop = 0f;
                bool returning = false;
                int press = hz * 3 / 10;
                int release = reverse ? 2 * press : press;
                for (int i = 0; i < release + hz / 2; i++)
                {
                    if (i == release)
                    {
                        stop = x;
                        maximum = atRelease = last;
                    }
                    float input = i < press ? sign : i < release ? -sign : 0f;
                    x = ZSRHeroGait.MoveHeldLaterally(x, input, ref velocity, ZSRHeroGait.LateralLimit(scale), step, 4.3f);
                    float visible = game.Hero.Show(x, step);
                    game.FrameRunCamera(x, step);
                    float px = Project(game.camera3D, new Vector3(visible, 1.2f, 0f)).x * 195f * sign;
                    if (trace && hz == 30 && scale == 1f && sign > 0f)
                        Console.WriteLine(FormattableString.Invariant(
                            $"STEER {(reverse ? "reverse" : "release")} {i + 1} {x:F5} {visible:F5} {px:F4}"));
                    maxOffset = Math.Max(maxOffset, Math.Abs(visible - x));
                    if (hz == 30 && reverse && i >= press && i < release)
                        peakStep = Math.Max(peakStep, Math.Abs(px - last));
                    if (i >= release)
                    {
                        Need(x == stop, "Gameplay position drifted on release");
                        if (!reverse)
                        {
                            maximum = Math.Max(maximum, px);
                            if (px < last - .01f) returning = true;
                            if (returning) Need(px <= last + .01f, "Visible runner oscillated during release");
                            if (hz >= 30)
                            {
                                peakReturn = Math.Max(peakReturn, maximum - px);
                                afterRelease = Math.Max(afterRelease, maximum - atRelease);
                            }
                            if (hz == 30 && scale == 1f) return30 = atRelease - px;
                        }
                    }
                    last = px;
                }
            }
            Console.WriteLine($"VISIBLE RUNNER 390x844: 300ms release-to-rest at 30 Hz {return30:F2}px; " +
                $"release-to-peak {afterRelease:F2}px; max peak-to-rest at 30–120 Hz {peakReturn:F2}px; reversal at 30 Hz {peakStep:F2}px/frame; offset {maxOffset:F3}m.");
            Need(afterRelease <= 4f && peakReturn <= .15f && peakStep <= 10f && maxOffset <= .26f, "Excessive runner rebound, reversal step or visual lag");
        }

        // A tap shorter than the follow time still needs to move in the
        // requested direction, then settle without a second bounce.
        static void CheckTaps()
        {
            float worst = 0f;
            int count = 0;
            foreach (int hz in new[] { 30, 60, 120 })
            foreach (int held in new[] { 1, 2 })
            foreach (int sign in new[] { -1, 1 })
            foreach (float scale in new[] { ZSRRunPace.WalkScale, 1f, ZSRRunPace.SurgeScale })
            {
                var game = NewGame();
                game.camera3D.aspect = 390f / 844f;
                game.pace.Scale = scale;
                game.FrameRunCamera(0f);
                float step = 1f / hz, x = 0f, velocity = 0f, peak = 0f, last = 0f;
                bool returning = false;
                for (int i = 0; i < held + hz / 2; i++)
                {
                    float previous = x;
                    x = ZSRHeroGait.MoveHeldLaterally(x, i < held ? sign : 0f, ref velocity,
                        ZSRHeroGait.LateralLimit(scale), step, 4.3f);
                    Need(i < held ? (x - previous) * sign > 0f : x == previous, "Late or missed tap");
                    float visible = game.Hero.Show(x, step);
                    game.FrameRunCamera(x, step);
                    float px = Project(game.camera3D, new Vector3(visible, 1.2f, 0f)).x * 195f * sign;
                    Need(px > 0f, "Tap initially moved the body the wrong way");
                    peak = Math.Max(peak, px);
                    if (px < last - .01f) returning = true;
                    if (returning) Need(px <= last + .01f, "Repeated tap rebound");
                    last = px;
                }
                Need(Math.Abs(game.CameraX - x * RunCameraFollow) < .00001f &&
                    Math.Abs(game.Hero.VisualFeet.x - x) < .00001f, "Unsettled tap");
                worst = Math.Max(worst, peak - last);
                count++;
            }
            Need(worst <= .08f, "Short tap moved the camera too far after release");
            Console.WriteLine($"TAPS: {count} routes of one/two frames, 30/60/120 Hz, both directions and all paces. Max peak-to-rest {worst:F3}px.");
        }

        static void CheckFollowResponse()
        {
            // A positive hold can't send the model or the camera backwards.
            // Sweep one-frame taps as well as a sustained sidestep; the two
            // filters have different weights but must be monotone on their own.
            int samples = 0;
            foreach (bool camera in new[] { false, true })
            foreach (float sign in new[] { -1f, 1f })
            foreach (int hz in new[] { 20, 30, 60, 90, 120, 144, 240 })
            foreach (int held in new[] { 1, 2, hz / 3, hz / 2 })
            {
                var response = new ZSRRunnerPresentation();
                float x = 0f, dt = 1f / hz;
                for (int i = 0; i < held + hz / 2; i++)
                {
                    if (i < held) x = sign * Math.Min(4.3f, Math.Abs(x) + 8.7f * dt);
                    float before = response.X;
                    float now = response.Advance(x, dt, camera);
                    Need((now - before) * sign >= -.000005f && (x - now) * sign >= -.000005f &&
                        response.Velocity * sign >= -.001f && Math.Abs(response.Velocity) <= 8.701f,
                        "Non-monotone following or speed overshoot on a single hold");
                    samples++;
                }
                Need(response.X == x && response.Velocity == 0f, $"Follow filter must settle exactly at {hz}Hz, held {held}, camera={camera}, delta={response.X-x}, v={response.Velocity}");
            }
            Console.WriteLine($"FOLLOW PASS: {samples} monotone steps, both signs, camera and hero, 20–240 Hz.");
        }

        // Alternating short holds are especially sensitive to leftover velocity.
        // Drive the actual input integrator, pace changes, model and camera together.
        static void CheckRepeatedCuts()
        {
            int routes=0;
            float maxAcceleration=0f, maxSeparation=0f;
            float[] varied={1f/120,1f/40,1f/60,.014f,.14f,.006f,1f/60,.021f};
            foreach(int hz in new[]{20,30,60,120,0})
            foreach(var mode in new[]{ZSRPace.Run,ZSRPace.Walk,ZSRPace.Surge})
            foreach(int first in new[]{-1,1})
            foreach(float hold in new[]{.1f,.2f})
            {
                var game=NewGame();
                game.camera3D.aspect=390f/844f;
                game.FrameRunCamera(0f);
                var pace=new ZSRRunPace();
                if(mode!=ZSRPace.Run) Need(pace.TryChange(mode),"Pace did not start");
                var clock=new ZSRFrameClock();
                float x=0f, velocity=0f, lastPixel=0f, lastVelocity=0f, elapsed=0f, priorDt=0f;
                for (int i=0; elapsed<3.5f; i++)
                {
                    float frame=hz>0?1f/hz:varied[i%varied.Length];
                    float dt=clock.Advance(frame);
                    float inputStep=Math.Min(dt,frame);
                    pace.Advance(dt);
                    game.pace.Scale=pace.Scale;
                    int cut=(int)((elapsed+.00001f)/hold);
                    int input=elapsed>=2.8f || cut%5==4 ? 0 : (cut%2==0?first:-first);
                    float previous=x;
                    x=ZSRHeroGait.MoveHeldLaterally(x,input,ref velocity,ZSRHeroGait.LateralLimit(pace.Scale),inputStep,4.3f);
                    Need(input==0 ? x==previous : (x-previous)*input>=0f,"Carried the last command across a release or reversal");
                    float visible=game.Hero.Show(x,inputStep);
                    game.FrameRunCamera(x, inputStep);
                    float px=Project(game.camera3D,new Vector3(visible,1.2f,0f)).x*195f;
                    float speed=(px-lastPixel)/inputStep;
                    if (i>0) maxAcceleration=Math.Max(maxAcceleration,Math.Abs(speed-lastVelocity)*2f/(priorDt+inputStep));
                    maxSeparation=Math.Max(maxSeparation,Math.Abs(visible-x));
                    lastPixel=px; lastVelocity=speed; priorDt=inputStep; elapsed+=frame;
                }
                Need(Math.Abs(game.CameraX-x*RunCameraFollow)<.0001f && Math.Abs(game.CameraVelocity)<.001f &&
                    Math.Abs(game.Hero.VisualFeet.x-x)<.0001f, "Repeated cuts did not settle");
                routes++;
            }
            Console.WriteLine($"CUTS: {routes} coupled routes, 100/200 ms holds, normal, walk and surge, 20–120 Hz and stalls. Peak {maxAcceleration:F0}px/s², offset {maxSeparation:F4}m.");
            Need(maxSeparation<=.26f && maxAcceleration<12000f, "A repeated cut exceeded the contact or acceleration budget");
        }

        static void CheckRunCamera()
        {
            var skyline = new Vector3(0f, 6f, 80f);
            var pavementMark = new Vector3(4.6f, 0f, 5f);
            float maxHeroX = 0f, maxSkySpeed = 0f, maxSkyAcceleration = 0f, maxRoadAcceleration = 0f;
            float skyStep30 = 0f, maxBodyAcceleration = 0f;
            foreach (float aspect in new[] { 390f / 844, 1080f / 2400, 414f / 1000, 16f / 9 })
            foreach (float scale in new[] { ZSRRunPace.WalkScale, 1f, ZSRRunPace.SurgeScale })
            foreach (int hz in new[] { 20, 30, 60, 120, 0 })
            {
                var game = NewGame();
                game.camera3D.aspect = aspect;
                game.pace.Scale = scale;
                foreach (float edge in new[] { -4.3f, 4.3f })
                {
                    game.FrameRunCamera(edge);
                    Need(Math.Abs(Project(game.camera3D, new Vector3(-4.98f, .72f, 20f)).x) < .98f &&
                        Math.Abs(Project(game.camera3D, new Vector3(4.98f, .72f, 20f)).x) < .98f,
                        "Settled camera clipped the road ahead at a lane edge.");
                }
                game.FrameRunCamera(0f);
                float pixelsPerNdc = 422f * aspect;
                float lastSky = Project(game.camera3D, skyline).x;
                float lastRoad = Project(game.camera3D, pavementMark).x;
                float lastSkyVelocity = 0f, lastRoadVelocity = 0f, lastDt = 0f;
                float lastBody = 0f, lastBodyVelocity = 0f;
                float x = 0f, velocity = 0f, elapsed = 0f;
                float speed = ZSRHeroGait.LateralLimit(scale);
                for (int i = 0; elapsed < 3.25f; i++)
                {
                    float dt = hz == 0 ? (i % 2 == 0 ? 1f / 20f : 1f / 120f) : 1f / hz;
                    float input = elapsed < .34f ? 1f : elapsed < .68f ? -1f : elapsed < .96f ? 0f :
                        elapsed < 2.04f ? 1f : elapsed < 2.5f ? -1f : 0f;
                    float before = x;
                    x = ZSRHeroGait.MoveHeldLaterally(x, input, ref velocity, speed, dt, 4.3f);
                    elapsed += dt;
                    game.FrameRunCamera(x, dt);
                    float visible = game.Hero.Show(x, dt);
                    Need(Math.Abs(visible - x) <= .27f, "Rendered runner left the permitted contact envelope.");
                    float body = Project(game.camera3D, new Vector3(visible, 1.2f, 0f)).x;
                    float bodyVelocity = (body - lastBody) * pixelsPerNdc / dt;
                    maxHeroX = Math.Max(maxHeroX, Math.Abs(body));
                    Need(input != 0f || x == before, "Hero drifted during a released camera follow.");
                    float sky = Project(game.camera3D, skyline).x;
                    float road = Project(game.camera3D, pavementMark).x;
                    float step = (sky - lastSky) * pixelsPerNdc;
                    float skyVelocity = step / dt, roadVelocity = (road - lastRoad) * pixelsPerNdc / dt;
                    if (hz == 30) skyStep30 = Math.Max(skyStep30, Math.Abs(step));
                    maxSkySpeed = Math.Max(maxSkySpeed, Math.Abs(skyVelocity));
                    if (lastDt > 0f)
                    {
                        float interval = (dt + lastDt) * .5f;
                        maxBodyAcceleration = Math.Max(maxBodyAcceleration, Math.Abs(bodyVelocity - lastBodyVelocity) / interval);
                        maxSkyAcceleration = Math.Max(maxSkyAcceleration, Math.Abs(skyVelocity - lastSkyVelocity) / interval);
                        maxRoadAcceleration = Math.Max(maxRoadAcceleration, Math.Abs(roadVelocity - lastRoadVelocity) / interval);
                    }
                    lastBody = body;
                    lastBodyVelocity = bodyVelocity;
                    lastSky = sky;
                    lastRoad = road;
                    lastSkyVelocity = skyVelocity;
                    lastRoadVelocity = roadVelocity;
                    lastDt = dt;
                }
                Need(Math.Abs(game.CameraX - x * RunCameraFollow) < .001f, "Camera did not settle after release.");
                game.FrameRunCamera(0f);
                Need(game.camera3D.transform.position.x == 0f && game.CameraX == 0f && game.CameraVelocity == 0f,
                    "Camera kept momentum on restart.");
            }
            Console.WriteLine($"CAMERA PROJECTION: hero |NDC X| {maxHeroX:F3}, far skyline step at 30 Hz {skyStep30:F2}px; skyline speed {maxSkySpeed:F1}px/s; peak skyline/road acceleration {maxSkyAcceleration:F0}/{maxRoadAcceleration:F0}px/s².");
            Console.WriteLine($"PROJECTED BODY: peak acceleration {maxBodyAcceleration:F0}px/s² at 844px reference height.");
            Need(maxBodyAcceleration < 11500f, "A direction change made the runner jump relative to the camera.");
            Need(maxHeroX < .84f, "Hero approached the unsafe edge of the portrait camera.");
            Need(skyStep30 < 5.5f && maxSkySpeed < 165f && maxSkyAcceleration < 6200f,
                "A lane reversal sends the skyline across the frame too quickly.");
            Need(maxRoadAcceleration < 9000f, "A lane reversal changes foreground road motion too abruptly.");

            var coarse = NewGame();
            var fine = NewGame();
            coarse.FrameRunCamera(0f);
            fine.FrameRunCamera(0f);
            for (int i = 1; i <= 12; i++)
            {
                coarse.FrameRunCamera(i * .35f, .05f);
                for (int j = 1; j <= 5; j++) fine.FrameRunCamera(((i - 1) * 5 + j) * .07f, .01f);
                Need(Math.Abs(coarse.CameraX - fine.CameraX) < .0002f &&
                    (coarse.camera3D.transform.rotation.Forward - fine.camera3D.transform.rotation.Forward).magnitude < .0001f,
                    "The same tracked path produces a different camera pose when split into shorter frames.");
            }

            var zoom = NewGame();
            zoom.FrameRunCamera(0f);
            float startingFov = zoom.camera3D.fieldOfView;
            var forward = zoom.camera3D.transform.rotation.Forward;
            zoom.pace.Scale = ZSRRunPace.WalkScale;
            var sprint = NewGame();
            sprint.FrameRunCamera(0f);
            float original = sprint.camera3D.fieldOfView;
            sprint.pace.Scale = ZSRRunPace.SurgeScale;
            float priorFov = original;
            for (int i=0;i<120;i++)
            {
                sprint.FrameRunCamera(0f,1f/60f);
                float zoomStep = sprint.camera3D.fieldOfView - priorFov;
                Need(zoomStep>=0f && zoomStep<.55f && sprint.camera3D.transform.rotation.Forward==forward,
                    "Abrupt surge zoom or horizon displacement");
                priorFov=sprint.camera3D.fieldOfView;
            }
            Need(Math.Abs(priorFov-original-3.6f)<.001f,"Missing surge expansion");
            sprint.pace.Scale=1f;
            for (int i=0;i<120;i++) sprint.FrameRunCamera(0f,1f/60f);
            Need(Math.Abs(sprint.camera3D.fieldOfView-original)<.001f,"Residual surge zoom");
            Console.WriteLine("SURGE CAMERA PASS: +3.6 degrees, gradual entry, horizon held, recovery.");
            var reset = NewGame();
            reset.pace.Scale = ZSRRunPace.WalkScale;
            reset.FrameRunCamera(0f);
            float walkingFov = reset.camera3D.fieldOfView;
            zoom.FrameRunCamera(0f, 1f/60f);
            Need(zoom.camera3D.fieldOfView < startingFov && zoom.camera3D.fieldOfView > walkingFov &&
                zoom.camera3D.transform.position.x == 0f &&
                zoom.camera3D.transform.rotation.Forward == forward, "Pace or recoil snapped the camera pose.");
            for (int i = 0; i < 60; i++) zoom.FrameRunCamera(0f, 1f/60f);
            Need(Math.Abs(zoom.camera3D.fieldOfView - walkingFov) < .001f &&
                Math.Abs(zoom.camera3D.transform.position.x) < .001f, "Camera zoom or recoil failed to settle.");
            for (int i = 0; i < 60; i++) zoom.FrameRunCamera(0f, 1f/60f);
            int poses = zoom.camera3D.transform.PoseCount, projections = zoom.camera3D.FovWrites;
            for (int i = 0; i < 120; i++) zoom.FrameRunCamera(0f, 1f/60f);
            Console.WriteLine($"CAMERA IDLE: 120 straight frames after settling, pose / FOV writes {zoom.camera3D.transform.PoseCount - poses} / {zoom.camera3D.FovWrites - projections}.");
            Need(zoom.camera3D.transform.PoseCount == poses && zoom.camera3D.FovWrites == projections,
                "Settled camera still writes transforms or projection");
            zoom.camera3D.aspect = .40f;
            zoom.FrameRunCamera(0f, 1f/60f);
            Need(zoom.camera3D.fieldOfView > walkingFov, "Stationary camera ignored narrower aspect");
            Console.WriteLine("CAMERA PASS: 60 aspect/pace/frame-sequence routes, reversal, release, road edge and restart; continuous zoom and stable horizon. Managed projection, no native rendering.");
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
            CheckVisibleRunner();
            CheckTaps();
            CheckShieldAnchor();
            CheckRunCamera();
            CheckFollowResponse();
            CheckRepeatedCuts();
            CheckFinalHits();
            foreach (int fps in new[] { 20,30,60,120 })
                foreach (bool simultaneous in new[] { false,true }) CheckMovingGrenade(fps,simultaneous);
            Console.WriteLine("FRAME COMPLETION PASS: actual ZSRRunFrame.LateUpdate (order 30), LateRunFrame, CompleteRunFrame, grenade flight/tick/detonation and toxic TickSpits with scene observers. Inactive/unbound owners skip dispatch; default-order contacts precede results and order-40 effects follow. Eight finish/contact/acid combinations, missing/living boss overtime, and one grenade advance at 20/30/60/120 Hz; moving targets enter/leave the real blast boundary before the last-frame boss outcome; a simultaneous fatal spit overrides the boss kill. Managed test, no PlayMode.");
        }
    }
}
