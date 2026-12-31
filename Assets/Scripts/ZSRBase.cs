using System;
using UnityEngine;

namespace ZombieSurvivalRun
{
    public sealed partial class ZSRGame
    {
        internal ExpeditionRun Run { get; private set; } = new();
        Route pending;
        bool pendingHorde;
        // A legacy profile can opt in from home. New profiles follow the milestones.
        internal int Lessons => Read("lessons",ClearedLevel==0 ? 0 : -1);
        internal void SaveLessons(int flags)
        {
            Write("lessons",flags);
            progressStore.Save();
        }
        internal int Read(string key,int fallback=0) => progressStore.GetInt("zsr41_"+key,fallback);
        void Write(string key,int value) => progressStore.SetInt("zsr41_"+key,value);
        void Record(string key,int value) => Write(key,Math.Max(value,Read(key)));
        internal void EnterBase() { if(State is ZSRState.Menu or ZSRState.Bonuses or ZSRState.Arsenal or ZSRState.Journal) State=ZSRState.Base; }
        internal void OpenModes()
        {
            if (State == ZSRState.Menu) State = ZSRState.Modes;
        }
        internal void OpenJournal()
        {
            if (State is ZSRState.Menu or ZSRState.Base or ZSRState.Bonuses) State = ZSRState.Journal;
        }
        internal void Launch(Route route, bool horde = false)
        {
            if (State is not (ZSRState.Base or ZSRState.Modes) || (uint)route >= Expedition.Routes.Length) return;
            pending=route;
            pendingHorde=horde;
            StartLevel(Level);
        }
        internal int Slot(int i)
        {
            // Recover from a broken loadout as a unit so the default tools stay unique.
            int used=0, selected=i;
            for(int j=0;j<3;j++)
            {
                int tool=Read("slot"+j,j);
                if((uint)tool>=Expedition.Unlock.Length || Expedition.Unlock[tool]>UnlockedLevel ||
                    (used & (1<<tool))!=0) return i;
                used|=1<<tool;
                if(j==i)selected=tool;
            }
            return selected;
        }
        internal void Equip(int i,int tool)
        {
            if(State!=ZSRState.Base || (uint)i>=3 || (uint)tool>=Expedition.Unlock.Length ||
                UnlockedLevel<Expedition.Unlock[tool]) return;
            int[] slots={Slot(0),Slot(1),Slot(2)};
            int other=Array.IndexOf(slots,tool);
            if(other>=0)slots[other]=slots[i];
            slots[i]=tool;
            for(int j=0;j<3;j++) Write("slot"+j,slots[j]);
            progressStore.Save();
        }
        internal int GateRank => Math.Clamp(Read("gateRank"), 0, Expedition.GateMax);
        internal void UpgradeGates()
        {
            if (State != ZSRState.Bonuses) return;
            int rank = GateRank;
            if (rank >= Expedition.GateMax || UnlockedLevel < Expedition.NextGateLevel(rank)) return;
            int cost = Expedition.GateCost(rank);
            if (Coins < cost) return;
            Coins -= cost;
            Write("gateRank", rank + 1);
            WriteWallet();
        }
        internal int Modules(WeaponType gun) => Expedition.NormalizeModules(Read("mods"+(int)gun));
        internal int ModMask => Modules(Weapon);
        // Bind a quote to the viewed weapon and tier. An old UI callback cannot
        // buy the next tier or charge another weapon after navigation.
        internal int ModuleQuote(WeaponType gun,int id,int rank)
        {
            if ((uint)gun>=4 || (uint)id>=8 || rank<1 || rank>3 || !WeaponOwned(gun) ||
                UnlockedLevel<Expedition.ModuleAt(id,WeaponUnlockLevel(gun),rank) ||
                Expedition.Tier(Modules(gun),id)!=rank-1) return 0;
            return Expedition.ModuleCost(id,ClearedLevel,rank);
        }
        internal void FitModule(WeaponType gun,int id,int rank)
        {
            if(State!=ZSRState.Base)return;
            int cost=ModuleQuote(gun,id,rank);
            if(cost==0 || Coins<cost)return;
            Write("mods"+(int)gun,Modules(gun) | (1 << (id+8*(rank-1))));
            Coins-=cost;
            WriteWallet();
        }
        internal int Price(int i,bool weapon)
        {
            if((uint)i>=8) return 0;
            if(weapon) return ModuleQuote(Weapon,i,1);
            int rank=Math.Clamp(Read("room"+i),0,3);
            return rank>=3 || UnlockedLevel<Expedition.RoomLevel(i,rank+1) ? 0 : (rank+1)*(1400+200*i);
        }
        internal void Buy(int i,bool weapon)
        {
            if(State!=ZSRState.Base || (uint)i>=8) return;
            if(weapon){ FitModule(Weapon,i,1); return; }
            int cost=Price(i,false);
            if(cost<=0 || Coins<cost)return;
            Coins-=cost;
            Write("room"+i,Math.Clamp(Read("room"+i),0,3)+1);
            WriteWallet();
        }
        void WriteWallet()
        {
            progressStore.SetInt("zsr40_coins",Coins);
            progressStore.Save();
        }
        internal void Setting(string key,int value)
        {
            if(State!=ZSRState.Base) return;
            Write(key,value);
            if(key=="quality") ApplyQuality();
            progressStore.Save();
        }
        void ApplyQuality()
        {
            int q=Read("quality");
            bool light=q==1 || (q==0 && Application.isMobilePlatform &&
                SystemInfo.graphicsMemorySize>0 && SystemInfo.graphicsMemorySize<2400);
            Application.targetFrameRate=light?30:60;
            QualitySettings.lodBias=light?.72f:q==2?1.35f:1;
            QualitySettings.shadowDistance=light?16:q==2?48:32;
        }

        // Checkpoint and medals are scoped to a route. The UTC date belongs
        // to the attempt, even if its result is settled after midnight.
        internal void LoadTrail(ExpeditionRun run)
        {
            if (run.Stages == 0) return;
            int date = Read("trailDay");
            run.stage = Expedition.Stage(run.route, Read(Expedition.StageKey(run.route)), date, run.day);
            if (run.route == Route.Daily && date != run.day) return;
            run.medalMask = Read(Expedition.MedalKey(run.route)) & ((1 << run.Stages) - 1);
            run.tour = Math.Clamp(Read(Expedition.ToursKey(run.route)), 0, 99999);
        }

        void SettleTrail()
        {
            if (Run.Stages == 0) return;
            var route = Run.route;
            if (route == Route.Daily)
            {
                if (Read("trailDay") > Run.day) return;
                Write("trailDay", Run.day);
            }
            int bit = 1 << Run.stage;
            Run.earnedMedal = Run.BonusMet(Eliminated) && (Run.medalMask & bit) == 0;
            if (Run.earnedMedal)
            {
                Run.medalMask |= bit;
                Run.stageReward = Expedition.MedalReward;
            }
            if (Run.horde) Run.stageReward += Expedition.HordeReward;
            Write(Expedition.MedalKey(route), Run.medalMask);
            Write(Expedition.StageKey(route), Run.FinalStage ? 0 : Run.stage + 1);
            Write(Expedition.ToursKey(route), Run.tour + (Run.FinalStage ? 1 : 0));
            if (!Run.FinalStage) return;
            Run.stageReward += Expedition.TourReward(route);
            if (route == Route.Daily && Read("daily") < Run.day)
            {
                Run.stageReward += Expedition.DailyPrize(Run.day, Read("daily"));
                Write("daily", Run.day);
            }
        }

        // No PlayerPrefs reads or writes on the spawn path. Persist on leaving,
        // suspension, or settlement, including a defeat before the first kill.
        void SaveSightings(bool flush)
        {
            if (!Run.Campaign || Run.encounters == 0) return;
            int known = Read(Expedition.StoryKey);
            int added = Run.encounters & ~known;
            Run.encounters = 0;
            if (added == 0) return;
            Run.newDossiers |= added;
            for (int i = 0; i < Expedition.Dossiers; i++)
                if ((added & (1 << i)) != 0) Write(Expedition.FoundKey(i), Level);
            Write(Expedition.StoryKey, known | added);
            if (flush) progressStore.Save();
        }

        void PrepareExpedition()
        {
            Run=new ExpeditionRun {route=pending, day=Expedition.Day, mods=ModMask, gateRank=GateRank, droneRank=ItemLevel(ItemType.Drone)};
            pending=Route.Campaign;
            LoadTrail(Run);
            if (Run.Campaign && Level > 990) Run.finalRoute = Read("choice");
            Run.horde = pendingHorde && Run.CanChooseHorde;
            pendingHorde = false;
            for(int i=0;i<8;i++)Run.rooms[i]=Math.Clamp(Read("room"+i),0,3);
            Run.gap=Run.MaxGap;
            for(int i=0;i<3;i++)
            {
                Run.slots[i]=Slot(i);
                Run.charges[i]=1+Run.rooms[2];
            }
            if (Run.route == Route.Daily && Run.DailyKind == 1) Run.night = Expedition.Duration(Run.route, 0, Run.stage) + 1;
            Run.nextEvent = Run.FirstEvent;
        }

        internal string Goal => Run.route switch
        {
            Route.Daily => Expedition.DailyGoal(Run.day, Run.stage),
            Route.Rescue => "Спасено " + Run.rescued + " / " + Run.RescueTarget,
            Route.Hunt => "Боссы " + Run.bosses + " / 3", Route.Endless => (int)Run.distance + " м",
            Route.LastMag => Ammo > 0 ? "Экономь патроны" : "Рывок к грузовику",
            Route.Night => "Держись в свете фонаря", Route.Survival => "Волна " + (Run.phase + 1) + " / 3",
            _ => Expedition.Tasks[Expedition.Task(Level)]
        };
        internal string Ending => ZSRChronicle.Ending(Read("choice"));
        internal void Choose(int choice)
        {
            if(State!=ZSRState.Briefing || Level!=990 || DialogueIndex!=1 || choice<1 || choice>2) return;
            // The journal only follows a completed attempt, even on a replay.
            Run.storyChoice = choice;
            AdvanceDialogue();
        }
        internal int StarsThisRun { get; private set; }
        internal int Extra {get;private set;}
        internal string RunResult {get;private set;}
        int Settle(bool victory)
        {
            int extra=0;
            StarsThisRun=0;
            int day=Run.day, week=day/7, season=day/90;
            int distance=(int)Run.distance;
            int score = Run.route switch
            {
                Route.Endless => distance, Route.Hunt => Run.bosses, Route.Rescue => Run.rescued,
                Route.LastMag => (int)(Progress * Expedition.Duration(Route.LastMag, 0, Run.stage)),
                _ => Eliminated
            };
            string record = Expedition.RecordKey(Run.route);
            int best = Read(record);
            if (score > best)
            {
                best = score;
                Write(record, best);
            }
            RunResult = Run.route switch
            {
                Route.Endless => distance + " м   •   Рекорд " + best + " м",
                Route.LastMag => score + " с   •   Рекорд " + best + " с",
                Route.Rescue => "Спасено " + score + " из " + Expedition.RescueZones(Run.stage) + "   •   Цель " + Run.RescueTarget,
                Route.Hunt => "Побеждено боссов   " + score + " / 3",
                Route.Daily when Run.DailyKind == 0 => "Убито   " + Eliminated + " / " + Run.DailyTarget,
                Route.Daily when Run.DailyKind == 2 => "Лучшая серия   " + Run.best + " / " + Run.DailyTarget,
                Route.Daily => victory ? "Пережили ночь" : "Пройдено в темноте   " + (int)(100 * Progress) + "%",
                Route.Night or Route.Survival => "Убито " + score + "   •   Рекорд " + best,
                _ => Goal
            };
            Record("combo",Run.best);
            Record("distance",distance);
            Write("kills",Read("kills")+Eliminated);
            Write("dodges",Read("dodges")+Run.dodges);
            SaveSightings(false);
            if(victory)
            {
                Write("wins",Read("wins")+1);
                Write("hero"+SelectedHero,Read("hero"+SelectedHero)+1);
                if(Run.hits==0) {extra+=100;Write("clean",1);}
                if(Run.Campaign)
                {
                    if (Level == 990 && Run.storyChoice != 0) Write("choice", Run.storyChoice);
                    StarsThisRun=Expedition.Stars(Level,Hero.Health,Hero.MaxHealth,Run.hits,Eliminated,Run.dodges,Run.best,Run.kits);
                    int added=Math.Max(0,StarsThisRun-Read("stars"+Level));
                    Record("stars"+Level,StarsThisRun);
                    Write("stars",Read("stars")+added);
                    extra+=added*90;
                    if(Level==Expedition.ArcEnd(Expedition.Arc(Level))) Write("note"+Expedition.Arc(Level),1);
                }
                else
                {
                    SettleTrail();
                    extra += Run.stageReward;
                }
            }
            extra+=Milestone("week",week,Eliminated,150,1200);
            extra+=Milestone("season",season,Run.dodges,50,3500);
            Extra=extra;
            int loot=Earned+Earned*Run.rooms[3]/20;
            int payout=Run.Campaign ? Plan.Payout(loot,victory,!Replaying,Progress)
                : Run.route==Route.Endless ? loot/2 : victory ? 350+loot/2 : Progress>=.2f ? loot/5:0;
            return extra+payout;
        }
        int Milestone(string key,int period,int delta,int goal,int prize)
        {
            int last=Read(key+"Period");
            if(period<last)return 0;
            int count=last==period?Read(key):0;
            Write(key+"Period",period);
            Write(key,Math.Min(goal,count+delta));
            return count<goal && count+delta>=goal?prize:0;
        }
    }
}
