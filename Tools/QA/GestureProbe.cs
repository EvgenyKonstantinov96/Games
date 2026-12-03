extern alias engine;
global using Vector2 = engine::UnityEngine.Vector2;
global using Mathf = engine::UnityEngine.Mathf;
using System;
using ZombieSurvivalRun;

namespace UnityEngine
{
    public static class Screen { public static int width, height; }
}
namespace UnityEngine.InputSystem
{
    public sealed class Button { public bool isPressed, wasPressedThisFrame; }
    public sealed class Position { public Vector2 value; public Vector2 ReadValue() => value; }
    public sealed class Finger { public readonly Button press = new(); public readonly Position position = new(); }
    public sealed class Touchscreen { public static Touchscreen current; public readonly Finger primaryTouch = new(); }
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
        sealed class Runner { public float TargetX; public int Health=112; }
        sealed class Effects { public void SetPaused(bool value) {} }
        sealed class Air { public void Pause() {} public void Play() {} }
        readonly Runner Hero=new();
        readonly Effects combatEffects=new();
        readonly Air chapterAir=new();
        readonly ZSRRunPace pace=new();
        readonly ZSRStrideGesture gesture=new();
        const float RunLaneLimit=2.9f;
        ZSRState State=ZSRState.Playing;
        bool IsRunning => State==ZSRState.Playing;
        RunPointer pointerSource;
        bool waitForPointerRelease;
        void ThrowGrenade() {} void UseMedkit() {}
        internal float X => Hero.TargetX;
        internal ZSRPace Pace => pace.Mode;
        internal bool Running => IsRunning;
        internal void Step() { if(IsRunning) HandleInput(1f/60f); }
        internal void Pause() => TogglePause();
        internal void Background() => OnApplicationPause(true);
    }
}
static class GestureProbe
{
    static void Need(bool condition,string message) { if(!condition)throw new Exception(message); }
    static void Point(bool touch,bool held,float x,float y)
    {
        UnityEngine.InputSystem.Touchscreen.current.primaryTouch.press.isPressed=touch&&held;
        UnityEngine.InputSystem.Touchscreen.current.primaryTouch.position.value=new Vector2(x,y);
        UnityEngine.InputSystem.Mouse.current.leftButton.isPressed=!touch&&held;
        UnityEngine.InputSystem.Mouse.current.position.value=new Vector2(x,y);
    }
    static void Main()
    {
        UnityEngine.InputSystem.Touchscreen.current=new();UnityEngine.InputSystem.Mouse.current=new();
        int scenarios=0;
        foreach(var size in new[]{(390,844),(1080,2400),(768,1024)})
        foreach(bool touch in new[]{true,false})
        {
            UnityEngine.Screen.width=size.Item1;UnityEngine.Screen.height=size.Item2;
            float w=size.Item1,h=size.Item2,x=w*.5f,y=h*.5f;
            foreach(float startY in new[]{h*.10f,h*.22f,h*.80f,h*.94f})
            {
                var g=new InputGame();Point(touch,false,x,startY);g.Step();
                Point(touch,true,x,startY);g.Step();Point(touch,true,x+w*.3f,y);g.Step();
                Need(g.X==0&&g.Pace==ZSRPace.Run,"HUD/outside start must remain consumed");scenarios++;
            }
            foreach(int direction in new[]{-1,1})
            {
                var g=new InputGame();Point(touch,true,x,y);g.Step();
                Point(touch,true,x+w*.01f,y+direction*w*.13f);g.Step();
                Need(g.Pace==(direction>0?ZSRPace.Surge:ZSRPace.Walk)&&g.X==0,"Vertical gesture must select exactly its action");
                Point(touch,true,x+w*.35f,y-direction*w*.30f);g.Step();
                Need(g.X==0&&g.Pace==(direction>0?ZSRPace.Surge:ZSRPace.Walk),"Consumed vertical gesture must not drag or retrigger");scenarios++;
            }
            {
                var g=new InputGame();Point(touch,true,x,y);g.Step();
                Point(touch,true,x+w*.05f,y+w*.01f);g.Step();Need(g.X>0&&g.Pace==ZSRPace.Run,"Horizontal gesture");
                Point(touch,true,x-w*.05f,y+w*.01f);g.Step();Need(g.X<0,"Immediate reverse drag");
                Point(touch,true,x-w*.05f,y+w*.30f);g.Step();Need(g.Pace==ZSRPace.Run,"Drag must not become a second vertical action");scenarios++;
            }
            {
                var g=new InputGame();Point(touch,true,x,y);g.Step();
                Point(touch,true,x+w*.13f,y+w*.14f);g.Step();Need(g.X==0&&g.Pace==ZSRPace.Run,"Ambiguous diagonal waits for dominance");scenarios++;
            }
            foreach(bool background in new[]{false,true})
            {
                var g=new InputGame();Point(touch,true,x,y);g.Step();
                if(background)g.Background();else g.Pause();Need(!g.Running,"Pause entered");
                Point(touch,true,x+w*.3f,y+w*.3f);g.Pause();g.Step();
                Need(g.Running&&g.X==0&&g.Pace==ZSRPace.Run,"Held pointer must not replay after pause");
                Point(touch,false,x,y);g.Step();Point(touch,true,x,y);g.Step();
                Point(touch,true,x+w*.08f,y);g.Step();Need(g.X>0,"Fresh gesture works after release");scenarios++;
            }
        }
        Console.WriteLine($"GESTURE PASS: {scenarios} actual HandleInput/CancelGesture/TogglePause/application-pause scenarios, three portrait ratios, touch/mouse observers; HUD starts, diagonal classification, one action, fast reversal, held-pointer pause and fresh release. No native touch/EventSystem/device claim.");
    }
}
