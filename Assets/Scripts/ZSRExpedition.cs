using System;

namespace ZombieSurvivalRun
{
    internal enum Route { Campaign, Endless, Survival, Hunt, Night, LastMag, Rescue, Daily }
    internal enum Strain { Normal, Siren, Leaper, Exploder, Hunter, Parasite, Guard, Shade, Mender, Ram, Nest }
    internal enum LinkEffect { None, Volley, Salvage, Escape }
    internal enum Power { Triple, Infinite, Critical, Fire, Ice, Blast, Drain, Bounce, Gold, Slow }
    internal static class Expedition
    {
        // Shared by campaign, workshop, inventory and live runs. Replays never stack.
        internal const int MedicAt = 25, MechanicAt = 115;
        internal static int KitBonus(int cleared) => cleared >= MedicAt ? 10 : 0;
        static readonly int[] ModuleLevels = { 1, 13, 35, 115, 225, 370, 575, 825 };
        internal static int ModuleLevel(int index, int weaponUnlock = 1) =>
            Math.Max(ModuleLevels[index], weaponUnlock + index * (Math.Max(0, weaponUnlock - 25) / 11));
        // A byte per tier, one bit per attachment. Existing saves use byte zero.
        internal static int NormalizeModules(int bits)
        {
            if (bits < 0) return 0;
            int first=bits&255, second=(bits>>8)&first, third=(bits>>16)&second;
            return first | (second<<8) | (third<<16);
        }
        internal static int Tier(int bits,int id)
        {
            int mask=1<<id;
            return (bits&mask)==0 ? 0 : (bits&(mask<<8))==0 ? 1 : (bits&(mask<<16))==0 ? 2 : 3;
        }
        internal static int ModuleAt(int id,int unlock,int rank)
        {
            int first=ModuleLevel(id,unlock);
            // Even the last laser on the minigun has two distinct milestones.
            return rank==1 ? first : first+(1000-first)*(rank==2?32:78)/100;
        }
        internal static int ModuleCost(int id,int cleared,int rank) =>
            ModulePrice(id,cleared)*(rank==1?1:rank==2?2:4);
        internal static int ModulePercent(int id,int rank)
        {
            if(rank==0)return 0;
            int step=rank-1;
            return id switch {
                0=>6+step*2, 1=>25+step*10, 3=>46+step*7, 4=>8+step*3,
                5=>12+step*6, 6=>12+step*4, 7=>4+step, _=>0
            };
        }
        internal static float Bonus(int mods,int id) => ModulePercent(id,Tier(mods,id))*.01f;
        internal static int RoomLevel(int index, int rank) => rank switch
        {
            1 => 1 + index * 3, 2 => 65 + 22 * index, _ => 310 + 58 * index
        };
        static readonly int[] GateLevels = { 15, 60, 130, 220, 330, 450, 575, 710, 850, 975 };
        internal static int GateMax => GateLevels.Length;
        internal static int NextGateLevel(int rank) => GateLevels[rank];
        internal static int GateCost(int rank) => 1300 + rank * (1500 + rank * 700);
        internal static float GateSeconds(int rank) => rank * .25f;
        internal static int ExtraHealing(int rank) => rank * 2;
        internal static int DailyPrize(int day, int previous)
        {
            if (previous >= day) return 0;
            int missed = previous <= 0 ? 0 : Math.Clamp(day - previous - 1, 0, 2);
            return 600 + missed * 200;
        }
        internal static int PowerSeconds(int index, int lab) => (index == (int)Power.Triple ? 6 : 11) + lab * 2;
        internal static int ModulePrice(int index, int cleared) =>
            (1600 + 950 * index) * (cleared >= MechanicAt ? 9 : 10) / 10;

        internal static readonly string[] Tools = { "Аптечка","Граната","Дрон","Мина","Напалм","Разряд","Адреналин","Турель","Барьер","Ракета","Робот","Авиаудар","Цепь" };
        internal static readonly int[] Unlock = { 1,1,1,10,20,35,50,75,100,150,250,400,600 };
        internal static readonly string[] ToolTips = {
            "Восстанавливает здоровье","Взрыв перед героем","Воздушная поддержка",
            "Взрыв сзади и отрыв от орды","Поджигает полосу на 6 с","Оглушает ближайших врагов на 3 с",
            "Быстрее бег и перезарядка на 6 с","Прикрывает выбранную полосу 10 с","Поглощает урон 9 с",
            "Взрыв у ближайшей цели","Спутник с импульсной пушкой на 16 с","Три удара по ширине дороги","Молния по пяти целям" };
        internal static readonly string[] Routes = { "Кампания","Бесконечный бег","Выживание","Охота на боссов","Ночной кошмар","Последний магазин","Эвакуация","Испытание дня" };
        // Old records counted kills even in modes with non-combat objectives.
        internal static string RecordKey(Route route) =>
            (route is Route.Rescue or Route.Hunt or Route.LastMag ? "objective" : "record") + (int)route;
        internal static readonly string[] Rules = {
            "Собирай звёзды", "Рубежи каждые 1000 м", "Удержись до отбоя",
            "Три волны боссов", "Держись в луче фонаря", "Ищи грузовики",
            "Спасай группы", "Новая цель каждый день" };
        internal static readonly string[] BossNames = { "Мутант у ворот", "Каратель каналов", "Повелитель орды", "Прародитель" };
        internal static int StoryBoss(int level) => level == ZSRLevelPlan.Count ? 3 :
            Math.Max(0, ZSRStory.IndexForLevel(level)) % 3;
        internal const int Bodies = 6, BossStart = 16, Dossiers = 20;
        internal static int CountDossiers(int mask)
        {
            int count = 0;
            for (int i = 0; i < Dossiers; i++) if ((mask & (1 << i)) != 0) count++;
            return count;
        }
        internal const string StoryKey = "storyDossiers2";
        internal static string FoundKey(int dossier) => "storyFirst" + dossier;
        internal static int StageCount(Route route) => route switch
        {
            Route.Campaign or Route.Endless => 0, Route.Daily => 5, Route.LastMag => 8, _ => 6
        };
        internal static string StageKey(Route route) => "trail" + (int)route;
        internal static string MedalKey(Route route) => "medals" + (int)route;
        internal static string ToursKey(Route route) => "tours" + (int)route;
        internal static int Stage(Route route, int saved, int savedDay, int day)
        {
            if (route == Route.Daily && savedDay != day) return 0;
            return (uint)saved < StageCount(route) ? saved : 0;
        }
        internal static int RescueZones(int stage) => 5 + stage;
        internal static int RescueTarget(int stage) => 3 + (stage * 2 + 1) / 3;
        internal static int DailyKind(int day, int stage) => (day + stage) % 3;
        internal static int DailyTarget(int day, int stage) => DailyKind(day,stage) switch
        {
            0 => 12 + stage * 3, 2 => 6 + stage, _ => 0
        };
        internal static string DailyGoal(int day, int stage) => DailyKind(day,stage) switch
        {
            0 => "Убей " + DailyTarget(day,stage) + " врагов",
            1 => "Выживи в темноте",
            _ => "Серия из " + DailyTarget(day,stage) + " убийств"
        };
        internal static int TourReward(Route route) => route switch
        {
            Route.Hunt => 1500, Route.LastMag => 1100, Route.Daily or Route.Campaign or Route.Endless => 0, _ => 1200
        };
        internal const int MedalReward = 150, HordeReward = 100;
        internal static string BonusGoal(Route route, int stage) => route switch
        {
            Route.Survival => "Уничтожь " + (18 + 4 * stage) + " врагов",
            Route.Hunt => "Победи без аптечек",
            Route.Night => "Серия из " + (6 + stage) + " убийств",
            Route.LastMag => "Забери груз на рывке",
            Route.Rescue => "Спаси все группы",
            Route.Daily => "Победи без аптечек",
            _ => ""
        };
        internal static readonly string[] Strains = { "Обычный","Крикун","Прыгун","Взрывной","Охотник","Паразит","Защитник","Ночной","Регенератор","Таран","Инкубатор" };
        internal static readonly string[] Tactics = { "Следите за дистанцией","Призывает двух бегунов","Прыгает в отмеченную полосу",
            "Взрывается рядом. Убивайте издали","Упреждает смещение героя","При ранении замедляет бег",
            "Снижает урон по соседям","В темноте бежит быстрее","Постепенно лечится","Фиксирует полосу и разгоняется","После гибели выпускает ползунов" };
        internal static readonly string[] Rooms = { "Оружейная","Медпункт","Мастерская","Радиостанция","Склад","Тренировка","Гараж","Лаборатория" };
        internal static readonly string[] Perks = { "+3% урона","+5 HP","+1 заряд специнструмента","+5% добычи","+1 аптечка","+8% заряда навыка","+4 м отрыва от орды","+2 с усиления ворот" };
        internal static readonly string[] Mods = { "Прицел","Магазин","Глушитель","Компенсатор","Ствол","Боеприпасы","Рукоятка","Лазер" };
        internal static readonly string[] Effects = { "+6% крит. попаданий","+25% патронов с округлением вверх","Тише выстрелы, отрыв от орды растёт быстрее","Отдача слабее на 46%","+8% урона","+12% по броне","Перезарядка быстрее на 12%","+4% крит. попаданий" };
        internal static readonly string[] Rarity = { "Обычное","Улучшенное","Редкое","Эпическое","Легендарное","Экспериментальное" };
        internal static readonly string[] Gates = { "×3","∞","CRIT","FIRE","ICE","EXP","VAMP","RICO","GOLD","SLOW" };
        internal static readonly string[] GateTips = { "Тройной урон за 15 HP","Без расхода патронов","Критические попадания","Зажигательные пули","Заморозка","Разрывные пули","Лечение за убийства","Рикошет","Двойные монеты","Замедление врагов" };
        // A selected hero hears their sibling. Keep captions in the
        // same slot order as the clips, even when voice playback is muted.
        internal const int RadioCount=10;
        static readonly string[] MaxCalls={
            "Провал! В сторону!",
            "Вертолёт! Уходи!",
            "От машины! Сейчас рванёт!",
            "Двое сбоку! Я прикрою!",
            "Блокпост. Ищи, где пройти.",
            "Там выживший! К зелёному кресту!",
            "Грузовик! Жми!",
            "Сзади! Быстрее, быстрее!",
            "Темно… Держись ближе к свету.",
            "Справа припасы. Брать рискованно!"
        };
        static readonly string[] EvaCalls={
            "Яма! Обходи!",
            "В сторону! Он падает!",
            "Отойди от машины, слышишь?",
            "У обочины двое. Вижу их.",
            "Блокпост. Там есть проход!",
            "Там живой! Видишь крест?",
            "Грузовик! Давай, давай!",
            "Беги! Они совсем рядом!",
            "Тише… Иди на свет.",
            "Справа припасы. Не рискуй."
        };
        internal static string PartnerCall(int hero,int slot) =>
            (hero==0 ? EvaCalls : MaxCalls)[slot];
        internal static readonly string[] Tasks = { "Не получить урон","Уничтожить 10 врагов","Идеальное уклонение","Серия из 8 убийств","Не тратить аптечки" };
        internal static float DamageScale(int arsenal,int mods) =>
            (1+Math.Clamp(arsenal,0,3)*.03f)*(1f+Bonus(mods,4));
        internal static float ReloadScale(int hero,int mods) =>
            (hero==1?.90f:1f)*(1f-Bonus(mods,6));
        internal static int Magazine(int initial,int mods) => initial+(initial*ModulePercent(1,Tier(mods,1))+99)/100;
        internal static int Task(int level) => (level - 1) % Tasks.Length;
        internal static int Stars(int level, int hp, int max, int hits, int kills, int dodges, int best, int kits)
        {
            if (hp <= 0) return 0;
            bool extra = Task(level) switch { 0=>hits==0, 1=>kills>=10, 2=>dodges>0, 3=>best>=8, _=>kits==0 };
            return 1 + (hp*2>=max ? 1:0) + (extra?1:0);
        }
        internal static float Duration(Route route, float normal, int stage = 0) => route switch
        {
            Route.Endless => float.PositiveInfinity, Route.Hunt => 150,
            Route.LastMag => 45 + stage * 5, Route.Survival => 90 + stage * 10,
            Route.Rescue => 72 + stage * 13, Route.Daily => 60 + stage * 10,
            Route.Night => 80 + stage * 10, _ => normal
        };
        internal static int TourSeconds(Route route)
        {
            int total = 0;
            for (int i = 0; i < StageCount(route); i++) total += (int)Duration(route, 0, i);
            return total;
        }
        internal static int Day => (int)(DateTime.UtcNow.Ticks / TimeSpan.TicksPerDay);
        internal static int Arc(int level) => level<=50 ? 0 : 1+(level-1)/100;
        internal static int ArcEnd(int arc) => arc==0 ? 50 : arc*100;
        internal static readonly string[] Chapters = { "Бегство из города","Последний радиосигнал","Военная база","Поиск родителей","Лаборатория","Предательство","Заражение","Вакцина","Мегаполис","Источник","Эвакуация" };
        internal static readonly string[] Journal = {
            "На обороте бумажной рыбы проступила карта. Папа обвёл частоту спасателей синим.",
            "На частоте трижды постучали. Так мама звала нас домой со двора.",
            "В караульной нашёлся пропуск в седьмой сектор. На нём имена обоих родителей.",
            "Под маминой койкой — два билета на баржу. На них наши имена.",
            "В лаборатории отец прятал пробы воды. Он знал, что вирус идёт по шлюзам.",
            "За наш адрес Глебу обещали вывезти детей. Он отвёл погоню к пустому складу и вывел нас через коллектор.",
            "Макс скрывал укус. Ева нашла на бинте чёрные жилки. Осталось двое суток.",
            "Холодильник ещё гудел. После второй дозы у Макса спала температура.",
            "Мы вернулись в город за записями. На экранах всё ещё крутят приказ об эвакуации.",
            "Перекрыли заражённый водозабор. С моря ответила мама. Она ждёт у бакена.",
            "Два места на барже пустовали до последней минуты. Мы отдали их Зое и её сыну." };
        internal static int Reward(int streak,int value,bool gold) =>
            value*(gold?2:1)*(streak>=10?12:streak>=5?11:10)/10;
        internal static int BitCount(int bits)
        {
            int n=0;
            for (int i=0;i<8;i++) n+=(bits>>i)&1;
            return n;
        }
    }

    // One instance per attempt. No wall-clock reads during simulation.
    internal sealed class ExpeditionRun
    {
        internal Route route;
        internal int droneRank;

        // A single burn per attempt. A fresh splash refreshes the dose without
        // postponing the next tick. Integer partition preserves the armour roll.
        int acidRemaining, acidTicks;
        float acidTime;
        internal void ClearAcid()
        {
            acidRemaining = acidTicks = 0;
            acidTime = 0f;
        }
        internal void Burn(int dose)
        {
            if (dose <= 0) return;
            acidRemaining = dose;
            acidTicks = 6;
        }
        internal int AcidDamage(float dt)
        {
            if (acidTicks == 0 || dt <= 0f) return 0;
            acidTime += dt;
            int loss = 0;
            while (acidTicks > 0 && acidTime >= .5f - .00001f)
            {
                acidTime -= .5f;
                int tick = (acidRemaining + acidTicks - 1) / acidTicks;
                acidRemaining -= tick;
                acidTicks--;
                loss += tick;
            }
            if (acidTicks == 0) ClearAcid();
            return loss;
        }
        internal float ToolRemaining(int tool, float droneSeconds, float shieldSeconds) => tool switch
        {
            2 => droneSeconds, 4 => fire, 6 => haste, 7 => turret, 8 => shieldSeconds,
            10 => robot, _ => 0f
        };
        internal int gateRank, streak, best, charge, hits, dodges, kits, rescued, bosses, mods, shot, day, events;
        internal float gap, distance, special, dodgeLock, focus, haste, parasite, speed=1, turret, robot,
            supportFire, fire, fireTick, turretX, fireX, alarm, radioTime, eventTime, eventX, lastCut, nextEvent=13, lastDir, night;
        internal float eventDepth, eventStart;
        internal int lastGate = -1;
        internal float linkTime;
        internal const float LinkSeconds = 11.5f;
        internal const int LinkCoins = 25;
        internal const float LinkDuration = 4f;
        internal LinkEffect linkEffect { get; private set; }
        internal float linkLeft { get; private set; }
        internal string LinkCaption => linkEffect switch
        {
            LinkEffect.Escape => "ОТРЫВ",
            LinkEffect.Salvage => "ПОДБОР +50%",
            LinkEffect.Volley => "УРОН +15%",
            _ => ""
        };

        static LinkEffect PairEffect(BonusKind kind) => kind switch
        {
            BonusKind.Heal or BonusKind.Shield => LinkEffect.Escape,
            BonusKind.Magnet or BonusKind.Gold => LinkEffect.Salvage,
            _ => LinkEffect.Volley
        };

        internal string LinkOffer(BonusKind kind, int hp)
        {
            if (kind==BonusKind.Triple && !Active(Power.Triple) && hp<=15) return "МАЛО HP";
            if ((int)kind==lastGate) return "ПОВТОР";
            return PairEffect(kind) switch
            {
                LinkEffect.Escape => "ОТРЫВ",
                LinkEffect.Salvage => "ПОДБОР",
                _ => "УРОН"
            };
        }

        // Capture the offer at spawn so UI never has to scan scene objects.
        internal BonusKind leftOffer, rightOffer;
        internal bool hasOffer;
        internal void Offer(BonusKind left, BonusKind right)
        {
            leftOffer=left;
            rightOffer=right;
            hasOffer=linkTime>0f;
        }

        internal int PickupReward(int value)
        {
            int coins = Expedition.Reward(streak, value, Active(Power.Gold));
            return linkEffect == LinkEffect.Salvage ? coins + coins / 2 : coins;
        }

        // A pair pays once. Refreshing the same bonus cannot farm links.
        internal bool LinkGate(BonusKind kind, bool canStartLink = true)
        {
            hasOffer=false;
            if (linkTime > 0 && lastGate != (int)kind)
            {
                // The second gate decides the effect. A fresh pair replaces
                // the previous effect, never stacks or renews it on a repeat.
                linkEffect = PairEffect(kind);
                if (linkEffect == LinkEffect.Escape) gap = Math.Min(MaxGap, gap + 5f);
                linkLeft = LinkDuration;
                lastGate = -1;
                linkTime = 0;
                Gain(12);
                return true;
            }
            // The interval after the second choice exceeds the link window.
            // Never promise a reward that cannot be reached before the finish.
            lastGate = canStartLink ? (int)kind : -1;
            linkTime = canStartLink ? LinkSeconds : 0f;
            return false;
        }

        // The airborne marker, the rupture and the contact point share the
        // physical road frame. A change of pace changes ETA, never the target.
        internal float MoveEvent(float dt, float speed)
        {
            float before = eventDepth;
            eventDepth -= dt * speed;
            eventTime = Math.Max(0, eventDepth) / Math.Max(.001f, speed);
            return eventDepth > 0 ? -1f : Math.Clamp(before / Math.Max(.000001f, dt*speed), 0f, 1f);
        }

        internal int storyChoice, finalRoute;
        internal int eventKind=-1,radio=-1;
        internal readonly float[] powers=new float[10];
        internal readonly int[] slots={0,1,2}, charges=new int[3], rooms=new int[8];
        // Dossiers 0..5 are common bodies, 6..15 mutations, 16..19 story bosses.
        // Old mixed-mode flags cannot establish a story encounter.
        internal int encounters, newDossiers;
        internal int stage, medalMask, tour, stageReward, supplies, milestones, phase;
        internal bool earnedMedal, horde;
        internal bool CanChooseHorde => stage > 0 && Stages > 0 && route != Route.Daily;
        internal int Stages => Expedition.StageCount(route);
        internal bool FinalStage => Stages > 0 && stage + 1 == Stages;
        internal int DailyKind => Expedition.DailyKind(day, stage);
        internal int DailyTarget => Expedition.DailyTarget(day, stage);
        internal int RescueTarget => Expedition.RescueTarget(stage);
        internal int BossKind(int level) => route == Route.Hunt ? (bosses + stage + tour) % 3 : Expedition.StoryBoss(level);
        internal int WaveOffset => Stages > 0 ? (stage * 5 + tour * 7 + (route == Route.Daily ? day % 31 : 0)) % 43 : 0;
        float Pressure => 1f - .025f * stage;
        internal float PhaseTime(float elapsed, float duration) => route == Route.Survival ? elapsed * 3 / duration : 0;
        internal float WaveFactor(float elapsed, float duration)
        {
            if (route == Route.Endless) return Math.Max(.46f, 1 - elapsed * .0016f);
            float interval = horde ? .85f : 1f;
            if (route == Route.Hunt) return (bosses > 0 ? 2.85f : 3.2f) * Pressure * interval;
            if (route == Route.Survival)
            {
                float phaseTime = PhaseTime(elapsed, duration);
                float since = (phaseTime - phase) * duration / 3;
                // Four seconds of relief after a front passes, then build pressure again.
                if (phase > 0 && since < 4) return 2.6f;
                return Math.Max(.69f, (.98f - phase * .095f) * Pressure) * interval;
            }
            return (Limited ? 1.65f : 1f) * Pressure * interval;
        }
        internal bool BonusMet(int kills) => route switch
        {
            Route.Survival => kills >= 18 + stage * 4,
            Route.Hunt or Route.Daily => kits == 0,
            Route.Night => best >= 6 + stage,
            Route.LastMag => supplies > 0,
            Route.Rescue => rescued == Expedition.RescueZones(stage),
            _ => false
        };
        internal void Discover(int body, Strain variant, int level)
        {
            if (!Campaign) return;
            int id = variant != Strain.Normal ? Expedition.Bodies - 1 + (int)variant :
                body == Expedition.Bodies ? Expedition.BossStart + Expedition.StoryBoss(level) : body;
            encounters |= 1 << id;
        }
        internal int EventCode(int level)
        {
            if (Campaign && events == 0)
            {
                int incident = ZSRStory.Incident(level, finalRoute);
                if (incident >= 0) return incident;
            }
            if (route == Route.Rescue) return 5;
            if (route == Route.LastMag) return events % 2 == 0 ? 6 : (stage + events) % 3;
            if (route == Route.Night) return ((stage + events) % 4) switch { 0 => 3, 1 => 2, 2 => 6, _ => 0 };
            if (route == Route.Survival) return ((stage + events) % 4) switch { 0 => 7, 1 => 6, 2 => 3, _ => 9 };
            int seed = route == Route.Daily ? day : level;
            return (seed + stage * 3 + tour + events + 8) % 10;
        }
        internal float BossArrival => bosses == 0 ? 6 : bosses == 1 ? 36 : 66;
        internal float EventInterval => route == Route.Rescue ? 13 : route == Route.LastMag ? 12 : 18;
        internal float FirstEvent => route == Route.Rescue ? 8 : route == Route.Hunt ? BossArrival : 13;

        internal bool Has(int mod)=>(mods & (1<<mod))!=0;
        internal int ChoosePower(int preferred, int health)
        {
            if (preferred==(int)Power.Infinite && Limited) preferred=(int)Power.Ice;
            if (preferred==(int)Power.Triple && health<=15) preferred=(int)Power.Drain;
            for (int i=0; i<powers.Length; i++)
            {
                int index=(preferred+i)%powers.Length;
                if (powers[index]>0 || (index==(int)Power.Triple && health<=15) ||
                    (index==(int)Power.Infinite && Limited)) continue;
                return index;
            }
            return -1;
        }

        internal bool Active(Power p)=>powers[(int)p]>0;
        internal bool Campaign=>route==Route.Campaign;
        internal bool Limited=>route==Route.LastMag;
        internal bool Dark=>night>0 || route==Route.Night;
        internal float Slow(int hero)=>focus>0?.48f:special>0 && hero==1?.56f:Active(Power.Slow)?.65f:1;
        internal float MaxGap=>28+rooms[6]*4;
        int chargeRemainder;
        internal void Gain(int points)
        {
            chargeRemainder+=points*rooms[5]*8;
            charge=Math.Min(100,charge+points+chargeRemainder/100);
            chargeRemainder=charge==100?0:chargeRemainder%100;
        }
        internal void Hit()
        {
            hits++; streak/=2; gap=Math.Max(0,gap-5);
        }
        internal bool Dodge()
        {
            if (lastCut<=0 || dodgeLock>0) return false;
            dodges++; Gain(18); focus=.32f; dodgeLock=.85f; gap=Math.Min(MaxGap,gap+2);
            return true;
        }
        internal void Tick(float dt, float pace, float dx, float realSeconds)
        {
            linkTime=Math.Max(0,linkTime-dt);
            if (linkTime==0f) hasOffer=false;
            float protectedTime=linkEffect==LinkEffect.Escape ? Math.Min(linkLeft,dt) : 0f;
            if (linkLeft > 0f)
            {
                linkLeft=Math.Max(0,linkLeft-dt);
                if (linkLeft==0f) linkEffect=LinkEffect.None;
            }
            for(int i=0;i<powers.Length;i++) powers[i]=Math.Max(0,powers[i]-(i==(int)Power.Slow?realSeconds:dt));
            if(Math.Abs(dx)>.001f){lastCut=.15f; lastDir=Math.Sign(dx);}
            else lastCut=Math.Max(0,lastCut-dt);
            special=Math.Max(0,special-realSeconds); focus=Math.Max(0,focus-realSeconds); dodgeLock=Math.Max(0,dodgeLock-dt);
            haste=Math.Max(0,haste-dt); parasite=Math.Max(0,parasite-dt); night=Math.Max(0,night-dt);
            float target=parasite>0?.72f:haste>0?1.16f:1;
            speed+=Math.Clamp(target-speed,-dt*2,dt*2);
            // The horde still reacts to hits and scripted encounters.
            // Suppress only the loss from deliberate braking, up to expiry.
            float drift=(pace-1)*11+(.2f+.25f*Expedition.Tier(mods,2));
            gap=Math.Clamp(gap+(drift<0f?dt-protectedTime:dt)*drift,0,MaxGap);
            alarm=Math.Max(0,alarm-dt);
            radioTime=Math.Max(0,radioTime-dt);
        }
    }
}
