using System;
using System.Collections.Generic;
using ZombieSurvivalRun;
using UnityEngine;

namespace UnityEngine
{
    static class Application {public static bool isMobilePlatform=>false; public static int targetFrameRate;}
    static class SystemInfo {public static int graphicsMemorySize=>4096;}
    static class QualitySettings {public static float lodBias,shadowDistance;}
    public readonly struct Color { public Color(float r,float g,float b){} }
    public static class Mathf
    {
        public static int Clamp(int x,int a,int b)=>Math.Clamp(x,a,b);
        public static int Min(int a,int b)=>Math.Min(a,b);
        public static int Max(int a,int b)=>Math.Max(a,b);
        public static int RoundToInt(float x)=>(int)MathF.Round(x);
    }
    // Explicit persistence stand-in. No native PlayerPrefs or Unity scene is used.
    public static class PlayerPrefs
    {
        public static readonly Dictionary<string,int> Values=new();
        public static int Saves;
        public static int GetInt(string key,int initial)=>Values.GetValueOrDefault(key,initial);
        public static void SetInt(string key,int value)=>Values[key]=value;
        public static void Save()=>Saves++;
        public static void Reset(){Values.Clear();Saves=0;}
    }
}
namespace ZombieSurvivalRun
{
    public sealed partial class ZSRGame
    {
        public int Eliminated,DialogueIndex;
        void AdvanceDialogue(){}
        void StartLevel(int level)=>PrepareExpedition();

        public const int MaxUpgradeLevel = ZSRLevelPlan.MaximumRank, MaxLevels = ZSRLevelPlan.Count;
        public ZSRState State = ZSRState.Levels;
        internal ZSRLevelPlan Plan = new(1);
        int Level => Plan.Level;
        public int ClearedLevel, SelectedHero, Payout;
        int Earned => 300;
        float Progress => 1f;
        bool Replaying => Level <= ClearedLevel;
        class NoScene { public int Health=100,MaxHealth=100; public void Die() {} public void PlayOneShot(object sound, float volume) {} }
        readonly NoScene Hero = new(), audioSource = new();
        readonly object winAudio = new();
        void ClearCombat() {}
        public void Win() => Finish(true);
        public void Load() => LoadProgress();
        public int UnlockedLevel=1,Coins=999999;
        public WeaponType Weapon=WeaponType.Pistol;
        internal int CampaignUpgradeCap=>ZSRLevelPlan.UpgradeCap(UnlockedLevel);
        public string Notice;
        void Notify(string message,float seconds)=>Notice=message;
    }
}
static class ArsenalProbe
{
    static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
    static void CheckTestSession()
    {
        PlayerPrefs.Reset();
        PlayerPrefs.SetInt("zsr40_unlocked", 26);
        PlayerPrefs.SetInt("zsr40_story_cleared", 25);
        PlayerPrefs.SetInt("zsr40_coins", 250000);
        PlayerPrefs.SetInt("zsr40_weapon", 1);
        PlayerPrefs.SetInt("zsr40_item_level_0", 2);
        var saved = new Dictionary<string, int>(PlayerPrefs.Values);
        var game = new ZSRGame();
        game.Load();
        game.ToggleTestProgress();
        Require(game.IsTesting && game.UnlockedLevel == 1000, "Test play did not unlock the map");
        game.SelectLevel(1000);
        game.SelectHero(1);
        game.SelectWeapon(WeaponType.Minigun);
        game.UpgradeWeapon(WeaponType.Minigun);
        game.UpgradeItem(ItemType.Medkit);
        game.Win();
        Require(game.ClearedLevel == 1000 && game.WeaponOwned(WeaponType.Minigun) &&
            game.WeaponLevelFor(WeaponType.Minigun) == 2 && game.ItemLevel(ItemType.Medkit) == 3,
            "Test purchases or victory were dropped");
        var next = new ZSRGame();
        next.Load();
        game.State = ZSRState.Levels;
        game.ToggleTestProgress();
        foreach (var restored in new[] { game, next })
            Require(!restored.IsTesting && restored.UnlockedLevel == 26 && restored.ClearedLevel == 25 &&
                restored.Plan.Level == 26 && restored.Coins == 250000 && restored.SelectedHero == 0 &&
                restored.Weapon == WeaponType.Rifle && !restored.WeaponOwned(WeaponType.Minigun) &&
                restored.ItemLevel(ItemType.Medkit) == 2, "Test data escaped its session");
        Require(PlayerPrefs.Saves == 0 && PlayerPrefs.Values.Count == saved.Count, "Test wrote permanent keys");
        foreach (var pair in saved) Require(PlayerPrefs.Values[pair.Key] == pair.Value, "Changed " + pair.Key);
        game.Win();
        Require(PlayerPrefs.GetInt("zsr40_story_cleared", 0) == 26 && PlayerPrefs.Saves == 1,
            "Normal save did not resume after leaving test mode");
        Console.WriteLine("PROFILE PASS: test launch, purchases, upgrades, victory, restoration and subsequent ordinary save.");
    }

    static void CheckRankBoundaries()
    {
        int checks = 0;
        foreach (WeaponType gun in Enum.GetValues(typeof(WeaponType)))
        {
            PlayerPrefs.Reset();
            var game = new ZSRGame();
            int unlock = game.WeaponUnlockLevel(gun);
            PlayerPrefs.SetInt("zsr40_weapon_owned_" + (int)gun, 1);
            int previousLevel = unlock;
            for (int rank = 2; rank <= ZSRLevelPlan.MaximumRank; rank++)
            {
                int required = ZSRLevelPlan.WeaponRankLevel(unlock, rank);
                int quote = game.WeaponUpgradeCost(gun);
                Require(required >= previousLevel && required <= 1000, "Campaign rank milestones");
                int saves = PlayerPrefs.Saves;
                game.Coins = quote;
                game.UnlockedLevel = required - 1;
                game.UpgradeWeapon(gun);
                Require(game.Coins == quote && game.WeaponLevelFor(gun) == rank - 1 &&
                    PlayerPrefs.Saves == saves, "Rank gate must preserve an existing loadout");
                game.UnlockedLevel = required;
                game.Coins--;
                game.UpgradeWeapon(gun);
                Require(game.Coins == quote - 1 && PlayerPrefs.Saves == saves, "One coin short");
                game.Coins++;
                game.UpgradeWeapon(gun);
                Require(game.Coins == 0 && game.WeaponLevelFor(gun) == rank &&
                    PlayerPrefs.Saves == saves + 1, "Charge exactly the quoted price once");
                previousLevel = required;
                checks++;
            }
            game.Coins = 999999;
            game.UnlockedLevel = 1000;
            game.UpgradeWeapon(gun);
            Require(game.Coins == 999999 && game.WeaponLevelFor(gun) == 20 &&
                PlayerPrefs.Saves == 19, "No charges over rank 20");
        }
        Require(ZSRLevelPlan.WeaponRankLevel(500,6)==510 && ZSRLevelPlan.WeaponRankLevel(1,20)==950,
            "Heavy weapon and late campaign thresholds");
        Console.WriteLine($"RANK PASS: {checks} upgrade boundaries, early attempt, shortfall, exact funds, persistence and cap.");
    }

    static void CheckExpedition()
    {
        PlayerPrefs.Reset();
        var g=new ZSRGame{State=ZSRState.Base};
        g.Equip(0,3);
        Require(g.Slot(0)==0,"Level lock");
        g.Equip(0,2);
        Require(g.Slot(0)==2 && g.Slot(2)==0,"Exchange equipped tools");
        PlayerPrefs.SetInt("zsr41_slot1",99);
        Require(g.Slot(0)==0 && g.Slot(1)==1,"Recover invalid save");
        g.UnlockedLevel=600;
        g.Equip(0,12);
        Require(Expedition.Magazine(30,2)==38 && Expedition.Magazine(30,0)==30,"Magazine rounding");
        Require(Expedition.DamageScale(3,16)>1.17f && Expedition.ReloadScale(1,64)<.8f,"Persistent buffs");
        int before=g.Coins;
        g.Buy(0,true);
        g.Buy(0,true);
        Require(g.Coins==before-1600 && g.ModMask==1,"No duplicate mod charge");
        for(int i=0;i<4;i++)g.Buy(2,false);
        Require(g.Read("room2")==3 && g.Coins==before-1600-1800*6,"Workshop cap and prices");
        g.Launch(Route.Campaign);
        Require(g.Run.slots[0]==12 && g.Run.charges[0]==4 && g.Run.Has(0),"Loadout into run");
        g.Run.rooms[5]=1;
        for(int i=0;i<10;i++)g.Run.Gain(6);
        Require(g.Run.charge==64,"Training accumulates fractional charge");
        g.Run.Tick(.01f,1,.1f,.01f);
        Require(g.Run.Dodge() && !g.Run.Dodge(),"Dodge lockout");
        g.Run.special=5;
        for(int i=0;i<51;i++)g.Run.Tick(.056f,1,0,.1f);
        Require(g.Run.focus==0 && g.Run.special==0,"Real duration while slowed");
        g.Win();
        Require(g.StarsThisRun==3 && g.Read("stars")==3 && g.Extra==370,"Clean run and new stars");
        g.State=ZSRState.Base;
        g.Launch(Route.Campaign);g.Win();
        Require(g.Read("stars")==3 && g.Extra==100,"Replay pays only new stars");
        PlayerPrefs.Reset();
        g=new ZSRGame();
        for(int n=1;n<8;n++)
        {
            g.State=ZSRState.Base;g.Launch((Route)n);
            Require((int)g.Run.route==n && g.Run.streak==0,"Fresh mode");
            g.Run.best=12;g.Eliminated=20;g.Win();
            Require(g.Read("stars")==0 && g.ClearedLevel==0 && g.UnlockedLevel==1,"Modes isolated from campaign");
        }
        Require(g.Extra==700,"First daily");
        g.State=ZSRState.Base;g.Launch(Route.Daily);g.Eliminated=0;g.Win();
        Require(g.Extra==100,"Daily prize cannot be claimed twice");
        Require(Expedition.Arc(50)==0 && Expedition.Arc(51)==1 && Expedition.Arc(1000)==10,"Story bounds");
        var firstEnding=g.Ending;
        g.State=ZSRState.Briefing;g.Plan=new ZSRLevelPlan(990);g.DialogueIndex=1;g.Choose(1);
        string beacon=g.Ending;
        g.Choose(2);
        Require(firstEnding!=beacon && beacon!=g.Ending,"Two choices plus legacy epilogue");
        g.State=ZSRState.Base;
        g.Launch(Route.Survival);g.Eliminated=150;g.Run.dodges=50;g.Win();
        Require(g.Extra==4800,"Weekly and season thresholds");
        g.State=ZSRState.Base;
        g.Launch(Route.Survival);g.Eliminated=150;g.Run.dodges=50;g.Win();
        Require(g.Extra==100,"No repeat period awards");
        PlayerPrefs.Reset();
        Console.WriteLine("EXPEDITION PASS: loadout, corrupt save, mods, workshop, charge, dodge lock, real timers, stars, routes, daily and story.");
    }
    static void Main()
    {
        CheckExpedition();
        CheckRankBoundaries();
        CheckTestSession();
        int checks=0;
        foreach(WeaponType gun in new[]{WeaponType.Rifle,WeaponType.Shotgun,WeaponType.Minigun})
        foreach(bool purchased in new[]{false,true})
        {
            PlayerPrefs.Reset();
            int threshold=ZSRWeaponProfile.For(gun).UnlockLevel;
            var game=new ZSRGame{UnlockedLevel=threshold-1};
            if(purchased)PlayerPrefs.SetInt("zsr40_weapon_owned_"+(int)gun,1);
            PlayerPrefs.SetInt("zsr40_weapon_level_"+(int)gun,4);
            int before=game.Coins;
            game.SelectWeapon(gun);game.UpgradeWeapon(gun);
            Require(game.Weapon==WeaponType.Pistol && game.Coins==before && PlayerPrefs.Saves==0,
                "Owned flag must not bypass campaign gate");
            Require(game.WeaponLevelFor(gun)==4,"Saved ranks retained while locked");
            game.UnlockedLevel=threshold;
            game.SelectWeapon(gun);
            int price=purchased?0:game.WeaponPrice(gun);
            Require(game.Weapon==gun && game.Coins==before-price && game.WeaponOwned(gun),"Purchase at milestone");
            game.SelectWeapon(gun);
            Require(game.Coins==before-price,"Never charge again for existing purchase");
            int rank=game.WeaponLevelFor(gun),cost=game.WeaponUpgradeCost(gun),wallet=game.Coins;
            game.UpgradeWeapon(gun);
            Require(game.WeaponLevelFor(gun)==rank+1 && game.Coins==wallet-cost,"Upgrade after unlock");
            Require(PlayerPrefs.GetInt("zsr40_coins",-1)==game.Coins &&
                PlayerPrefs.GetInt("zsr40_weapon",-1)==(int)gun,"Stored coins and selection");
            checks++;
        }
        foreach(WeaponType gun in new[]{WeaponType.Shotgun,WeaponType.Minigun})
        {
            PlayerPrefs.Reset();
            var game=new ZSRGame{UnlockedLevel=1000,Coins=ZSRWeaponProfile.For(gun).Price-1};
            int before=game.Coins;
            game.SelectWeapon(gun);
            Require(!game.WeaponOwned(gun) && game.Coins==before && PlayerPrefs.Saves==0,"Insufficient funds");
        }
        PlayerPrefs.Reset();
        var cap=new ZSRGame{UnlockedLevel=25};
        PlayerPrefs.SetInt("zsr40_weapon_level_1",cap.CampaignUpgradeCap);
        int coins=cap.Coins;
        cap.UpgradeWeapon(WeaponType.Rifle);
        Require(cap.Coins==coins && PlayerPrefs.Saves==0,"Campaign rank cap");
        Console.WriteLine($"ARSENAL TRANSACTIONS PASS: {checks} milestone/legacy-purchase scenarios, no locked equip/upgrade, retained ranks, no double charge, insufficient funds, rank cap, persistence writes. In-memory PlayerPrefs only.");
    }
}
