using System;
using UnityEngine;

// Offline two-leg geometry observer. The capsule is a narrow proxy for the boot interior.
internal sealed class FootSpacingProbe
{
    internal sealed class Summary
    {
        public float MinAnkleWidth = float.PositiveInfinity, MaxAnkleWidth = float.NegativeInfinity;
        public float MinKneeWidth = float.PositiveInfinity, MinSoleDistance = float.PositiveInfinity;
        public float MinShinDistance = float.PositiveInfinity, MaxWidthHipRatio;
        public float LongestCrossSeconds, LongestCoreOverlapSeconds;

        public void Include(Summary run)
        {
            MinAnkleWidth = Math.Min(MinAnkleWidth, run.MinAnkleWidth);
            MaxAnkleWidth = Math.Max(MaxAnkleWidth, run.MaxAnkleWidth);
            MinKneeWidth = Math.Min(MinKneeWidth, run.MinKneeWidth);
            MinSoleDistance = Math.Min(MinSoleDistance, run.MinSoleDistance);
            MinShinDistance = Math.Min(MinShinDistance, run.MinShinDistance);
            MaxWidthHipRatio = Math.Max(MaxWidthHipRatio, run.MaxWidthHipRatio);
            LongestCrossSeconds = Math.Max(LongestCrossSeconds, run.LongestCrossSeconds);
            LongestCoreOverlapSeconds = Math.Max(LongestCoreOverlapSeconds, run.LongestCoreOverlapSeconds);
        }
    }

    sealed class Boot
    {
        public readonly Transform knee, ankle;
        readonly Vector3 coreBack, coreFront;
        public readonly float coreRadius;

        public Boot(Transform root, Transform knee, Transform ankle)
        {
            this.knee = knee;
            this.ankle = ankle;
            float scale = (ankle.position - root.position).y / .095f;
            // On both shipped FBXs the weighted footwear reaches about -76..+209 mm in Z
            // and -83 mm in Y from the ankle. Keep this rounded core inside the midfoot.
            Vector3 center = ankle.position - root.up * (.045f * scale);
            coreRadius = .032f * scale;
            coreBack = ankle.InverseTransformPoint(center - root.forward * (.018f * scale));
            coreFront = ankle.InverseTransformPoint(center + root.forward * (.115f * scale));
        }

        public Vector3 Back => ankle.TransformPoint(coreBack);
        public Vector3 Front => ankle.TransformPoint(coreFront);
    }

    readonly Transform actor;
    readonly Boot left, right;
    readonly float hipWidth, orientation;
    float crossed, overlapping;
    internal Summary Result { get; } = new();

    public FootSpacingProbe(Transform actor, Transform leftKnee, Transform leftFoot, Transform rightKnee, Transform rightFoot)
    {
        this.actor = actor;
        left = new Boot(actor,leftKnee,leftFoot);
        right = new Boot(actor,rightKnee,rightFoot);
        float signedHip = Vector3.Dot(rightKnee.parent.position - leftKnee.parent.position, actor.rotation * Vector3.right);
        hipWidth = Math.Abs(signedHip);
        if (hipWidth < .01f) throw new ArgumentException("Hip width required from the bind pose");
        orientation = Math.Sign(signedHip);
    }

    internal void Measure(float dt)
    {
        Vector3 side = actor.rotation * Vector3.right;
        side.y = 0f;
        side = orientation * side.normalized;
        float width = Vector3.Dot(right.ankle.position - left.ankle.position, side);
        Result.MinAnkleWidth = Math.Min(Result.MinAnkleWidth,width);
        Result.MaxAnkleWidth = Math.Max(Result.MaxAnkleWidth,width);
        Result.MaxWidthHipRatio = Math.Max(Result.MaxWidthHipRatio,width / hipWidth);
        Result.MinKneeWidth = Math.Min(Result.MinKneeWidth,Vector3.Dot(right.knee.position - left.knee.position,side));
        float bootDistance = SegmentDistance(left.Back,left.Front,right.Back,right.Front);
        Result.MinSoleDistance = Math.Min(Result.MinSoleDistance,bootDistance);
        Result.MinShinDistance = Math.Min(Result.MinShinDistance,
            SegmentDistance(left.knee.position,left.ankle.position,right.knee.position,right.ankle.position));
        crossed = width < 0f ? crossed + dt : 0f;
        overlapping = bootDistance < left.coreRadius + right.coreRadius ? overlapping + dt : 0f;
        Result.LongestCrossSeconds = Math.Max(Result.LongestCrossSeconds,crossed);
        Result.LongestCoreOverlapSeconds = Math.Max(Result.LongestCoreOverlapSeconds,overlapping);
    }

    // Closest points of two finite nonzero segments. Clamp each closest point to its
    // own segment, then recover the corresponding point on the other segment.
    static float SegmentDistance(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Vector3 u = b-a, v = d-c, w = a-c;
        float uu = u.sqrMagnitude, uv = Vector3.Dot(u,v), vv = v.sqrMagnitude;
        float uw = Vector3.Dot(u,w), vw = Vector3.Dot(v,w);
        float det = uu*vv-uv*uv;
        float s = det > 1e-10f ? Math.Clamp((uv*vw-vv*uw)/det,0f,1f) : 0f;
        float t = (uv*s+vw)/vv;
        if (t < 0f) { t = 0f; s = Math.Clamp(-uw/uu,0f,1f); }
        else if (t > 1f) { t = 1f; s = Math.Clamp((uv-uw)/uu,0f,1f); }
        return (w+u*s-v*t).magnitude;
    }
}
