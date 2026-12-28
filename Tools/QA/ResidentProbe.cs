using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZombieSurvivalRun
{
    // Deliberately omit all animation tracks. The rig must be restored by Step.
    static class Expedition { public const int MedicAt=25, MechanicAt=115; }
    class AnimationClip {}
    class PlayableGraph
    {
        public void Connect(AnimationClipPlayable c, int i, AnimationMixerPlayable m, int j) {}
    }
    class AnimationClipPlayable
    {
        public static AnimationClipPlayable Create(PlayableGraph g, AnimationClip c) => new();
        public void SetApplyFootIK(bool enable) {}
        public void SetTime(double time)
        {
            if (!(time >= 0 && (time <= 1 || time >= 7.26 && time <= 8.41))) throw new Exception("Invalid take time");
        }
    }
    class AnimationMixerPlayable
    {
        public static AnimationMixerPlayable Create(PlayableGraph g,int count) => new();
        public void SetInputWeight(int i,float weight)
        {
            if (!(weight >= 0 && weight <= 1)) throw new Exception("Invalid blend");
        }
    }

    static class ResidentProbe
    {
        static void Main()
        {
            for (int room=0;room<4;room++)
            {
                var root = new Transform();
                var bones = new Dictionary<string,Transform>();
                Transform Bone(string name,Transform parent,float x,float y)
                {
                    var node = new Transform { parent=parent, localPosition=new Vector3(x,y,0) };
                    bones.Add(name,node);
                    return node;
                }
                var spine=Bone("Spine",root,0,1.1f);
                Bone("Head",spine,0,.5f);
                foreach(var side in new[]{"L","R"})
                {
                    var arm=Bone("UpperArm"+side,spine,side=="L"?-.2f:.2f,.3f);
                    var elbow=Bone("Forearm"+side,arm,0,-.31f);
                    Bone("Hand"+side,elbow,0,-.29f);
                }
                var person=new Resident(root,bones,new PlayableGraph(),new AnimationClip());
                float reach=0;
                for(int frame=0;frame<7200;frame++)
                {
                    float t=frame/60f;
                    person.Step(room,t);
                    foreach(var node in bones.Values)
                        if (node.localRotation.V != Quaternion.identity.V) throw new Exception("Accumulated local pose");
                    person.Work(room,t);
                    foreach(var node in bones.Values)
                        if (!float.IsFinite(node.position.sqrMagnitude)) throw new Exception("Nonfinite pose");
                    reach=Math.Max(reach,root.InverseTransformPoint(bones["HandR"].position).z);
                }
                if(reach<.1f) throw new Exception("Hand inactive");
            }
            Console.WriteLine("RESIDENT PASS: four rooms × 7200 frames without keyed rotations, active arms, finite pose and no accumulated offsets.");
        }
    }
}
