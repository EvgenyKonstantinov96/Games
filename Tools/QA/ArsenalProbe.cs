using System;
using System.Collections.Generic;
using ZombieSurvivalRun;
using UnityEngine;

namespace UnityEngine
{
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
    partial class ZSRGame
    {
        public const int MaxUpgradeLevel = ZSRLevelPlan.MaximumRank, MaxLevels = ZSRLevelPlan.Count;
        public ZSRState State = ZSRState.Levels;
        public ZSRLevelPlan Plan = new(1);
        int Level => Plan.Level;
        public int ClearedLevel, SelectedHero, Payout;
        int Earned => 300;
        float Progress => 1f;
        bool Replaying => Level <= ClearedLevel;
        class NoScene { public void Die() {} public void PlayOneShot(object sound, float volume) {} }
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

    static void Main()
    {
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
