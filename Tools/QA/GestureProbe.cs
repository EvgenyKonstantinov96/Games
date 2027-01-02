extern alias engine;
global using Vector2 = engine::UnityEngine.Vector2;
global using Vector3 = engine::UnityEngine.Vector3;
global using Mathf = engine::UnityEngine.Mathf;
using System;
using ZombieSurvivalRun;

namespace UnityEngine
{
    public static class Screen { public static int width, height; }
    public static class Time { public static float deltaTime; }
}
namespace UnityEngine.InputSystem
{
    public sealed class Button { public bool isPressed, wasPressedThisFrame; }
    public sealed class Position { public Vector2 value; public Vector2 ReadValue() => value; }
    public sealed class Control<T> { public T value; public T ReadValue() => value; }
    public sealed class Finger
    {
        public readonly Button press = new();
        public readonly Position position = new(), startPosition = new();
        public readonly Control<int> touchId = new();
        public readonly Control<double> startTime = new();
    }
    public sealed class Touchscreen { public static Touchscreen current; public readonly Finger primaryTouch = new(); public readonly System.Collections.Generic.List<Finger> touches = new(){ new(), new() }; }
    public sealed class Mouse { public static Mouse current; public readonly Button leftButton = new(); public readonly Position position = new(); }
    public sealed class Keyboard
    {
        public static Keyboard current;
        public readonly Button aKey=new(),dKey=new(),leftArrowKey=new(),rightArrowKey=new(),wKey=new(),sKey=new(),
            upArrowKey=new(),downArrowKey=new(),spaceKey=new(),hKey=new();
    }
}
namespace ZombieSurvivalRun
{
    partial class InputGame
    {
        readonly ZSRAdPolicy Ads = new();
        bool RescuePending => false;
        internal float HudTouchFloor;
        bool Equipped(int tool)=>tool<3;

        sealed partial class Runner
        {
            internal int Selection;

            sealed class TransformObserver
            {
                Vector3 world, local;
                public int writes;
                public Vector3 position { get => world; set { world=value; writes++; } }
                public Vector3 localPosition { get => local; set { local=value; writes++; } }
            }
            public int TransformWrites => transform.writes + model.transform.writes;
            sealed class ModelObserver { public TransformObserver transform = new(); }
            readonly ModelObserver model = new();
            ZSRRunnerPresentation presentation;
            float VisibleTravelX;
            float PositionX => X;
            readonly TransformObserver transform = new();
            float lateralInput,velocityX;
            public float X => transform.position.x;
            public int Health=112;
            public float Input => lateralInput;
            public float Velocity => velocityX;
        }
        sealed class Effects { public void SetPaused(bool value) {} }
        sealed class Air { public void Pause() {} public void Play() {} }
        readonly Runner Hero=new();
        readonly Effects combatEffects=new();
        readonly Air chapterAir=new();
        readonly ZSRRunPace pace=new();
        ZSRFrameClock frameClock;
        readonly ZSRStrideGesture gesture=new();
        ZSRState State=ZSRState.Playing;
        bool IsRunning => State==ZSRState.Playing;
        RunPointer pointerSource; int steeringTouchId; double steeringTouchStart, ignoreThroughStart = -1;
        bool waitForPointerRelease;
        void ThrowGrenade() {} void UseMedkit() {}
        internal float X => Hero.X;
        internal int TransformWrites => Hero.TransformWrites;
        internal float Input => Hero.Input;
        internal float Velocity => Hero.Velocity;
        internal ZSRPace Pace => pace.Mode;
        internal float PaceScale => pace.Scale;
        internal float PavementSpeed => Pavement;
        internal float Pavement => ZSRHeroGait.SurfaceSpeed(11.7f)*pace.Scale;
        internal bool ShortStride => Hero.ShortStride(this);
        internal float WalkBlend => ZSRHeroGait.WalkBlend(Pavement, ShortStride);
        internal float Recharge => pace.Recharge;
        internal float WorldStep => frameClock.Step;
        internal float SteeringStep;
        internal float Dilation=1;
        internal void SelectEva()=>Hero.Selection=1;
        internal bool Running => IsRunning;
        internal void Step(float dt=1f/60f)
        {
            UnityEngine.Time.deltaTime = dt;
            if (!IsRunning) { frameClock = default; return; }
            float step = frameClock.Advance(dt*Dilation);
            SteeringStep=Mathf.Min(.05f,Mathf.Min(step/Dilation,dt));
            HandleInput(step);
            if (step <= 0f) return;
            pace.Advance(step);
            Hero.Advance(step, this);
        }
        internal void Pause() => TogglePause();
        // Observe persistence requests. The store itself is exercised by ArsenalProbe.
        internal int Flushes { get; private set; }
        void SaveSightings(bool flush) { if (flush) Flushes++; }
        internal void Background() => OnApplicationPause(true);
        internal void Foreground() => OnApplicationPause(false);
        internal void LoseFocus() => OnApplicationFocus(false);
    }
}
static class GestureProbe
{
    static void Need(bool condition,string message) { if(!condition)throw new Exception(message); }
    static void Point(bool touch,bool held,float x,float y)
    {
        var finger=UnityEngine.InputSystem.Touchscreen.current.touches[0];
        if(touch && held && !finger.press.isPressed)
        {
            finger.startPosition.value=new Vector2(x,y);
            finger.touchId.value=1;
            finger.startTime.value++;
        }
        finger.press.isPressed=touch&&held;
        finger.position.value=new Vector2(x,y);
        UnityEngine.InputSystem.Touchscreen.current.primaryTouch.press.isPressed=touch&&held;
        UnityEngine.InputSystem.Touchscreen.current.primaryTouch.position.value=new Vector2(x,y);
        UnityEngine.InputSystem.Mouse.current.leftButton.isPressed=!touch&&held;
        UnityEngine.InputSystem.Mouse.current.position.value=new Vector2(x,y);
    }

    static void CheckEqualTimedHolds()
    {
        UnityEngine.Screen.width=390;
        UnityEngine.Screen.height=844;
        foreach (bool touch in new[] {false, true})
        {
            float minimum = float.MaxValue, maximum = 0f;
            foreach (int hz in new[] {20, 30, 60, 120})
            {
                const float x=195f, y=422f;
                float dt = 1f / hz;
                float touchOffset = UnityEngine.Screen.width * .0485f;
                Point(touch, false, x, y);
                var keyboard = UnityEngine.InputSystem.Keyboard.current = new();
                var game = new InputGame();
                if (touch)
                {
                    Point(true, true, x, y);
                    game.Step(dt);
                    Point(true, true, x + touchOffset, y);
                }
                else keyboard.rightArrowKey.isPressed = true;
                for (int i = 0; i < hz / 10; i++) game.Step(dt);
                float right = game.X;
                minimum = Math.Min(minimum, right);
                maximum = Math.Max(maximum, right);
                if (touch) Point(true, true, x - touchOffset, y);
                else
                {
                    keyboard.rightArrowKey.isPressed = false;
                    keyboard.leftArrowKey.isPressed = true;
                }
                game.Step(dt);
                Need(game.X < right, "Opposite key or touch must move left from its first frame");
                for (int i = 1; i < hz / 10; i++) game.Step(dt);
                Need(Math.Abs(game.X) < .00001f, "Mirror holds must cancel their displacements");
                float released = game.X;
                keyboard.leftArrowKey.isPressed = false;
                Point(touch, false, x, y);
                for (int i = 0; i < hz / 4; i++) game.Step(dt);
                Need(game.X == released, "Mirror hold release drifted");
            }
            Console.WriteLine($"100 ms {(touch ? "half-touch" : "keyboard")} hold: {minimum:F6}–{maximum:F6} m at 20/30/60/120 Hz");
            Need(maximum - minimum < .00001f, "Equal-duration keyboard or touch holds must move the same distance at each rate");
            float minimumTravel = touch ? .32f : .64f;
            float maximumTravel = touch ? .35f : .70f;
            Need(minimum >= minimumTravel && maximum <= maximumTravel,
                "A 100 ms hold must respond quickly without overshooting its lateral travel band");
        }
        UnityEngine.InputSystem.Keyboard.current = null;
        Console.WriteLine("STEERING PASS: eight timed mirror/release cases at 20/30/60/120 Hz.");
    }

    static void CheckAdjacentLaneTiming()
    {
        foreach (ZSRPace pace in Enum.GetValues<ZSRPace>())
        {
            float longest = 0f;
            float timeLimit = pace == ZSRPace.Walk ? .70f : .40f;
            foreach (int hz in new[] {20, 30, 60, 120})
            foreach (int direction in new[] {-1, 1})
            {
                float dt = 1f / hz;
                Point(false, false, 195f, 422f);
                var keyboard = UnityEngine.InputSystem.Keyboard.current = new();
                var game = new InputGame();
                keyboard.wKey.wasPressedThisFrame = pace == ZSRPace.Surge;
                keyboard.sKey.wasPressedThisFrame = pace == ZSRPace.Walk;
                game.Step(dt);
                keyboard.wKey.wasPressedThisFrame = keyboard.sKey.wasPressedThisFrame = false;
                for (int i = 1; i < hz * 3 / 4; i++) game.Step(dt);
                Need(game.Pace == pace && game.X == 0f, "Pace action contends with horizontal input before the lane change");

                var key = direction > 0 ? keyboard.dKey : keyboard.aKey;
                key.isPressed = true;
                int frames = 0;
                while (game.X * direction < 2.9f && frames < hz * 2)
                {
                    float previous = game.X;
                    game.Step(dt);
                    Need((game.X - previous) * direction > 0f,
                        $"Held {pace} input must move the root in the requested direction every frame at {hz} Hz");
                    frames++;
                }
                float seconds = (float)frames / hz;
                Need(game.X * direction >= 2.9f && seconds <= timeLimit + .00001f,
                    $"Adjacent lane took {seconds:F3}s at {hz} Hz in {pace}; expected within {timeLimit:F3}s");
                longest = Math.Max(longest, seconds);

                key.isPressed = false;
                float released = game.X;
                for (int i = 0; i < hz / 4; i++)
                {
                    game.Step(dt);
                    Need(game.X == released && game.Velocity == 0f,
                        $"Release drifted after reaching the adjacent lane at {hz} Hz in {pace}");
                }
            }
            Console.WriteLine($"LANE TIMING PASS: {pace}, 2.9 m in at most {longest:F3}s at 20/30/60/120 Hz, left and right.");
        }
        UnityEngine.InputSystem.Keyboard.current = null;
    }

    static void CheckRoadBoundary()
    {
        foreach (int hz in new[] {20, 30, 60, 120})
        foreach (int direction in new[] {-1, 1})
        {
            float dt = 1f / hz;
            Point(false, false, 195f, 422f);
            var keyboard = UnityEngine.InputSystem.Keyboard.current = new();
            var game = new InputGame();
            var outward = direction > 0 ? keyboard.dKey : keyboard.aKey;
            var inward = direction > 0 ? keyboard.aKey : keyboard.dKey;
            outward.isPressed = true;
            for (int frame = 0; frame < hz; frame++) game.Step(dt);
            float edge = game.X * direction;
            Need(Math.Abs(edge - 4.3f) < .00001f && game.Velocity == 0f,
                "A held direction holds the road edge without a residual root velocity");
            for (int frame = 0; frame < hz / 4; frame++)
            {
                game.Step(dt);
                Need(game.X * direction == edge, "The road edge must hold every frame");
            }
            outward.isPressed = false;
            inward.isPressed = true;
            game.Step(dt);
            Need(game.X * direction < edge && game.Velocity * direction < 0f,
                "Reversing at the road edge must move inward on the first frame");
            inward.isPressed = false;
            float released = game.X;
            game.Step(dt);
            Need(game.X == released && game.Velocity == 0f, "Releasing an inward move must stop at once");
        }
        UnityEngine.InputSystem.Keyboard.current = null;
        Console.WriteLine("ROAD EDGE PASS: both road edges hold and allow immediate reversal and release at 20/30/60/120 Hz.");
    }

    static void CheckSteeringAfterHitch()
    {
        foreach (int hz in new[] {20, 30, 60, 120})
        {
            float dt = 1f / hz;
            var keyboard = UnityEngine.InputSystem.Keyboard.current = new();
            var smooth = new InputGame();
            var hitch = new InputGame();
            smooth.Step(dt);
            hitch.Step(.14f);
            keyboard.dKey.isPressed = true;
            for (int i = 0; i < 3; i++)
            {
                smooth.Step(dt);
                hitch.Step(dt);
                Need(Math.Abs(hitch.X - smooth.X) < .00001f,
                    $"Keyboard moved using simulation time that preceded the press at {hz} Hz");
            }
            if (hz > 20) Need(hitch.WorldStep > dt, "Hitch replay must still have catch-up time available");
            float released = hitch.X;
            keyboard.dKey.isPressed = false;
            hitch.Step(dt);
            Need(hitch.X == released && hitch.Velocity == 0f,
                $"Release drifted while the simulation was catching up at {hz} Hz");
        }
        UnityEngine.InputSystem.Keyboard.current = null;
        Console.WriteLine("FRAME HITCH PASS: after a 140 ms frame, lateral control uses the new input's own frame and release still stops exactly.");
    }

    static void CheckTwoFingers()
    {
        UnityEngine.Screen.width=390; UnityEngine.Screen.height=844;
        var screen=UnityEngine.InputSystem.Touchscreen.current;
        foreach (bool reuse in new[]{false,true})
        {
            var game=new InputGame();
            Point(true,false,195,420);game.Step();
            Point(true,true,195,420);game.Step();
            Point(true,true,260,420);game.Step();
            var second=screen.touches[1];
            second.press.isPressed=true;second.touchId.value=2;
            second.position.value=second.startPosition.value=new Vector2(310,65);
            game.Step();
            Need(game.Input>0,"HUD finger stole movement");
            float stop=game.X;
            // PrimaryTouch continues to report the old position and isPressed.
            screen.touches[0].press.isPressed=reuse;
            if(reuse)screen.touches[0].startTime.value++;
            second.position.value=new Vector2(90,550);
            for(int i=0;i<8;i++) { game.Step(); Need(game.X==stop && game.Input==0,"Ghost primary drag"); }
            screen.touches[0].press.isPressed=false;
            Point(true,true,195,420);game.Step();
            Point(true,true,125,420);game.Step();
            Need(game.X<stop,"Fresh steering must work while second finger remains on HUD");
            second.press.isPressed=false;
            Point(true,false,195,420);game.Step();
            Point(true,true,195,420);game.Step();
            Point(true,true,130,420);game.Step();
            Need(game.X<stop,"Fresh touch could not steer after multi-touch");
            Point(true,false,195,420);game.Step();
        }
        Console.WriteLine("TOUCH PASS: virtual primary held after release, HUD drag, recycled ID, fresh drag with item finger held, opposite direction.");
    }

    static void Main()
    {
        UnityEngine.InputSystem.Touchscreen.current=new();UnityEngine.InputSystem.Mouse.current=new();
        CheckTwoFingers();
        foreach(bool eva in new[]{false,true})
        foreach(float scale in new[]{.48f,.56f,.65f})
        foreach(int hz in new[]{20,30,60,120})
        {
            var keys=UnityEngine.InputSystem.Keyboard.current=new();
            var normal=new InputGame();
            var slow=new InputGame{Dilation=scale};
            if(eva){normal.SelectEva();slow.SelectEva();}
            for(int i=0;i<3*hz;i++)
            {
                keys.dKey.isPressed=i<hz/3;
                keys.aKey.isPressed=i>=hz/3 && i<hz;
                float prior=slow.X;
                normal.Step(1f/hz);slow.Step(1f/hz);
                Need(Math.Abs(normal.X-slow.X)<.0001f,"Focus changed steering");
                if(i>=hz)Need(slow.X==prior,"Focus release drift");
            }
        }
        UnityEngine.InputSystem.Keyboard.current=null;
        Console.WriteLine("FOCUS PASS: 24 hero/rate/dilation paths, reversal and no drift after release.");
        var straight = new InputGame();
        Point(false,true,195,422);straight.Step();
        Point(false,true,290,422);
        for(int i=0;i<12;i++)straight.Step();
        Need(straight.X > 0 && straight.TransformWrites > 0,"Strafe must update root and body");
        Point(false,false,290,422);
        for(int i=0;i<60;i++)straight.Step();
        int initialWrites=straight.TransformWrites;
        for(int i=0;i<120;i++)straight.Step();
        Need(straight.TransformWrites==initialWrites,"Idle runner still writes transforms");
        Console.WriteLine("STRAIGHT PASS: zero root/model transform writes over 120 settled frames after a strafe.");
        CheckEqualTimedHolds();
        CheckAdjacentLaneTiming();
        CheckRoadBoundary();
        CheckSteeringAfterHitch();
        int scenarios=0;
        foreach(var size in new[]{(390,844),(1080,2400),(768,1024)})
        foreach(bool touch in new[]{true,false})
        {
            UnityEngine.Screen.width=size.Item1;UnityEngine.Screen.height=size.Item2;
            float w=size.Item1,h=size.Item2,x=w*.5f,y=h*.5f;
            var tall=new InputGame{HudTouchFloor=h*.25f};
            Point(touch,false,x,h*.23f);tall.Step();
            Point(touch,true,x,h*.23f);tall.Step();Point(touch,true,x+w*.25f,y);tall.Step();
            Need(tall.X==0 && tall.Pace==ZSRPace.Run,"Safe-area inset button stole steering");
            Point(touch,false,x,y);tall.Step();
            foreach(float startY in new[]{h*.10f,h*.22f,h*.80f,h*.94f})
            {
                var g=new InputGame();Point(touch,false,x,startY);g.Step();
                Point(touch,true,x,startY);g.Step();Point(touch,true,x+w*.3f,y);g.Step();
                Need(g.X==0&&g.Pace==ZSRPace.Run,"HUD/outside start must remain consumed");scenarios++;
            }
            foreach(int direction in new[]{-1,1})
            {
                var g=new InputGame();Point(touch,false,x,y);Point(touch,true,x,y);g.Step();
                Point(touch,true,x+w*.01f,y+direction*w*.13f);g.Step();
                Need(g.Pace==(direction>0?ZSRPace.Surge:ZSRPace.Walk)&&g.X==0,"Vertical gesture must select exactly its action");
                Point(touch,true,x+w*.35f,y-direction*w*.30f);g.Step();
                Need(g.X==0&&g.Pace==(direction>0?ZSRPace.Surge:ZSRPace.Walk),"Consumed vertical gesture must not drag or retrigger");scenarios++;
                Point(touch,false,x,y);
                for(int frame=0;frame<30;frame++)g.Step();
                Need(g.X==0f && Math.Abs(g.Pavement*3.6f-(direction>0?49f:10.85f))<.0001f,
                    "Vertical swipe must reach the same level-one speed as keyboard after pointer release");
            }
            {
                var g=new InputGame();Point(touch,false,x,y);Point(touch,true,x,y);g.Step();
                Point(touch,true,x+w*.05f,y+w*.01f);g.Step();Need(g.X>0&&g.Pace==ZSRPace.Run,"Horizontal gesture");
                Point(touch,true,x-w*.05f,y+w*.01f);g.Step();Need(g.Input<0&&g.Velocity<0,"Immediate reverse drag");
                Point(touch,true,x-w*.05f,y+w*.30f);g.Step();Need(g.Pace==ZSRPace.Run,"Drag must not become a second vertical action");scenarios++;
            }
            {
                var g=new InputGame();Point(touch,false,x,y);Point(touch,true,x,y);g.Step();
                Point(touch,true,x+w*.13f,y+w*.14f);g.Step();Need(g.X==0&&g.Pace==ZSRPace.Run,"Ambiguous diagonal waits for dominance");scenarios++;
            }
            foreach(int interruption in new[]{0,1,2})
            {
                var g=new InputGame();Point(touch,false,x,y);Point(touch,true,x,y);g.Step();
                if(interruption==1)g.Background();else if(interruption==2)g.LoseFocus();else g.Pause();
#if UNITY_EDITOR
                int expectedFlushes = interruption == 1 ? 1 : 0;
#else
                int expectedFlushes = interruption == 0 ? 0 : 1;
#endif
                Need(g.Flushes==expectedFlushes,"Background story sightings must flush");
                g.Foreground();
                Need(g.Flushes==expectedFlushes,"Resume must not flush again");
#if UNITY_EDITOR
                if(interruption==2)
                {
                    Need(g.Running&&g.Velocity==0,"Editor focus changes cancel steering without persistent game pause");
                    Point(touch,true,x+w*.3f,y+w*.3f);g.Step();
                }
                else
#endif
                {
                    Need(!g.Running,"Pause entered");
                    Point(touch,true,x+w*.3f,y+w*.3f);g.Pause();g.Step();
                }
                Need(g.Running&&g.X==0&&g.Pace==ZSRPace.Run,"Held pointer must not replay after pause");
                Point(touch,false,x,y);g.Step();Point(touch,true,x,y);g.Step();
                Point(touch,true,x+w*.08f,y);g.Step();Need(g.X>0,"Fresh gesture works after release");scenarios++;
            }
        }
        int releaseCases=0;
        foreach(int hz in new[]{20,30,60,120})
        foreach(int direction in new[]{-1,1})
        foreach(int input in new[]{0,1,2})
        {
            float dt=1f/hz;
            UnityEngine.Screen.width=390;UnityEngine.Screen.height=844;
            float x=195,y=422;
            Point(true,false,x,y);
            var g=new InputGame();
            var key=UnityEngine.InputSystem.Keyboard.current=new();
            if(input==0) {key.aKey.isPressed=direction<0;key.dKey.isPressed=direction>0;}
            else {Point(input==1,true,x,y);g.Step(dt);Point(input==1,true,x+direction*70,y);}
            for(int i=0;i<hz/2;i++)g.Step(dt);
            Need(g.X*direction>.2f&&g.Velocity*direction>0,"Held input must continuously move the root");
            key.aKey.isPressed=key.dKey.isPressed=false;
            Point(input==1,false,x,y);
            float released=g.X;
            for(int i=0;i<hz;i++)
            {
                g.Step(dt);
                Need(g.X==released&&g.Velocity==0&&g.Input==0,"Release must stop in the same simulated input frame, without queued target or drift");
            }
            releaseCases++;
        }
        UnityEngine.InputSystem.Keyboard.current=null;
        int transitionCases=0;
        foreach(int hz in new[]{20,30,60,120})
        {
            float dt=1f/hz;
            Point(true,false,195,422);
            var g=new InputGame();
            var key=UnityEngine.InputSystem.Keyboard.current=new();
            key.dKey.isPressed=true;
            for(int i=0;i<hz/2;i++)g.Step(dt);
            key.dKey.isPressed=false;key.aKey.isPressed=true;g.Step(dt);
            Need(g.Velocity<0,"Opposite keyboard input changes direction immediately, without old-direction drift");
            key.dKey.isPressed=true;float stopped=g.X;g.Step(dt);
            Need(g.X==stopped&&g.Velocity==0,"Opposed keyboard inputs cancel without residual travel");
            key.aKey.isPressed=key.dKey.isPressed=false;
            Point(false,true,195,422);g.Step(dt);
            Point(false,true,265,422);g.Step(dt);Need(g.Velocity>0,"Mouse drag started");
            Point(true,true,195,422);stopped=g.X;g.Step(dt);
            Need(g.X==stopped&&g.Velocity==0,"New pointer source consumes its initial press and stops old source");
            Point(true,true,125,422);g.Step(dt);Need(g.Velocity<0,"New touch source can reverse on its own gesture");
            g.Pause();stopped=g.X;Need(g.Velocity==0,"Pause cancels actual steering velocity");
            g.Pause();g.Step(dt);Need(g.X==stopped,"Held touch stays consumed after resume");
            Point(true,false,125,422);g.Step(dt);Need(g.X==stopped,"Fresh release remains stopped");
            transitionCases++;
        }
        UnityEngine.InputSystem.Keyboard.current=null;
        int shortPresses=0,priorityCases=0,paceCases=0;
        foreach(int hz in new[]{20,30,60,120})
        {
            float dt=1f/hz;
            UnityEngine.Screen.width=390;UnityEngine.Screen.height=844;
            foreach(int direction in new[]{-1,1})
            foreach(float seconds in new[]{.05f,.10f,.15f,.25f})
            {
                Point(false,false,195,422);var g=new InputGame();
                var key=UnityEngine.InputSystem.Keyboard.current=new();
                key.aKey.isPressed=direction<0;key.dKey.isPressed=direction>0;
                int frames=(int)Math.Ceiling(seconds/dt-.0001f);
                for(int i=0;i<frames;i++)g.Step(dt);
                float held = frames * dt;
                float minimum = 8.5f * (held - .029f);
                float distance = g.X * direction;
                Need(distance >= minimum && distance <= 8.701f * held,
                    $"Short keyboard press travel at {hz} Hz/{seconds*1000:F0} ms was {distance:F4} m, expected {minimum:F4}–{8.701f*held:F4} m");
                if(hz==60&&direction==1)Console.WriteLine($"KEYBOARD TAP {seconds*1000:F0}ms: {g.X:F4}m during{frames} held frames, no queued release travel.");
                key.aKey.isPressed=key.dKey.isPressed=false;float released=g.X;
                g.Step(dt);Need(g.X==released&&g.Velocity==0,"Short key release must not queue another movement frame");
                shortPresses++;
            }
            foreach(bool touch in new[]{true,false})
            {
                Point(touch,false,195,422);var g=new InputGame();
                var key=UnityEngine.InputSystem.Keyboard.current=new();
                Point(touch,true,195,422);g.Step(dt);
                Point(touch,true,265,422);g.Step(dt);Need(g.Velocity>0,"Pointer points right");
                key.aKey.isPressed=true;g.Step(dt);Need(g.Velocity<0,"Held keyboard wins over an opposite stale mouse/touch drag");
                key.dKey.isPressed=true;float before=g.X;g.Step(dt);
                Need(g.X==before&&g.Velocity==0,"Opposed keyboard keys cancel even while a pointer points right");
                priorityCases++;
            }
            foreach(bool slow in new[]{false,true})
            {
                Point(false,false,195,422);var g=new InputGame();
                var key=UnityEngine.InputSystem.Keyboard.current=new();
                key.aKey.isPressed=true;
                key.sKey.isPressed=key.sKey.wasPressedThisFrame=slow;
                key.wKey.isPressed=key.wKey.wasPressedThisFrame=!slow;
                g.Step(dt);key.sKey.wasPressedThisFrame=key.wKey.wasPressedThisFrame=false;
                Need(g.Pace==(slow?ZSRPace.Walk:ZSRPace.Surge)&&g.Recharge>0f,"Keyboard starts one pace action and its HUD cooldown");
                Need(!g.ShortStride,"The torso may not start walking on the input edge at running speed");
                Need(g.X<0f&&g.Velocity<0f,"Combined pace and lateral keys must move on their first frame");
                for(int i=1;i<(int)(hz*.40f);i++)g.Step(dt);
                Need(g.X<-1.5f&&g.Velocity<0f,"Lateral control remains responsive during both pace actions");
                float steeringStopped = g.X;
                key.aKey.isPressed=false;
                for(int i=(int)(hz*.40f);i<(int)(hz*.75f);i++)g.Step(dt);
                Need(g.X==steeringStopped&&g.Velocity==0f,"Sideways release holds its position while changing pace");
                Need(Math.Abs(g.Pavement*3.6f-(slow?10.85f:49f))<.0001f,
                    "Keyboard action must change actual pavement speed after Advance, not only Mode");
                if(slow)Need(g.WalkBlend>.30f && g.WalkBlend<.5f,"The slow action must request a shorter jogging stride");
                float oldScale=g.PaceScale;
                key.sKey.wasPressedThisFrame=!slow;key.wKey.wasPressedThisFrame=slow;
                g.Step(dt);key.sKey.wasPressedThisFrame=key.wKey.wasPressedThisFrame=false;
                Need(g.PaceScale==oldScale&&g.Pace==(slow?ZSRPace.Walk:ZSRPace.Surge)&&g.Recharge>0f,
                    "The opposite pace cannot replace the active mode during cooldown");
                bool recoverySeen=false;
                for(int i=0;i<hz*2;i++)
                {
                    g.Step(dt);
                    if(slow)Need(g.ShortStride==(g.Pavement<5.65f),"Torso must follow leg blend during recovery");
                    if(slow&&g.Pace==ZSRPace.Run&&g.Pavement<5f)
                    { Need(g.WalkBlend>0f,"Jog pose must persist through the beginning of recovery");recoverySeen=true; }
                }
                Need(!slow||recoverySeen,"Slow recovery interval observed");
                Need(g.Pace==ZSRPace.Run&&g.PaceScale==1f,"Two-second pace ends and physically returns to normal");
                key.aKey.isPressed=false;key.sKey.isPressed=key.wKey.isPressed=false;
                float stopped=g.X;g.Step(dt);Need(g.X==stopped,"Release also stops while pace cooldown continues");
                paceCases++;
            }
        }
        UnityEngine.InputSystem.Keyboard.current=null;
        Console.WriteLine($"GESTURE PASS: {scenarios} actual HandleInput/CancelGesture/TogglePause/application-pause and sighting flush scenarios, three portrait ratios, touch/mouse observers; HUD starts, diagonal classification, one action, fast reversal, held-pointer pause and fresh release. Added {releaseCases} keyboard/touch/mouse hold/release replays and {transitionCases} keyboard opposition/pointer handoff/pause transitions at20/30/60/120Hz through actualSteer and MoveHeldLaterally: exact zero positional drift on every release frame. No native touch/EventSystem/device claim.");
        Console.WriteLine($"KEYBOARD RESPONSE PASS: {shortPresses} presses of50/100/150/250ms, {priorityCases} keyboard-over-pointer cases, {paceCases} coupled HandleInput/Advance/pavement/walk-pose/recovery cases at20/30/60/120Hz. CPU device/scene observers, not native Input System acceptance.");
    }
}
