extern alias engine;
global using Vector3=engine::UnityEngine.Vector3;
global using Color=engine::UnityEngine.Color;
global using Mathf=engine::UnityEngine.Mathf;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    sealed class Camera { public readonly Transform transform=new(); }
    sealed class Transform { public Vector3 position; }
    sealed class ParticleSystem
    {
        public struct EmitParams
        {
            public Vector3 position,velocity;
            public Color startColor;
            public float startSize,startLifetime,rotation;
        }
        public bool isPlaying;
        public readonly List<EmitParams> emitted=new();
        public int plays;
        public void Play(){isPlaying=true;plays++;}
        public void Emit(EmitParams item,int count){if(count!=1)throw new Exception("Unexpected emission count");emitted.Add(item);}
    }
}
namespace ZombieSurvivalRun
{
    partial class ImpactEffects
    {
        ParticleSystem particles;
        float impactRoll;
        Camera viewCamera;
        static void Need(bool value,string message){if(!value)throw new Exception(message);}

        internal static void Check()
        {
            int cases=0;
            var at=new Vector3(.6f,1.3f,4f);
            foreach(bool armor in new[]{false,true})
            foreach(var incoming in new[]{Vector3.zero,Vector3.forward,Vector3.back,Vector3.left,Vector3.right,
                Vector3.up,Vector3.down,new Vector3(.3f,.6f,1).normalized})
            {
                var fx=new ImpactEffects{particles=new(),viewCamera=new()};
                fx.viewCamera.transform.position=new Vector3(0,3,-7);
                fx.Hit(at,armor,incoming);
                int fragments=armor?7:4;
                Need(fx.particles.plays==1&&fx.particles.emitted.Count==fragments+2,"Bounded fragment and contact-puff emission");
                var axis=-(incoming.sqrMagnitude>.0001f?incoming:at-fx.viewCamera.transform.position).normalized;
                float minSpeed=armor?1.8f:.5f,maxSpeed=armor?4f:1f;
                for(int i=0;i<fx.particles.emitted.Count;i++)
                {
                    var p=fx.particles.emitted[i];
                    Need(float.IsFinite(p.position.x+p.velocity.y+p.startSize+p.startLifetime),"Finite emission");
                    Need(Vector3.Distance(p.position,at)<.025f&&p.startLifetime>0&&p.startLifetime<.25f,
                        "Contact-sized fragments stay brief and close to the hit point");
                    Need(p.startColor.a>0&&p.startColor.a<=1&&p.startSize>0&&p.startSize<.10f,"Bounded particle coverage");
                    if(i<fragments)
                    {
                        Need(Vector3.Dot(p.velocity.normalized,axis)>.8f,"Particles must leave the struck face, not pass through the torso");
                        Need(p.velocity.magnitude>=minSpeed&&p.velocity.magnitude<=maxSpeed,"Material-specific fragment speed");
                    }
                }
                fx.Hit(at,armor,incoming);Need(fx.particles.plays==1,"A second hit reuses the active particle system");
                Need(Vector3.Distance(fx.particles.emitted[0].velocity,fx.particles.emitted[fragments+2].velocity)>.1f,
                    "Repeated impacts must vary around the same surface normal");
                cases++;
            }
            var absent=new ImpactEffects();absent.Hit(at,true,Vector3.forward);
            Console.WriteLine($"IMPACT PASS {cases} material/direction cases: outward cone, exact contact origin, brief bounded fragments/puff, reusable emitter and missing-renderer guard. Actual Hit/ImpactVelocity/Burst with particle observers; no native image acceptance.");
        }
    }
}
static class ImpactProbe
{
    static int Main(){try{ZombieSurvivalRun.ImpactEffects.Check();return 0;}catch(Exception e){Console.WriteLine(e);return 1;}}
}
