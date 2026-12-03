extern alias engine;
global using Vector3=engine::UnityEngine.Vector3;
global using Color=engine::UnityEngine.Color;
global using Mathf=engine::UnityEngine.Mathf;
using System;
using UnityEngine;

// CPU scene observers exercise the actual Streak/UpdateTrace implementation.
// No native LineRenderer, shader or rendered-pixel quality is implied.
namespace UnityEngine
{
    sealed class Material {}
    sealed class Transform {}
    sealed class LineRenderer
    {
        public Material sharedMaterial;
        public bool enabled;
        public float startWidth,endWidth;
        public Color startColor,endColor;
        public readonly Vector3[] points=new Vector3[2];
        public void SetPosition(int index,Vector3 position)=>points[index]=position;
    }
}
namespace ZombieSurvivalRun
{
    partial class ProbeEffects
    {
        readonly TraceSlot[] traces=new TraceSlot[TraceCount];
        readonly Material lineMaterial=new(),particleMaterial=new();
        int nextTrace,created;
        LineRenderer MakeLine(string name,int count){created++;return new();}
        static void Need(bool condition,string message){if(!condition)throw new Exception(message);}
        public static void Check()
        {
            int cases=0;
            foreach(int hz in new[]{20,30,60,120})
            foreach(float distance in new[]{.04f,.1f,.7f,1f,3f,7f,30f})
            foreach(float width in new[]{-1f,.009f,.011f,.012f,99f})
            foreach(var ray in new[]{Vector3.forward,new Vector3(1,.2f,3).normalized,new Vector3(-2,-.4f,5).normalized})
            {
                var fx=new ProbeEffects();var origin=new Vector3(-.6f,1.2f,.7f);
                fx.Streak(origin,origin+ray*distance,Color.white,width);
                ref var slot=ref fx.traces[0];
                float previous=-1;
                Need(slot.Line.enabled,"first release has a render opportunity");
                Need(Vector3.Distance(slot.Line.points[0],origin)<.00001f,"first streak begins at muzzle");
                for(int frame=0;frame<16;frame++)
                {
                    slot.Age=frame/(float)hz;UpdateTrace(ref slot);
                    if(slot.Age>=TraceSeconds){Need(!slot.Line.enabled,"optical streak expires");break;}
                    var tail=slot.Line.points[0]-origin;var head=slot.Line.points[1]-origin;
                    Need(slot.Line.enabled,"streak retained before end");
                    Need(Vector3.Cross(head,ray).magnitude<.00002f&&Vector3.Cross(tail,ray).magnitude<.00002f,"direction follows actual shot");
                    Need(Vector3.Dot(tail,ray)>=-.00001f&&Vector3.Dot(head,ray)<=distance+.00001f,"never behind muzzle or beyond hit");
                    Need(Vector3.Distance(slot.Line.points[0],slot.Line.points[1])<=.95002f,"short metre-based segment");
                    float advance=Vector3.Dot(head,ray);
                    Need(advance>=previous-.00001f,"head advances monotonically");previous=advance;
                    Need(slot.Line.endWidth>=.004f&&slot.Line.endWidth<=.016f&&slot.Line.startWidth<slot.Line.endWidth,"thin tapered width");
                    Need(slot.Line.endColor.a<=.76001f&&slot.Line.endColor.a>=0&&slot.Line.startColor.a<slot.Line.endColor.a,"bounded fade");
                }
                cases++;
            }
            var pooled=new ProbeEffects();
            for(int i=0;i<1000;i++)pooled.Streak(Vector3.zero,Vector3.forward*9,Color.white,.01f);
            Need(pooled.created==TraceCount,"1000 releases reuse 24 renderers");
            var empty=new ProbeEffects();empty.Streak(Vector3.zero,Vector3.zero,Color.white,.01f);
            Need(empty.created==0,"zero-length shot creates no renderer");
            Console.WriteLine($"TRACER PASS {cases} cases: 20/30/60/120 Hz, seven ranges, five widths, three directions; " +
                "muzzle first sample, short segment, finite range, thin taper, fade, expiry; 1000 releases reuse 24 observers. " +
                "Actual Streak/UpdateTrace, CPU scene observers, no native renderer/shader acceptance.");
        }
    }
}
static class TracerProbe
{
    static int Main(){try{ZombieSurvivalRun.ProbeEffects.Check();return 0;}catch(Exception e){Console.WriteLine(e);return 1;}}
}
