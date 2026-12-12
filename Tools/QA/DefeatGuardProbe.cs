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
        ZSRState State=ZSRState.Playing;
        ZSRFrameClock frameClock;
        bool IsRunning => State==ZSRState.Playing;
        int Medkits=2, Grenades=2, Drones=2, canceledGestures;
        readonly HeroState worldRoot=new();
        readonly Air chapterAir=new();
        readonly List<ZSRGrenadeFlight> grenadesInFlight=new();
        float DepthRatio=>.3f;
        ZSRSupportDrone drone;
        float droneTimer, droneShotTimer;
        float BonusDuration(BonusKind kind) => kind == BonusKind.Turret ? 12f : 0f;
        void CancelGesture() => canceledGestures++;
        readonly HeroState Hero=new();
        readonly Effects combatEffects=new();
        readonly Audio audioSource=new();
        readonly object winAudio=new();
        int ItemLevel(ItemType item)=>0;
        void Notify(string message,float seconds){}
        static void Need(bool condition,string label){if(!condition)throw new Exception(label);}

        public static void Check()
        {
            var g=new MedicalGame();g.Hero.Health=0;g.UseMedkit();
            Need(g.Hero.Health==0&&g.Medkits==2&&g.Hero.Uses==0&&g.combatEffects.Calls==0,
                "Defeated survivor used or consumed a medkit");
            g.HealHero(100,false);
            Need(g.Hero.Health==0&&g.combatEffects.Calls==0,"Queued gate healing revived a defeated survivor");
            g=new MedicalGame();g.UseMedkit();
            Need(g.Hero.Health==60&&g.Medkits==1&&g.Hero.Uses==1&&g.combatEffects.Calls==1,
                "Living survivor medical behavior changed");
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
