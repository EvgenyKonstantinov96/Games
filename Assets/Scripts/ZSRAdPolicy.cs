using System;

namespace ZombieSurvivalRun
{
    internal enum Placement { Rescue, Double, Gift, Break }

    internal sealed class ZSRAdPolicy
    {
        internal const string Production = "R-M-20779093-1,R-M-20779093-2,R-M-20779093-6,R-M-20779093-4,R-M-20779093-3";
        internal const string Demo = "demo-rewarded-yandex,demo-rewarded-yandex,demo-rewarded-yandex,demo-interstitial-yandex,demo-banner-yandex";
        internal static string Units(bool development)
        {
#if ZSR_PLAY_DEMO
            return Demo;
#else
            return development ? Demo : Production;
#endif
        }
        static readonly int[] Values = {100,150,200,300,450,650,1000};
        internal static int Gift(int step) => Values[Math.Clamp(step,0,6)];
        internal static int Next(int step) => (Math.Clamp(step,0,6)+1)%7;
        internal static bool Available(int day,int last) => day>last;
        internal static int Add(int balance,int reward) => (int)Math.Min(999999999L,(long)balance+Math.Max(0,reward));

        readonly bool[] ready = new bool[4];
        int sequence, active, victories;
        float played;
        bool voluntary;
        internal bool Busy => active!=0;
        internal bool Rescued {get;private set;}
        internal bool Doubled {get;private set;}
        internal bool Ready(Placement slot) => !Busy && ready[(int)slot];
        internal void Loaded(int slot,bool available) => ready[slot]=available;
        internal void Tick(float dt) => played=Math.Min(180f,played+dt);
        internal void Start() { Rescued=Doubled=voluntary=false; }
        internal void Won(int cleared) { if(cleared>5) victories=Math.Min(3,victories+1); }
        internal bool Due => victories>=3 && played>=180f && !voluntary && Ready(Placement.Break);
        internal int Begin(Placement slot)
        {
            if(!Ready(slot) || (slot==Placement.Double && Doubled) ||
               (slot==Placement.Rescue && Rescued) || (slot==Placement.Break && !Due)) return 0;
            ready[(int)slot]=false;
            Current=slot;
            if(slot!=Placement.Break) voluntary=true;
            played=0;
            victories=0;
            return active=++sequence;
        }
        internal Placement Current {get;private set;}
        internal bool End(int token,bool earned)
        {
            if(!Busy || active!=token)return false;
            active=0;
            if(earned && Current==Placement.Rescue) Rescued=true;
            if(earned && Current==Placement.Double) Doubled=true;
            return true;
        }
    }
}
