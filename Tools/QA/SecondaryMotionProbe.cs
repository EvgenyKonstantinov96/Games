extern alias engine;
global using Vector2 = engine::UnityEngine.Vector2;
global using Vector3 = engine::UnityEngine.Vector3;
global using Mathf = engine::UnityEngine.Mathf;
using System;

namespace UnityEngine
{
    public class Transform
    {
        public Vector3 position;
        public Quaternion localRotation;
    }
    public struct Quaternion
    {
        public Vector3 Angles;
        public static Quaternion Euler(float x,float y,float z) => new() { Angles = new Vector3(x,y,z) };
        public static Quaternion operator *(Quaternion a,Quaternion b) => new() { Angles = a.Angles+b.Angles };
    }
    public static class Time { public static float deltaTime; }
}

namespace ZombieSurvivalRun
{
    using UnityEngine;
    class ZSRGame
    {
        public static readonly ZSRGame Instance = new();
        public bool IsRunning = true;
        public float FrameStep => Mathf.Min(Time.deltaTime, .05f);
    }
    partial class ZSRSecondaryMotion
    {
        readonly Transform neck = new(), tie = new(), tail = new();
        Quaternion tieRest = new(), tailRest = new();
        AnchorMotion hairAnchor, packAnchor;
        Vector2 angle, angularVelocity, tipAngle, tipVelocity;
        readonly Transform pack = new();
        Quaternion packRest = new();
        Vector2 packAngle, packVelocity;

        public static void CheckUnevenFrames()
        {
            var anchor=new AnchorMotion();
            float t=0f;
            for(int i=0;i<96;i++)
            {
                float dt=i%2==0 ? .008f : .035f;
                t+=dt;
                float a=anchor.Acceleration(Vector3.right*(t*t),dt).x;
                if(Math.Abs(a-(i<2?0f:2f))>.006f)
                    throw new Exception($"Uneven sampling introduced false acceleration {a}");
            }
            Console.WriteLine("ANCHOR CLOCK PASS: constant acceleration across alternating 8 and 35 ms frames.");
        }

        public void CheckAttachments(int hz)
        {
            Time.deltaTime=1f/hz;
            var start = new Vector3(2f,1.75f,0);
            for(int i=0;i<2*hz;i++)
            {
                if(i==hz)
                {
                    ZSRGame.Instance.IsRunning=false;
                    LateUpdate();
                    ZSRGame.Instance.IsRunning=true;
                }
                neck.position=start+Vector3.right*(2f*i/hz);
                pack.position=neck.position-Vector3.up*.35f;
                LateUpdate();
                if(angle.magnitude>.002f||packAngle.magnitude>.002f)
                    throw new Exception($"Spurious startup / constant-velocity / resume impulse at {hz} Hz frame {i}: hair {angle.magnitude:F3}, pack {packAngle.magnitude:F3} deg");
            }
            // Keep the carrier moving uniformly while the head recoils.
            float hairPeak=0f, falsePackPeak=0f, lagPeak=0f, tipPeak=0f;
            for(int i=0;i<hz;i++)
            {
                pack.position=start+Vector3.right*(4f+2f*i/hz)-Vector3.up*.35f;
                neck.position=pack.position+Vector3.up*(.35f+.045f*MathF.Sin(17f*i/hz));
                LateUpdate();
                hairPeak=Math.Max(hairPeak,angle.magnitude);
                tipPeak=Math.Max(tipPeak,tail.localRotation.Angles.magnitude);
                lagPeak=Math.Max(lagPeak,Math.Abs(angle.x-tail.localRotation.Angles.x));
                falsePackPeak=Math.Max(falsePackPeak,packAngle.magnitude);
            }
            if(tipPeak<.05f||lagPeak<.05f)
                throw new Exception("Free end of the ponytail is frozen or rigidly following its root");
            if(hairPeak<.05f||falsePackPeak>.002f)
                throw new Exception($"Head-only impulse affects the pack: hair {hairPeak:F3}, pack {falsePackPeak:F3} deg");
            float packPeak=0f;
            for(int i=0;i<hz;i++)
            {
                pack.position=start+Vector3.right*(6f+2f*i/hz)+Vector3.up*(-.35f+.05f*MathF.Sin(18f*i/hz));
                LateUpdate();
                packPeak=Math.Max(packPeak,packAngle.magnitude);
            }
            if(packPeak<.02f)throw new Exception("Pack motion disabled");
            Console.WriteLine($"ANCHORS PASS {hz} Hz: no startup or pause kick, head impulse hair/pack {hairPeak:F3}/{falsePackPeak:F3} deg, tip/lag {tipPeak:F3}/{lagPeak:F3}, pack response {packPeak:F3} deg.");
        }

        public void Check(int hz)
        {
            Time.deltaTime=1f/hz;
            for(int frame=0;frame<hz*20;frame++)
            {
                float t=frame/(float)hz;
                neck.position=new Vector3(MathF.Sin(t*6)*1.2f,1.7f+MathF.Sin(t*13)*.035f,0);
                pack.position=neck.position-Vector3.up*.35f;
                LateUpdate();
                if(!float.IsFinite(angle.x)||!float.IsFinite(angle.y)||Math.Abs(angle.x)>7.01f||Math.Abs(angle.y)>9.01f)
                    throw new Exception("Ponytail spring outside its anatomical limits");
                if(!float.IsFinite(tipAngle.x)||!float.IsFinite(tipAngle.y)||Math.Abs(tipAngle.x)>7.01f||Math.Abs(tipAngle.y)>9.01f)
                    throw new Exception("Hair tip exceeded angular limits");
                if(!float.IsFinite(packAngle.x)||!float.IsFinite(packAngle.y)||Math.Abs(packAngle.x)>2.201f||Math.Abs(packAngle.y)>2.501f)
                    throw new Exception("Strapped pack exceeded angular limits");
            }
            var saved=(angle,angularVelocity,tipAngle,tipVelocity,tail.localRotation.Angles);
            var packSaved=(packAngle,packVelocity,pack.localRotation.Angles);
            ZSRGame.Instance.IsRunning=false;
            for(int frame=0;frame<hz*2;frame++)LateUpdate();
            if(saved!=(angle,angularVelocity,tipAngle,tipVelocity,tail.localRotation.Angles))throw new Exception("Pause moved the ponytail");
            if(packSaved!=(packAngle,packVelocity,pack.localRotation.Angles))throw new Exception("Pause moved the pack");
            ZSRGame.Instance.IsRunning=true;
            for(int frame=0;frame<hz*3;frame++)LateUpdate();
            if(angle.magnitude>.001f||tipAngle.magnitude>.001f)throw new Exception("Spring failed to settle");
            if(packAngle.magnitude>.001f)throw new Exception("Pack failed to settle");
        }
    }
}

class SecondaryMotionProbe
{
    static void Main()
    {
        ZombieSurvivalRun.ZSRSecondaryMotion.CheckUnevenFrames();
        foreach(int hz in new[]{20,30,60,120})
        {
            new ZombieSurvivalRun.ZSRSecondaryMotion().Check(hz);
            new ZombieSurvivalRun.ZSRSecondaryMotion().CheckAttachments(hz);
        }
        Console.WriteLine("SECONDARY PASS: bounded ponytail and pack springs at 20/30/60/120 Hz, frozen pause and neutral recovery after stopping. Scene stand-ins.");
    }
}
