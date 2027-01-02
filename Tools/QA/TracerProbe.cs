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
    sealed class Transform { public Vector3 position,forward=Vector3.forward; }
    sealed class Camera { public Transform transform=new();public float fieldOfView=56f; }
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
        Camera viewCamera;
        int nextTrace,created;
        LineRenderer MakeLine(string name,int count){created++;return new();}
        static void Need(bool condition,string message){if(!condition)throw new Exception(message);}
        public static void Check(string[] args)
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
                    Need(Vector3.Distance(slot.Line.points[0],slot.Line.points[1])<=2.20002f,"short metre-based segment");
                    float advance=Vector3.Dot(head,ray);
                    Need(advance>=previous-.00001f,"head advances monotonically");previous=advance;
                    Need(slot.Line.endWidth>=.004f&&slot.Line.endWidth<=.016f&&slot.Line.startWidth<slot.Line.endWidth,"thin tapered width");
                    Need(slot.Line.endColor.a<=.94001f&&slot.Line.endColor.a>=0&&slot.Line.startColor.a<slot.Line.endColor.a,"bounded fade");
                }
                slot.Age=.05f;UpdateTrace(ref slot);
                Need(Vector3.Distance(slot.Line.points[1],origin+ray*distance)<.0001f,
                    "The optical head must reach a target within30m by50ms while its short afterimage may remain");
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
            CheckVisibility(args);
        }

        static void CheckVisibility(string[] args)
        {
            // Camera constants are read from actual ZSRGame by the launcher.
            var values=Array.ConvertAll(args,s=>float.Parse(s,System.Globalization.CultureInfo.InvariantCulture));
            float cameraHeight=values[0],cameraDepth=values[1],lookHeight=values[2],lookDepth=values[3],baseFov=values[4],referenceAspect=values[5];
            int cases=0,failures=0;
            float minimumWidth=float.MaxValue,minimumAlpha=1f,minimumPreviewWidth=float.MaxValue,minimumPreviewLength=float.MaxValue;
            foreach(var dimensions in new[]{(390f,844f),(1080f,2400f)})
            foreach(float scale in new[]{values[8],.50f,1f,values[9],.75f,1.18f})
            foreach(float distance in new[]{3f,7f,14f,24f})
            foreach(float targetX in new[]{-2.9f,0f,2.9f})
            {
                float half=(baseFov+(scale>1f ? (scale-1)/(values[9]-1)*values[7] : (scale-1)*values[6]))*Mathf.Deg2Rad*.5f;
                float fov=2*Mathf.Atan(Mathf.Tan(half)*Mathf.Max(1,referenceAspect/(dimensions.Item1/dimensions.Item2)))*Mathf.Rad2Deg;
                var camera=new Camera{fieldOfView=fov};
                camera.transform.position=new Vector3(0,cameraHeight,cameraDepth);
                camera.transform.forward=(new Vector3(0,lookHeight,lookDepth)-camera.transform.position).normalized;
                var fx=new ProbeEffects{viewCamera=camera};
                var from=new Vector3(-.35f,1.42f,1.2f);
                fx.Streak(from,new Vector3(targetX,1.3f,1.2f+distance),Color.white,.009f);
                ref var slot=ref fx.traces[0];
                bool good=true;
                for(int frame=0;frame<3;frame++)
                {
                    slot.Age=frame/30f;UpdateTrace(ref slot);
                    var center=(slot.Line.points[0]+slot.Line.points[1])*.5f;
                    float depth=Vector3.Dot(center-camera.transform.position,camera.transform.forward);
                    float focal=dimensions.Item2/(2*Mathf.Tan(fov*Mathf.Deg2Rad*.5f));
                    float physicalPixels=(slot.Line.startWidth+slot.Line.endWidth)*.5f*focal/depth;
                    float designPixels=physicalPixels*844f/dimensions.Item2;
                    float previewWidth=physicalPixels*480f/dimensions.Item2;
                    var right=Vector3.Cross(Vector3.up,camera.transform.forward).normalized;
                    var up=Vector3.Cross(camera.transform.forward,right).normalized;
                    Vector3 Project(Vector3 point)
                    {
                        var local=point-camera.transform.position;
                        float z=Vector3.Dot(local,camera.transform.forward);
                        return new Vector3(Vector3.Dot(local,right),Vector3.Dot(local,up),0)*focal/z;
                    }
                    float previewLength=Vector3.Distance(Project(slot.Line.points[0]),Project(slot.Line.points[1]))*480f/dimensions.Item2;
                    float alpha=(slot.Line.startColor.a+slot.Line.endColor.a)*.5f;
                    minimumWidth=Math.Min(minimumWidth,designPixels);minimumAlpha=Math.Min(minimumAlpha,alpha);
                    minimumPreviewWidth=Math.Min(minimumPreviewWidth,previewWidth);
                    minimumPreviewLength=Math.Min(minimumPreviewLength,previewLength);
                    good&=slot.Line.enabled&&designPixels>=2.57f&&previewWidth>=1.2f&&previewLength>=3f&&alpha>=.60f;
                }
                if(!good)failures++;
                cases++;
            }
            Console.WriteLine($"PROJECTION OBSERVER: {cases} camera/shot cases at390x844/1080x2400 and downscaled480hGameView; firstthree30Hzframes, minimum mid-width {minimumWidth:F3} reference-pixels / {minimumPreviewWidth:F3} preview-pixels, projected length {minimumPreviewLength:F3} preview-pixels, mid-alpha {minimumAlpha:F3}; failures{failures}. Pinhole ribbon projection only: not native rasterization, body occlusion, FXAA or Game View.");
            Need(failures==0,"Tracer must remain readable for the first three30Hzframes at the actual game camera and480hpreview, with≥1.2 preview-pixel mid-width,≥3 preview-pixel projected length and≥.60 mid-alpha");
        }
    }
}
static class TracerProbe
{
    static int Main(string[] args){try{ZombieSurvivalRun.ProbeEffects.Check(args);return 0;}catch(Exception e){Console.WriteLine(e);return 1;}}
}
