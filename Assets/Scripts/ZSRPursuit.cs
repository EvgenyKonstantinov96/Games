using UnityEngine;

namespace ZombieSurvivalRun
{
    // A cosmetic formation. Actual contact and damage remain on the gap clock.
    internal struct ZSRPursuit
    {
        bool approaching;
        float blend, x, depth, yaw;
        internal static float Enter(int row) => 14f - 2f * row;

        internal bool Step(int row,float gap,float heroX,float clock,float dt,out Vector3 position,out float heading)
        {
            float side = row==0 ? -1f : row==1 ? 1f : 0f;
            float target = Mathf.Clamp(heroX,-3.15f,3.15f) + side*1.22f + .105f*Mathf.Sin(clock*2.7f+row*2.1f);
            // Enter from below the frame, hold through minor fluctuations in gap.
            if (dt>0)
            {
                approaching = gap < Enter(row) + (approaching ? 1.5f : 0f);
                if (blend==0 && approaching)
                {
                    x=target;
                    depth=-5.6f;
                    yaw=0;
                }
                if (blend>0 || approaching)
                {
                    blend=Mathf.MoveTowards(blend,approaching?1:0,dt*(approaching?2.45f:1.75f));
                    float lead=-1.05f-.165f*Mathf.Clamp(gap,0,16) - (row==2?1.35f:.16f*row);
                    depth=Mathf.Lerp(depth,lead,1f-Mathf.Exp(-8f*dt));
                    float turn=Mathf.Clamp((target-x)*19f,-23f,23f);
                    yaw=Mathf.Lerp(yaw,turn,1f-Mathf.Exp(-10f*dt));
                    x=Mathf.Lerp(x,target,1f-Mathf.Exp(-8f*dt));
                }
            }
            heading=yaw;
            position=new Vector3(x,0,Mathf.Lerp(-5.6f,depth,blend*blend*(3f-2f*blend)));
            return blend>0;
        }
    }
}
