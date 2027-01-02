using System;
using UnityEngine;

namespace ZombieSurvivalRun
{
    public sealed partial class ZSRGame
    {
        internal readonly ZSRAdPolicy Ads=new ZSRAdPolicy();
#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
        AndroidJavaObject adHost;
#endif
        internal bool RescuePending {get;private set;}
        internal bool GiftOpen;
        internal bool GiftAvailable => ZSRAdPolicy.Available(Expedition.Day,Read("adGiftDate"));
        internal int GiftStep => Math.Clamp(Read("adGiftStep"),0,6);
#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
        internal bool AdsOnline => adHost != null;
        internal bool AdsPreview => ZSRAdPolicy.Units(Debug.isDebugBuild) == ZSRAdPolicy.Demo;
#else
        internal bool AdsOnline => false;
        internal bool AdsPreview => true;
#endif
        internal bool AdError;
#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
        Action afterAd;
        bool previousAudio;
        float pollAt, deadline;
        int activeToken, giftDay, giftIndex;
        (int width,int top,int height) banner;
#endif

        void OpenAds()
        {
#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
            try
            {
                using var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity=player.GetStatic<AndroidJavaObject>("currentActivity");
                adHost=new AndroidJavaObject("com.zombiesurvival.ads.FloorAds",activity,
                    ZSRAdPolicy.Units(Debug.isDebugBuild));
            }
            catch(Exception e) { Debug.LogWarning("Ads unavailable: "+e.Message); }
#endif
        }

        void CloseAds()
        {
#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
            if(Ads.Busy) AudioListener.pause=previousAudio;
            try { adHost?.Call("dispose"); }
            catch(Exception e) { Debug.LogWarning(e.Message); }
            adHost?.Dispose();
            adHost=null;
            banner=default;
            for(int i=0;i<4;i++)Ads.Loaded(i,false);
#endif
        }

        internal void ReserveBanner(int width,int top,int height)
        {
#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
            if(adHost==null || banner==(width,top,height))return;
            banner=(width,top,height);
            try { adHost.Call("reserve",width,top,height); }
            catch(Exception e) { Debug.LogWarning(e.Message); }
#endif
        }

#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
        void AdRefresh() => GetComponent<ZSRInterface>()?.RedrawAds();
#endif
        void PollAds()
        {
#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
            if(adHost==null)return;
            if(IsRunning)Ads.Tick(Math.Min(.1f,Time.unscaledDeltaTime));
            float now=Time.realtimeSinceStartup;
            if(now<pollAt)return;
            pollAt=now+(Ads.Busy ? .08f : IsRunning ? 1f : .45f);
            try
            {
                for(int n=0;n<16;n++)
                {
                    string msg=adHost.Call<string>("poll");
                    if(string.IsNullOrEmpty(msg))break;
                    if(msg.Length<6 || !int.TryParse(msg.Substring(5),out int id))continue;
                    string kind=msg.Substring(0,5);
                    if(kind=="ready" || kind=="empty")
                    {
                        if((uint)id>=4)continue;
                        Ads.Loaded(id,kind=="ready");
                        if((RescuePending && id==0) || (GiftOpen && id==2) || (State==ZSRState.Victory && id==1))AdRefresh();
                    }
                    else if(kind=="grant" || kind=="close")CompleteAd(id,kind=="grant");
                }
            }
            catch(Exception e) { Debug.LogWarning(e.Message); CloseAds();CompleteAd(activeToken,false); AdRefresh(); }
            if(Ads.Busy && now>deadline && Application.isFocused)
            {
                CloseAds();
                CompleteAd(activeToken,false);
                OpenAds();
                AdRefresh();
            }
#endif
        }

        internal void RequestAd(Placement slot,Action next=null)
        {
#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
            if(Ads.Busy)return;
            if(slot==Placement.Gift && (!GiftOpen || !GiftAvailable || State!=ZSRState.Menu))return;
            if(slot==Placement.Rescue && !RescuePending)return;
            if((slot==Placement.Double || slot==Placement.Break) && State!=ZSRState.Victory)return;
            int id=adHost==null?0:Ads.Begin(slot);
            if(id==0) { next?.Invoke();return; }
            giftDay=Expedition.Day;
            giftIndex=GiftStep;
            activeToken=id;
            afterAd=next;
            previousAudio=AudioListener.pause;
            AudioListener.pause=true;
            deadline=Time.realtimeSinceStartup+150;
            AdError=false;
            try { adHost.Call("show",(int)slot,id.ToString()); }
            catch(Exception e) { Debug.LogWarning(e.Message);CompleteAd(id,false); }
#else
            next?.Invoke();
#endif
        }

#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
        void CompleteAd(int id,bool earned)
        {
            if(!Ads.End(id,earned))return;
            AudioListener.pause=previousAudio;
            var next=afterAd;
            afterAd=null;
            AdError=!earned && Ads.Current!=Placement.Break;
            if(Ads.Current==Placement.Rescue && RescuePending)
            {
                if(earned)ResumeRun();
                else DeclineRescue();
            }
            else if(earned && Ads.Current==Placement.Double && State==ZSRState.Victory)
                Credit(Payout);
            else if(earned && Ads.Current==Placement.Gift && State==ZSRState.Menu &&
                ZSRAdPolicy.Available(giftDay,Read("adGiftDate")) && GiftStep==giftIndex)
            {
                Write("adGiftDate",giftDay);
                Write("adGiftStep",ZSRAdPolicy.Next(giftIndex));
                Credit(ZSRAdPolicy.Gift(giftIndex));
            }
            next?.Invoke();
            AdRefresh();
        }

        void Credit(int amount)
        {
            Coins=ZSRAdPolicy.Add(Coins,amount);
            progressStore.SetInt("zsr40_coins",Coins);
            progressStore.Save();
        }

#endif

        bool OfferRescue()
        {
            if(Hero.Health>0 || Ads.Rescued ||
                State!=ZSRState.Playing || Elapsed>=LevelLength+(IsBossLevel?Plan.BossOvertime:0))return false;
            RescuePending=true;
            State=ZSRState.Paused;
            frameClock=default;
            CancelGesture();
            combatEffects.SetPaused(true);
            if(chapterAir!=null)chapterAir.Pause();
            return true;
        }

        internal void DeclineRescue()
        {
            if(!RescuePending || Ads.Busy)return;
            RescuePending=false;
            combatEffects.SetPaused(false);
            Finish(false);
        }

#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
        void ResumeRun()
        {
            RescuePending=false;
            Run.ClearAcid();
            Hero.Health=(Hero.MaxHealth*3+4)/5;
            shieldTimer=Math.Max(shieldTimer,3f);
            Ammo=Magazine;
            reloading=false;
            reloadTimer=shootTimer=DamageFlash=0;
            for(int i=enemies.Count-1;i>=0;i--)
            {
                var enemy=enemies[i];
                if(enemy.Kind!=ZombieType.Boss && (enemy.transform.position-Hero.transform.position).sqrMagnitude<9)
                    RecycleZombie(enemy);
            }
            TogglePause();
        }
#endif
    }
}
