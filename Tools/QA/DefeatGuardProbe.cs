using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZombieSurvivalRun
{
    // Callback/scene observers only. Vector math is the actual Unity managed API.
    sealed class Pose { public Vector3 position=Vector3.zero; }
    sealed class HeroState
    {
        public int Health=20,MaxHealth=132,Uses;
        public bool IsUsingItem=false;
        public Vector3 ItemOrigin=>Vector3.zero;
        public object ItemAnchor=>null;
        public readonly Pose transform=new();
        public Vector3 VisualFeet=>transform.position;
        public void UseItem(bool medical){Uses++;}
    }
    sealed class Effects
    {
        public int Calls, PauseCalls;
        public bool Paused;
        public void CoinPickup(Vector3 position) { Calls++; }
        public void BonusPickup(Vector3 position, Color tint) { Calls++; }
        public void SetPaused(bool paused) { PauseCalls++; Paused = paused; }
        public void Heal(Vector3 hand,Vector3 body,bool kit,object anchor=null){Calls++;}
    }
    sealed class Audio { public void PlayOneShot(object clip,float volume){} }
    sealed class ZSRGrenadeFlight
    {
        public ZSRGrenadeFlight(Pose parent,Effects effects,Vector3 hand,int level,float ratio=1f) { }
    }
    sealed class ZSRSupportDrone
    {
        public static ZSRSupportDrone Launch(Pose parent, Vector3 position) => new();
    }
    sealed class Air
    {
        public bool Paused;
        public void Pause() => Paused=true;
        public void Play() => Paused=false;
    }
    partial class MedicalGame
    {
        readonly ZSRAdPolicy Ads = new();
        bool RescuePending => false;
        bool Equipped(int id)=>true;
        readonly ExpeditionRun Run=new(); int Earned;

        ZSRState State=ZSRState.Playing;
        ZSRFrameClock frameClock;
        bool IsRunning => State==ZSRState.Playing;
        int ClearedLevel, Medkits=2, Grenades=2, Drones=2, canceledGestures;
        readonly HeroState worldRoot=new();
        readonly Air chapterAir=new();
        readonly List<ZSRGrenadeFlight> grenadesInFlight=new();
        float DepthRatio=>.3f;
        ZSRSupportDrone drone;
        float droneTimer, droneShotTimer;
        float doubleTimer, rapidTimer, shieldTimer, magnetTimer;
        int GateRank => Run.gateRank;
        float BaseBonusDuration(BonusKind kind) => kind == BonusKind.RapidFire ? 11f : 12f;
        void CancelGesture() => canceledGestures++;
        readonly HeroState Hero=new();
        readonly Effects combatEffects=new();
        readonly Audio audioSource=new();
        readonly object winAudio=new(),coinAudio=new();
        int ItemLevel(ItemType item)=>0;
        void Notify(string message,float seconds){}
        static void Need(bool condition,string label){if(!condition)throw new Exception(label);}

        public static void Check()
        {
            var upgraded = new MedicalGame();
            upgraded.Run.gateRank=10;
            upgraded.Hero.Health=1;
            upgraded.ApplyBonus(BonusKind.Heal);
            Need(upgraded.Hero.Health==66, "Researched healing");
            upgraded.ApplyBonus(BonusKind.RapidFire);
            Need(upgraded.rapidTimer==13.5f && upgraded.BonusDuration(BonusKind.Turret)==12f, "Gate extension must exclude drone");
            var chain = new MedicalGame();
            chain.ApplyBonus(BonusKind.Shield);
            chain.ApplyBonus(BonusKind.Shield);
            Need(chain.Earned==0 && chain.Run.charge==0, "Repeat rewarded");
            chain.ApplyBonus(BonusKind.Magnet,false);
            Need(chain.Earned==25 && chain.Run.charge==12 && chain.Run.linkTime==0, "Missing combo");
            chain.ApplyBonus(BonusKind.RapidFire);
            chain.Run.Tick(12f,1f,0f,12f);
            chain.ApplyBonus(BonusKind.Shield);
            Need(chain.Earned==25 && chain.Run.charge==12, "Expired combo");
            chain.Hero.Health=0;
            chain.ApplyBonus(BonusKind.DoubleDamage);
            Need(chain.Earned==25 && chain.Run.charge==12, "Post-defeat combo");
            var single = new ExpeditionRun();
            Need(!single.LinkGate(BonusKind.RapidFire,false) && single.linkTime==0, "Unreachable last pair");
            foreach (var first in Enum.GetValues<BonusKind>())
            foreach (var last in Enum.GetValues<BonusKind>())
            {
                var pair = new ExpeditionRun {gap=25f};
                Need(!pair.LinkGate(first), "first gate");
                pair.Tick(8,1,0,8);
                Need(pair.LinkGate(last,false)==(first!=last), "link eligibility");
                LinkEffect expected=first==last ? LinkEffect.None :
                    last is BonusKind.Shield or BonusKind.Heal ? LinkEffect.Escape :
                    last is BonusKind.Magnet or BonusKind.Gold ? LinkEffect.Salvage : LinkEffect.Volley;
                Need(pair.linkEffect==expected && pair.linkLeft==(first==last?0f:4f), "wrong effect");
                if(expected==LinkEffect.Escape) Need(pair.gap==pair.MaxGap, "uncapped escape");
                pair.Tick(0,1,0,0);
                Need(pair.linkEffect==expected,"pause");
                pair.Tick(4,1,0,4);
                Need(pair.linkEffect==LinkEffect.None && pair.linkLeft==0 && pair.charge==(first==last?0:12),"expiry");
            }
            var offers = new ExpeditionRun();
            offers.LinkGate(BonusKind.Magnet);
            offers.Offer(BonusKind.Magnet,BonusKind.Triple);
            Need(offers.hasOffer && offers.LinkOffer(BonusKind.Triple,15)=="МАЛО HP" &&
                 offers.LinkOffer(BonusKind.Triple,16)=="УРОН" && offers.LinkOffer(BonusKind.Magnet,16)=="ПОВТОР", "preview");
            offers.Tick(12,1,0,12);
            Need(!offers.hasOffer,"expired preview");
            var escape = new ExpeditionRun {gap=12f};
            escape.LinkGate(BonusKind.Turret);escape.LinkGate(BonusKind.Heal);
            escape.Tick(3.9f,.6f,0,3.9f);
            Need(escape.gap==17f,"escape");
            escape.Tick(.2f,.6f,0,.2f);
            Need(Math.Abs(escape.gap-16.58f)<.001f,"partial expiry");
            var wallet = new MedicalGame();
            wallet.ApplyBonus(BonusKind.RapidFire);wallet.ApplyBonus(BonusKind.Magnet,false);
            wallet.CollectCoin(10,default);
            Need(wallet.Earned==40,"salvage");
            wallet.Run.Tick(4,1,0,4);
            wallet.CollectCoin(10,default);
            Need(wallet.Earned==50,"expired salvage");
            Console.WriteLine("LINK EFFECT PASS: 256 ordered pairs, cap, brake, split expiry, pause and pickup wallet.");
            var powers = new ExpeditionRun();
            foreach(var route in new[]{Route.Campaign,Route.LastMag})
            foreach(int hp in new[]{15,16})
            for(int mask=0;mask<1024;mask++)
            {
                powers.route=route;
                int available=0;
                for(int i=0;i<10;i++)
                {
                    powers.powers[i]=(mask>>i)&1;
                    if(powers.powers[i]==0 && (i!=0 || hp>15) && (i!=1 || !powers.Limited))available++;
                }
                for(int i=0;i<10;i++)
                {
                    int choice=powers.ChoosePower(i,hp);
                    Need((choice<0)==(available==0) && (choice<0 || powers.powers[choice]==0 &&
                        (choice!=0 || hp>15) && (choice!=1 || !powers.Limited)), "Unsafe special gate");
                }
            }
            Console.WriteLine("GATE LINK PASS: repeat, pair, expiry, defeat, 40960 power offers including LastMag and low HP.");
            foreach (var first in new[] { BonusKind.RapidFire, BonusKind.DoubleDamage })
            {
                var other = first == BonusKind.DoubleDamage ? BonusKind.RapidFire : BonusKind.DoubleDamage;
                var run = new MedicalGame();
                run.ApplyBonus(first);
                run.TickBonuses(8f);
                run.ApplyBonus(other);
                Need(run.BonusRemaining(first)==run.BonusDuration(first)-8f &&
                     run.BonusRemaining(other)==run.BonusDuration(other), "Clobbered bonus");
                run.ApplyBonus(BonusKind.Shield);
                run.ApplyBonus(BonusKind.Magnet);
                run.ApplyBonus(BonusKind.Turret);
                run.TickBonuses(4f);
                Need(run.BonusRemaining(first)==0f && run.BonusRemaining(other)>0f, "Independent expiry");
                run.ApplyBonus(other);
                Need(run.BonusRemaining(other)==run.BonusDuration(other), "Unbounded stacking");
                Need(run.shieldTimer==8f && run.magnetTimer==8f && run.droneTimer==8f, "Separate clocks");
                run.TickBonuses(40f);
                foreach(var kind in Enum.GetValues<BonusKind>()) Need(run.BonusRemaining(kind)==0f,"Nonzero timer");
                run.Hero.Health=run.Hero.MaxHealth-1;
                run.ApplyBonus(BonusKind.Heal);
                Need(run.Hero.Health==run.Hero.MaxHealth && run.Medkits==2, "Overheal");
                run.ApplyBonus(BonusKind.Heal);
                Need(run.Medkits==3, "Full HP gate wasted");
                run.TogglePause();
                run.ApplyBonus(first);
                run.TogglePause();
                run.Hero.Health=0;
                foreach(var kind in Enum.GetValues<BonusKind>()) run.ApplyBonus(kind);
                Need(run.Medkits==3 && run.Hero.Health==0 && run.BonusRemaining(first)==0f &&
                     run.droneTimer==0f && run.shieldTimer==0f && run.magnetTimer==0f, "Stale pickup");
            }
            Console.WriteLine("GATE PASS: both power orders, independent expiry, refresh bounds, five clocks, heal, full HP, pause and defeat.");
            var g=new MedicalGame();g.Hero.Health=0;g.UseMedkit();
            Need(g.Hero.Health==0&&g.Medkits==2&&g.Hero.Uses==0&&g.combatEffects.Calls==0,
                "Defeated survivor used or consumed a medkit");
            g.HealHero(100,false);
            Need(g.Hero.Health==0&&g.combatEffects.Calls==0,"Queued gate healing revived a defeated survivor");
            g=new MedicalGame();g.Run.Burn(20);g.UseMedkit();
            Need(g.Run.AcidDamage(4f)==0,"Medkit must stop ongoing burn");
            Need(g.Hero.Health==60&&g.Medkits==1&&g.Hero.Uses==1&&g.combatEffects.Calls==1,
                "Living survivor medical behavior changed");
            foreach (int cleared in new[]{24,25,1000})
            {
                g=new MedicalGame{ClearedLevel=cleared};
                g.UseMedkit();
                Need(g.Hero.Health==(cleared<25?60:70)&&g.Medkits==1,"Medic unlock and saved progress");
            }
            g=new MedicalGame();g.Hero.Health=g.Hero.MaxHealth;g.UseMedkit();
            Need(g.Medkits==2&&g.combatEffects.Calls==0,"Full-health medical input consumed an item");
            g=new MedicalGame();g.State=ZSRState.Paused;g.UseMedkit();g.HealHero(40,true);
            Need(g.Hero.Health==20&&g.Medkits==2&&g.combatEffects.Calls==0,"Inactive run accepted healing");
            CheckQueuedActions();
            Console.WriteLine("MEDICAL GUARD PASS: actual UseMedkit/HealHero, zero HP input and queued gate, living heal, full HP, inactive run. Scene observers, not PlayMode.");
        }

        static void CheckQueuedActions()
        {
            var g=new MedicalGame();
            // A contact can be lethal after the game Update. EventSystem processes input
            // on the next frame before the game switches from Playing to Defeat.
            g.Hero.Health=0;
            g.ThrowGrenade(); g.UseDrone(); g.TogglePause();
            Need(g.Grenades==2 && g.grenadesInFlight.Count==0 && g.Hero.Uses==0,
                "Zero-HP runner consumed/threw a grenade");
            Need(g.Drones==2 && g.drone==null,"Zero-HP runner deployed a drone");
            Need(g.IsRunning && g.canceledGestures==0 && g.combatEffects.PauseCalls==0 && !g.chapterAir.Paused,
                "Pause intercepted the pending defeat");
            g=new MedicalGame();
            g.frameClock.Advance(.14f);
            g.TogglePause();
            Need(g.State==ZSRState.Paused && g.combatEffects.Paused && g.chapterAir.Paused && g.canceledGestures==1,
                "Living runner cannot pause normally");
            Need(g.frameClock.Step==0f,"Pause kept a stale simulation step");
            g.ThrowGrenade();g.UseDrone();
            Need(g.Grenades==2 && g.Drones==2 && g.drone==null && g.grenadesInFlight.Count==0,
                "Paused callbacks consumed equipment");
            g.TogglePause();g.ThrowGrenade();g.UseDrone();
            Need(Math.Abs(g.frameClock.Advance(.02f)-.02f)<.00001f,"A pre-pause hitch still drives the resumed run");
            Need(g.IsRunning && !g.combatEffects.Paused && !g.chapterAir.Paused && g.canceledGestures==2,
                "Resume failed to restore the running state");
            Need(g.Grenades==1 && g.grenadesInFlight.Count==1 && g.Hero.Uses==1 && g.Drones==1 && g.drone!=null,
                "Living runner could not use equipment exactly once");
            Need(g.droneTimer == 12f && g.droneShotTimer == .25f, "First launch must start both timers");
            var support = g.drone;
            g.droneTimer = 4f;
            g.droneShotTimer = .1f;
            g.UseDrone();
            Need(g.drone == support && g.Drones == 1 && g.droneTimer == 4f && g.droneShotTimer == .1f,
                "Duplicate manual deployment consumed a charge or reset active support");
            g.StartDrone();
            Need(g.droneShotTimer == .1f, "Refreshing a drone delayed its next shot");
            Need(g.drone == support && g.Drones == 1 && g.droneTimer == 12f,
                "A support gate must refresh the existing drone for free");
            g.droneTimer = 0f;
            g.drone = null;
            g.UseDrone();
            Need(g.drone != null && g.Drones == 0 && g.droneTimer == 12f, "Expired support blocked a fresh charge");
            Console.WriteLine("DRONE PASS: actual StartDrone and UseDrone, duplicate tap, free refresh and post-expiry use.");
            g.TogglePause();g.Hero.Health=0;g.TogglePause();
            Need(g.IsRunning,"Already-paused zero-HP state cannot resume to process defeat");
            Console.WriteLine("DEFEAT INPUT PASS: actual ThrowGrenade, UseDrone and TogglePause; queued zero-HP input, living use, pause/resume and inventory effects. Scene observers.");
        }
    }
}
static class DefeatGuardProbe
{
    static void Main()=>ZombieSurvivalRun.MedicalGame.Check();
}
