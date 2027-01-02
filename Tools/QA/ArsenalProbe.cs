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
        public int Eliminated,DialogueIndex,Ammo;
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
        // Economy tests take the normal defeat path. Ad callbacks are exercised by AdProbe.
        bool OfferRescue() => false;
        static class Ads { public static void Won(int stage) {} }
        public void Win() => Finish(true);
        public void Lose() => Finish(false);
        public void Leave() => SaveSightings(true);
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
        game.State=ZSRState.Menu;
        game.ToggleTraining();
        Require(game.Training && game.Plan.Level==1 && game.UnlockedLevel==1 && game.Coins==2200 && game.Lessons==0,"Training reset");
        game.SelectHero(1);game.SaveLessons(3);game.Coins=55;
        game.ToggleTraining();
        Require(!game.IsTesting && game.Plan.Level==26 && game.Coins==250000 && game.SelectedHero==0 && PlayerPrefs.Saves==0,"Training restore");
        Console.WriteLine("TRAINING PASS: level 26 -> 1 -> 26, hero, coins and lessons isolated.");
        game.State=ZSRState.Levels;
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

    static void CheckFieldJournal()
    {
        PlayerPrefs.Reset();
        var g = new ZSRGame { State=ZSRState.Menu };
        Require(Expedition.DailyPrize(100,0)==600 && Expedition.DailyPrize(100,98)==800 &&
            Expedition.DailyPrize(100,94)==1000 && Expedition.DailyPrize(100,100)==0,"Daily reward estimates");
        g.OpenJournal(); g.Launch(Route.Hunt);
        Require(g.State==ZSRState.Journal && PlayerPrefs.Saves==0, "Opening journal must not start a run");
        g.State=ZSRState.Menu; g.OpenModes();
        Require(g.State==ZSRState.Modes, "Dedicated state for mode selection");
        g.Launch(Route.Hunt);
        Require(g.Run.route==Route.Hunt && g.Run.encounters==0, "Hunt from gallery");
        PlayerPrefs.SetInt("zsr41_strain4",1);
        PlayerPrefs.SetInt("zsr41_encounters",127);
        g.Run.Discover((int)ZombieType.Brute,Strain.Normal,1);
        g.Lose();
        Require(g.Read(Expedition.StoryKey)==0 && g.Read("strain4")==1, "No cross-mode migration or deletion");
        g=new ZSRGame { State=ZSRState.Base, Plan=new(10) };
        g.Launch(Route.Campaign);
        g.Run.Discover((int)ZombieType.Toxic,Strain.Normal,10);
        g.Run.Discover((int)ZombieType.Runner,Strain.Hunter,10);
        g.Run.Discover((int)ZombieType.Boss,Strain.Normal,10);
        g.Lose();
        int expected=(1<<4)|(1<<9)|(1<<17);
        Require(g.Read(Expedition.StoryKey)==expected && g.Run.newDossiers==expected,"Discoveries survive defeat");
        g=new ZSRGame {State=ZSRState.Base,Plan=new(15)};
        g.Launch(Route.Campaign);
        g.Run.Discover((int)ZombieType.Toxic,Strain.Normal,15);
        g.Run.Discover((int)ZombieType.Boss,Strain.Normal,15);
        g.Leave();
        Require(g.Read(Expedition.StoryKey)==(expected|(1<<18)) && g.Read(Expedition.FoundKey(4))==10 &&
            g.Read(Expedition.FoundKey(18))==15,"Menu return keeps first level and merges sightings");
        int saves=PlayerPrefs.Saves;
        g.Leave();Require(PlayerPrefs.Saves==saves,"No redundant disk flush");
        g.Run.Discover((int)ZombieType.Toxic,Strain.Normal,15);
        g.Win();Require(g.Run.newDossiers==(1<<18),"Repeat encounter not new");
        PlayerPrefs.Reset();
        Console.WriteLine("FIELD RECORDS PASS: no mixed save leakage, loss, pause, replay, reload, mutation isolation, first map retained.");
    }

    static void CheckTrails()
    {
        int stages=0;
        for (int i=0;i<8;i++)
        {
            PlayerPrefs.Reset();
            var route=(Route)i;
            var game=new ZSRGame{State=ZSRState.Modes};
            game.Launch(route,true);
            Require(!game.Run.horde,"No increased pressure before a checkpoint");
            PlayerPrefs.SetInt("zsr41_"+Expedition.StageKey(route),1);
            PlayerPrefs.SetInt("zsr41_trailDay",Expedition.Day);
            game.Launch(route);
            float normal=game.Run.WaveFactor(5f,90f);
            game.Launch(route,true);
            bool harder=i>=2 && i<=6;
            Require(game.Run.horde==harder && Math.Abs(game.Run.WaveFactor(5f,90f)-normal*(harder?.85f:1f))<.0001f,"Optional wave pressure in eligible routes only");
            if (!harder) continue;
            game.Lose();
            Require(game.Run.stageReward==0 && game.Read(Expedition.StageKey(route))==1,"No payout on loss");
            game.State=ZSRState.Modes;
            game.Launch(route,true);
            game.Win();
            Require(game.Run.stageReward==(game.Run.earnedMedal?Expedition.MedalReward:0)+Expedition.HordeReward,"Optional pressure payout");
            game.State=ZSRState.Modes;
            game.Launch(route);
            Require(!game.Run.horde && game.Run.stage==2,"Fresh choice every stage");
        }
        Console.WriteLine("OPTIONAL WAVES PASS: 5 routes, all exclusions, loss, win, reset.");
        for(int i=2;i<=7;i++)
        {
            PlayerPrefs.Reset();
            var route=(Route)i;
            int count=Expedition.StageCount(route);
            Require(Expedition.TourSeconds(route)>360,"Tour clock budget");
            for(int step=0;step<count;step++)
            {
                var game=new ZSRGame{State=ZSRState.Modes};
                game.Launch(route);
                Require(game.Run.stage==step && game.Run.tour==0,"Recover the next stage after reload");
                game.Lose();
                Require(game.Read(Expedition.StageKey(route))==step,"Failure preserves checkpoint");
                game.State=ZSRState.Modes;game.Launch(route);
                game.Eliminated=100;game.Run.best=12;game.Run.bosses=3;
                game.Run.rescued=Expedition.RescueZones(step);game.Run.supplies=2;
                game.Win();
                int bonus=step==count-1?(route==Route.Daily?600:Expedition.TourReward(route)):0;
                Require(game.Run.earnedMedal && game.Run.stageReward==bonus+Expedition.MedalReward,"Stage medal and final prize");
                Require(game.Read(Expedition.StageKey(route))==(step+1)%count && game.ClearedLevel==0 && game.Read("stars")==0,"Separate checkpoint");
                Require(game.Read("daily")==((route==Route.Daily && step==count-1)?Expedition.Day:0),"No daily payout on partial trail");
                stages++;
            }
            var replay=new ZSRGame{State=ZSRState.Modes};
            replay.Launch(route);
            Require(replay.Run.tour==1 && replay.Run.stage==0 && Expedition.BitCount(replay.Run.medalMask)==count,"New tour keeps medals");
            replay.Eliminated=100;replay.Run.best=20;replay.Run.supplies=3;replay.Run.rescued=5;replay.Win();
            Require(!replay.Run.earnedMedal && replay.Run.stageReward==0,"No repeat medal farming");
            if (route==Route.Daily)
            {
                for (int step=1;step<count;step++)
                {
                    replay.State=ZSRState.Modes;
                    replay.Launch(route);
                    replay.Run.best=20;
                    replay.Win();
                    Require(replay.Run.stage==step && replay.Run.stageReward==0,"No repeat daily final or medal");
                }
                Require(replay.Read(Expedition.ToursKey(route))==2,"Replay completes even without the prize");
                var tomorrow=new ExpeditionRun{day=Expedition.Day+1,route=route};
                replay.LoadTrail(tomorrow);
                Require(tomorrow.stage==0 && tomorrow.medalMask==0 && tomorrow.tour==0,"Fresh UTC day");
            }
        }
        PlayerPrefs.Reset();
        Console.WriteLine("TRAIL SAVE PASS: "+stages+" stages across 6 tours, defeat and reload per step, medals, rewards, daily replay and rollover, campaign unchanged.");
    }

    static void CheckInvestment()
    {
        PlayerPrefs.Reset();
        var g = new ZSRGame { State=ZSRState.Bonuses };
        int gateBudget=0;
        for(int rank=0; rank<Expedition.GateMax; rank++)
        {
            int unlock=Expedition.NextGateLevel(rank), cost=Expedition.GateCost(rank);
            g.UnlockedLevel=unlock-1; g.Coins=cost;
            g.UpgradeGates();
            Require(g.GateRank==rank && g.Coins==cost,"Locked gate upgrade");
            g.UnlockedLevel=unlock; g.Coins--;
            g.UpgradeGates();
            Require(g.GateRank==rank && g.Coins==cost-1,"Gate shortfall");
            g.Coins++;
            g.UpgradeGates();
            Require(new ZSRGame().GateRank==rank+1 && g.Coins==0 && PlayerPrefs.Saves==rank+1,"Gate persistence");
            gateBudget+=cost;
        }
        g.Coins=999999; g.UpgradeGates();
        Require(g.Coins==999999 && g.GateRank==10,"Gate cap");
        g.EnterBase();g.Launch(Route.Campaign);
        Require(g.Run.gateRank==10,"Gate load into expedition");
        PlayerPrefs.Reset();
        PlayerPrefs.SetInt("zsr41_room7",3);
        PlayerPrefs.SetInt("zsr41_mods0",255);
        PlayerPrefs.SetInt("zsr40_item_level_0",8);
        g=new ZSRGame{State=ZSRState.Base,UnlockedLevel=90};
        g.Launch(Route.Campaign);
        Require(g.Run.mods==255 && g.Run.rooms[7]==3 && g.ItemLevel(ItemType.Medkit)==8,"Keep legacy investments");
        PlayerPrefs.Reset();
        int equipment=0, items=0, rooms=0, grants=0, primary=0, levelsWithUnlock=0;
        var events=new System.Collections.Generic.HashSet<int>();
        foreach(WeaponType gun in Enum.GetValues(typeof(WeaponType)))
        {
            PlayerPrefs.SetInt("zsr40_weapon_owned_"+(int)gun,1);
            g=new ZSRGame{State=ZSRState.Base,Weapon=gun};
            int unlock=g.WeaponUnlockLevel(gun);
            equipment+=g.WeaponPrice(gun);
            for (int n=1;n<20;n++)
            {
                int level=ZSRLevelPlan.WeaponRankLevel(unlock,n+1);
                events.Add(level);
                equipment+=ZSRLevelPlan.WeaponRankCost(n);
                if(gun==WeaponType.Rifle)primary+=ZSRLevelPlan.WeaponRankCost(n);
            }
            for(int i=0;i<8;i++)
            {
                int at=Expedition.ModuleLevel(i,unlock);
                events.Add(at);
                g.UnlockedLevel=at-1;
                Require(g.Price(i,true)==0,"Premature module");
                g.UnlockedLevel=at; g.ClearedLevel=at-1;
                int price=g.Price(i,true);
                Require(price>0,"Blocked valid module");
                equipment+=price;g.Buy(i,true);
                for(int rank=2;rank<=3;rank++)
                {
                    int next=Expedition.ModuleAt(i,unlock,rank);
                    events.Add(next);
                    equipment+=Expedition.ModuleCost(i,next-1,rank);
                }
            }
        }
        g=new ZSRGame{State=ZSRState.Base};
        for(int i=0;i<8;i++)
        for(int rank=1;rank<=3;rank++)
        {
            int at=Expedition.RoomLevel(i,rank);
            events.Add(at);
            g.UnlockedLevel=at-1;
            Require(g.Price(i,false)==0,"Premature room");
            g.UnlockedLevel++;
            rooms+=g.Price(i,false);g.Buy(i,false);
            Require(g.Read("room"+i)==rank,"Room progression");
        }
        for(int i=0;i<Expedition.GateMax;i++)events.Add(Expedition.NextGateLevel(i));
        foreach(ItemType item in Enum.GetValues(typeof(ItemType)))
        {
            g=new ZSRGame{State=ZSRState.Items};
            for(int rank=2;rank<=ZSRGame.MaximumItemRank(item);rank++)
            {
                int at=ZSRLevelPlan.UnlockForRank(rank,item==ItemType.Medkit);
                events.Add(at);
                int price=g.ItemUpgradeCost(item);
                g.Coins=price; g.UnlockedLevel=at-1;
                g.UpgradeItem(item);
                Require(g.Coins==price && g.ItemLevel(item)==rank-1,"Premature item");
                g.UnlockedLevel++;
                g.UpgradeItem(item);
                Require(g.Coins==0 && g.ItemLevel(item)==rank,"Item investment");
                items+=price;
            }
        }
        int last=1, longest=0;
        for (int level=1; level<=1000; level++)
        {
            grants+=new ZSRLevelPlan(level).VictoryGrant(true);
            if(!events.Contains(level))continue;
            longest=Math.Max(longest,level-last);
            last=level;
            levelsWithUnlock++;
        }
        Require(last==1000 && longest<=65 && primary+gateBudget<grants && equipment+items+gateBudget+rooms>grants,
            "Reachable focused path and a longer completion path");
        Console.WriteLine($"CAMPAIGN COST PASS: 1000 levels, {levelsWithUnlock} investment milestones, longest gap {longest}. First grants {grants}, rifle ranks {primary}, all weapons with modules {equipment}, items {items}, rooms {rooms}, gates {gateBudget}, total {equipment+items+rooms+gateBudget}. Prices at first availability.");
    }

    static void CheckTiers()
    {
        PlayerPrefs.Reset();
        var newSave=new ZSRGame();
        Require(newSave.Lessons==0 && new ZSRGame{ClearedLevel=5}.Lessons==-1,"Legacy profiles opt in");
        newSave.Load();newSave.Win();
        var restored=new ZSRGame();restored.Load();
        Require(restored.ClearedLevel==1 && restored.Lessons==0 && restored.Plan.Level==2,"First victory keeps lessons after restart");
        newSave.SaveLessons(7);
        Require(new ZSRGame{ClearedLevel=1}.Lessons==7,"Lesson progress after restart");
        newSave.SaveLessons(-1);
        Require(new ZSRGame().Lessons==-1,"Opt-out after restart");
        Require(Expedition.NormalizeModules(0xff00)==0 && Expedition.NormalizeModules(0xff00ff)==255,"Orphan ranks");
        foreach(WeaponType gun in Enum.GetValues(typeof(WeaponType)))
        {
            PlayerPrefs.Reset();
            var game=new ZSRGame{State=ZSRState.Base,Weapon=gun,UnlockedLevel=1000,ClearedLevel=115};
            if(game.WeaponPrice(gun)>0) Require(game.ModuleQuote(gun,0,1)==0,"Unowned gun");
            PlayerPrefs.SetInt("zsr40_weapon_owned_"+(int)gun,1);
            for(int i=0;i<8;i++)
            {
                int last=0;
                for(int rank=1;rank<=3;rank++)
                {
                    int at=Expedition.ModuleAt(i,game.WeaponUnlockLevel(gun),rank);
                    Require(at>last && at<=1000,"Distinct reachable milestones");
                    last=at;
                    game.UnlockedLevel=at-1;
                    Require(game.ModuleQuote(gun,i,rank)==0,"Early rank");
                    game.UnlockedLevel++;
                    int cost=game.ModuleQuote(gun,i,rank);
                    Require(cost==Expedition.ModulePrice(i,115)*(1<<(rank-1)),"Tier cost");
                    game.Coins=cost-1;
                    game.FitModule(gun,i,rank);
                    Require(game.Coins==cost-1 && Expedition.Tier(game.ModMask,i)==rank-1,"Shortfall");
                    game.Coins=cost*2;
                    game.FitModule(gun,i,rank);game.FitModule(gun,i,rank);
                    var loaded=new ZSRGame{Weapon=gun};
                    Require(game.Coins==cost && Expedition.Tier(loaded.ModMask,i)==rank,"Double tap and persistence");
                    Require(loaded.Modules((WeaponType)(((int)gun+1)%4))==0,"Cross-weapon leak");
                }
            }
            game.Launch(Route.Campaign);
            Require(game.Run.mods==0xffffff && Expedition.Magazine(30,game.Run.mods)==44 &&
                Expedition.DamageScale(0,game.Run.mods)>1.13f && Expedition.ReloadScale(0,game.Run.mods)<.81f,"Run kit");
        }
        PlayerPrefs.Reset();
        Console.WriteLine("MODULE TIERS PASS: 4 weapons x 8 modules x 3 ranks, ownership, deadlines, wallet, double taps, save, run.");
    }

    static void CheckWorkshop()
    {
        foreach(WeaponType gun in Enum.GetValues(typeof(WeaponType)))
        foreach(int cleared in new[]{114,115})
        {
            PlayerPrefs.Reset();
            PlayerPrefs.SetInt("zsr40_weapon_owned_"+(int)gun,1);
            var game=new ZSRGame{State=ZSRState.Arsenal,Weapon=gun,UnlockedLevel=1000,ClearedLevel=cleared};
            int budget=game.Coins;
            game.Buy(0,true);
            Require(game.Coins==budget && PlayerPrefs.Saves==0,"No installation outside the workshop");
            game.EnterBase();
            Require(game.State==ZSRState.Base,"Arsenal workshop entry");
            for(int i=0;i<8;i++)
            {
                int cost=(1600+950*i)*(cleared==115?9:10)/10;
                Require(game.Price(i,true)==cost,"Price includes exactly one mechanic discount");
                game.Coins=cost-1;
                game.Buy(i,true);
                Require(game.Coins==cost-1 && PlayerPrefs.Saves==i,"No charge on shortfall");
                game.Coins=budget;
                game.Buy(i,true);
                game.Buy(i,true);
                budget-=cost;
                Require(game.Coins==budget && PlayerPrefs.Saves==i+1,"One exact charge for double input");
                Require(PlayerPrefs.GetInt("zsr40_coins",-1)==budget,"Wallet persisted");
                var loaded=new ZSRGame{Weapon=gun};
                Require(loaded.ModMask==(2<<i)-1 && loaded.Price(i,true)==0,"All previous modules restored");
                loaded.Weapon=(WeaponType)(((int)gun+1)%4);
                Require(loaded.ModMask==0,"Module mask leaked to a different weapon");
            }
            game.Launch(Route.Campaign);
            Require(game.Run.mods==255,"Installed kit reached live run");
        }
        PlayerPrefs.Reset();
        var locked=new ZSRGame{State=ZSRState.Base};
        for(int i=1;i<8;i++)
        {
            locked.UnlockedLevel=Expedition.ModuleLevel(i)-1;
            locked.Buy(i,true);
            Require(locked.Price(i,true)==0 && locked.ModMask==0 && PlayerPrefs.Saves==0,"Early module");
            locked.UnlockedLevel++;
            Require(locked.Price(i,true)>0,"Module level gate");
        }
        Console.WriteLine("WORKSHOP ECONOMY PASS: 64 purchases across 4 weapons before/after level 115, duplicates, insufficient funds, new instance, other weapons, 7 level locks, run masks.");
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
        Require(Expedition.ModulePrice(0,114)==1600 && Expedition.ModulePrice(0,115)==1440 &&
            Expedition.ModulePrice(7,1000)==7425 && g.Price(-1,true)==0, "Workshop prices and unlock");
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
            g.Run.best=12;g.Eliminated=20;
            g.Run.rescued=4;g.Run.bosses=3;g.Run.distance=120.8f;
            PlayerPrefs.SetInt("zsr41_record"+n,17);
            g.Win();
            int score=g.Read(Expedition.RecordKey((Route)n));
            Require(score==((Route)n switch {Route.Hunt=>3,Route.Rescue=>4,Route.LastMag=>45,Route.Endless=>120,_=>20}),
                "Route record must use objective and preserve legacy units");
            Require(g.Read("stars")==0 && g.ClearedLevel==0 && g.UnlockedLevel==1,"Modes isolated from campaign");
        }
        Require(g.Extra==250 && g.Read("daily")==0,"Daily medal before final prize");
        g.State=ZSRState.Base;g.Launch(Route.Daily);g.Eliminated=0;g.Win();
        Require(g.Extra==250 && g.Run.stage==1,"Second daily checkpoint");
        Require(Expedition.Arc(50)==0 && Expedition.Arc(51)==1 && Expedition.Arc(1000)==10,"Story bounds");
        var choiceGame=new ZSRGame {Plan=new ZSRLevelPlan(990), DialogueIndex=1};
        void Pick(int option)
        {
            choiceGame.State=ZSRState.Base;
            choiceGame.Launch(Route.Campaign);
            choiceGame.State=ZSRState.Briefing;
            choiceGame.Choose(option);
        }
        var firstEnding=choiceGame.Ending;
        Pick(1);
        Require(firstEnding==choiceGame.Ending,"No spoilers before victory");
        choiceGame.Win();
        string beacon=choiceGame.Ending;
        Pick(2); choiceGame.Lose();
        Require(beacon==choiceGame.Ending && choiceGame.Read("choice")==1,"Defeat protects previous ending");
        Pick(2); choiceGame.State=ZSRState.Base; choiceGame.Launch(Route.Campaign);
        Require(choiceGame.Run.storyChoice==0 && choiceGame.Ending==beacon,"Abandoned choice discarded");
        Pick(2); choiceGame.Win();
        Require(firstEnding!=beacon && beacon!=choiceGame.Ending && choiceGame.Read("choice")==2,
            "Two choices plus legacy epilogue");
        for(int i=1;i<=2;i++)
        {
            PlayerPrefs.SetInt("zsr41_choice",i);
            for(int level=991;level<=1000;level++)
            {
                var stage=new ZSRGame{State=ZSRState.Modes,Plan=new(level)};
                stage.Launch(Route.Campaign);
                Require(stage.Run.EventCode(level)==ZSRStory.Incident(level,i),"Saved route selects the first incident");
                stage.Run.events=1;
                Require(stage.Run.EventCode(level)==(level+9)%10,"Ordinary event schedule returns");
                stage.Launch(Route.Rescue);
                Require(stage.Run.finalRoute==0 && stage.Run.EventCode(level)==5,"No campaign choice in rescue");
            }
        }
        Console.WriteLine("BRANCH PASS: both saved choices across 991-1000, ordinary schedule resumes, side mode excluded.");
        Console.WriteLine("CHOICE PASS: 990, legacy, both victories, defeat, abandon and new attempt");
        g.State=ZSRState.Base;
        g.Launch(Route.Survival);g.Eliminated=150;g.Run.dodges=50;g.Win();
        Require(g.Extra==4950,"Weekly and season thresholds with stage medal");
        g.State=ZSRState.Base;
        g.Launch(Route.Survival);g.Eliminated=150;g.Run.dodges=50;g.Win();
        Require(g.Extra==250,"Second medal without repeat period awards");
        PlayerPrefs.Reset();
        Console.WriteLine("EXPEDITION PASS: loadout, corrupt save, mods, workshop, charge, dodge lock, real timers, stars, routes, daily and story.");
    }
    static void Main()
    {
        CheckFieldJournal();
        CheckTrails();
        CheckInvestment();
        CheckWorkshop();
        CheckTiers();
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
