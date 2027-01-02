using System;
using UnityEngine;
using UnityEngine.UI;

namespace ZombieSurvivalRun
{
    public sealed partial class ZSRInterface
    {
        enum JournalSection { Bestiary, Chronicle, Gates, Tasks }
        JournalSection journalSection;
        ZSRState journalOrigin;
        int specimen, bookPage, displayedDay;
        bool basicGates;
        Route selectedMode;
        bool chooseHorde;
        Texture2D routeAtlas, specimenAtlas, bossAtlas, storyAtlas;

        void StoryArt(int chapter, float x, float y, float width, float height, float focus = .45f)
        {
            if (storyAtlas == null) storyAtlas = Resources.Load<Texture2D>("UI/chronicle");
            AtlasTile(storyAtlas, chapter, 4, 3, x, y, width, height, content, focus);
        }

        // A single shared texture for each screen. Inset the UVs past the
        // compressed edge blocks and crop inside one cell, even after downscaling.
        void AtlasTile(Texture2D atlas, int index, int columns, int rows, float x, float y,
            float w, float h, Transform parent, float verticalFocus = .5f)
        {
            if (atlas == null) return;
            float cellW = 1f / columns, cellH = 1f / rows;
            float width = cellW - 10f / atlas.width, height = cellH - 10f / atlas.height;
            if (width <= 0f || height <= 0f) return;
            float fit = Mathf.Min(width * atlas.width / w, height * atlas.height / h);
            width = w * fit / atlas.width;
            height = h * fit / atlas.height;
            float u = index % columns * cellW + (cellW - width) * .5f;
            float v = 1f - (index / columns + 1) * cellH + 5f / atlas.height +
                Mathf.Max(0, cellH - height - 10f / atlas.height) * verticalFocus;
            var image = Rect("Field illustration", parent, x, y, w, h).gameObject.AddComponent<RawImage>();
            image.texture = atlas;
            image.uvRect = new Rect(u, v, width, height);
            image.color = Color.white;
            image.raycastTarget = false;
        }

        // A method keeps the shared palette independent of the order in which
        // Unity compiles the static fields of this partial class.
        static Color RouteTint(Route route) => route switch
        {
            Route.Campaign => Orange,
            Route.Endless => Gold,
            Route.Hunt => new Color(1f, .34f, .22f),
            Route.Night => new Color(.52f, .63f, 1f),
            Route.LastMag => new Color(1f, .73f, .45f),
            Route.Rescue => new Color(.44f, .91f, .58f),
            _ => Cyan
        };

        void ModeGallery(ZSRGame g)
        {
            if(NextLesson(g)==Intro.Modes)Complete(g,ModesLesson);
            if (routeAtlas == null) routeAtlas = Resources.Load<Texture2D>("UI/routes");
            int day = displayedDay = Expedition.Day;
            if (selectedMode != Route.Campaign)
            {
                ModeBrief(g, selectedMode, day);
                return;
            }
            BaseHeader(g, "РЕЖИМЫ", "УРОВЕНЬ  " + g.Level + " / " + ZSRGame.MaxLevels, g.GoMenu);
            for (int i = 0; i < Expedition.Routes.Length; i++)
            {
                var route = (Route)i;
                var tint = RouteTint(route);
                var button = ButtonSurface(Expedition.Routes[i], 12 + i % 2 * 188, 91 + i / 2 * 164,
                    178, 155, Cyan, () =>
                    {
                        if (route == Route.Campaign) g.Launch(route);
                        else { selectedMode = route; chooseHorde = false; }
                    }, skinTint: route == Route.Campaign ? Orange : HudRim);
                if (i == 0) firstButton = button;
                var card = button.transform;
                Block("mode panel", 1, 1, 176, 153, HudGlass, card);
                AtlasTile(routeAtlas, i, 2, 4, 5, 5, 168, 95, card, .86f);
                Block("route stripe", 5, 99, 168, 2, tint, card);
                int best = g.Read(Expedition.RecordKey(route));
                int stages = Expedition.StageCount(route);
                int stage = Expedition.Stage(route, g.Read(Expedition.StageKey(route)), g.Read("trailDay"), day);
                string badge = route switch
                {
                    Route.Campaign => g.ClearedLevel + " / " + ZSRGame.MaxLevels,
                    Route.Endless => best > 0 ? best + " м" : "∞",
                    Route.Daily when g.Read("daily") >= day => "ГОТОВО",
                    _ => "ЭТАП " + (stage + 1) + "/" + stages
                };
                int badgeWidth = Math.Min(138, Math.Max(44, badge.Length * 8 + 14));
                Block("time plaque", 5, 76, badgeWidth, 23, HudGlass, card);
                Label(badge, 5, 76, badgeWidth, 23, badge == "∞" ? 18 : 12, tint, parent: card);
                string name = Expedition.Routes[i].ToUpperInvariant();
                HudCaption(name, 10, 102, 160, 25, name.Length > 16 ? 12 : 14, TextAnchor.MiddleLeft, card);
                string note = route switch
                {
                    Route.Campaign => "Уровень " + g.Level + (g.Plan.IsBoss ? "  •  Босс" : ""),
                    Route.Daily => Expedition.DailyGoal(day, stage),
                    Route.Rescue => "Спаси " + Expedition.RescueTarget(stage) + " из " + Expedition.RescueZones(stage) + " групп",
                    _ => Expedition.Rules[i]
                };
                Label(note, 10, 124, 160, 24, 12, TextMuted, TextAnchor.MiddleLeft, false, card);
                if (best <= 0 || route is Route.Campaign or Route.Daily or Route.Endless) continue;
                string record = route switch
                {
                    Route.Hunt => best + " / 3", Route.Rescue => best + " гр.",
                    Route.LastMag => best + " с", _ => best + " уб."
                };
                int recordWidth = Math.Min(103, record.Length * 7 + 29);
                Block("record plaque", 173 - recordWidth, 76, recordWidth, 23, HudGlass, card);
                Label("★  " + record, 174 - recordWidth, 76, recordWidth - 2, 23, 11, Gold, parent: card);
            }
        }

        static readonly string[] RouteBriefings = {
            "",
            "Каждый километр даёт монеты и 25 заряда. На нечётных рубежах гаснет свет, на чётных возвращается до 15 HP.",
            "Три волны орды. Между ними появится передышка, добавятся 20 заряда и до 5 метров отрыва.",
            "Боссы выходят по одному. Пока ждёшь следующего, собирай бонусы и заряжай навык. Успей до конца отсчёта.",
            "Видимость ограничена лучом фонаря. Ночные заражённые быстрее. Оставляй путь для обхода.",
            "Здесь нет перезарядки. Встань на полосу грузовика и включи рывок за секунду до встречи. Получишь полмагазина.",
            "Добеги до зелёной метки в момент встречи. Следи за указателем стороны следующей группы.",
            "Цель меняется на каждом этапе. Вся серия обновляется в полночь по UTC. Награда за финал выдаётся раз в день."
        };

        static string Minutes(int seconds) => (seconds / 60) + ":" + (seconds % 60).ToString("00");

        void ModeBrief(ZSRGame g, Route route, int day)
        {
            var run = new ExpeditionRun { route = route, day = day };
            g.LoadTrail(run);
            int i = (int)route, stages = run.Stages, step = run.stage;
            bool endless = route == Route.Endless;
            int seconds = Expedition.TourSeconds(route);
            string length = endless ? "БЕЗ ФИНИША" : (route == Route.Hunt ? "ДО " : "") + Minutes(seconds) + "  •  " + stages + " ЭТАПОВ";
            BaseHeader(g, "РЕЖИМЫ", length, () => selectedMode = Route.Campaign);
            var tint = RouteTint(route);
            HudFrame("trail map", 12, 93, 366, 293, HudRim);
            AtlasTile(routeAtlas, i, 2, 4, 19, 100, 352, 201, content, .82f);
            Block("horizon", 19, 299, 352, 3, tint);
            HudCaption(Expedition.Routes[i].ToUpperInvariant(), 24, 309, 342, 34, 21, TextAnchor.MiddleLeft, content);
            int best = g.Read(Expedition.RecordKey(route));
            if (endless) Label("Лучшая дистанция   " + best + " м", 25, 341, 336, 31, 15, Gold, TextAnchor.MiddleLeft);
            for (int n = 0; n < stages; n++)
            {
                float w = 344f / stages, x = 23 + n * w;
                bool medal = (run.medalMask & (1 << n)) != 0;
                Block("stage track", x, 348, w - 3, 26, n == step ? Orange : n < step ? new Color(.09f,.38f,.25f) : PanelLight);
                Label((medal ? "★ " : "") + (n + 1), x, 348, w - 3, 26, 13, n == step ? Dark : medal ? Gold : Color.white);
            }
            HudFrame("stage orders", 12, 395, 366, 261, HudRim);
            string goal = route switch
            {
                Route.Daily => Expedition.DailyGoal(day, step),
                Route.Rescue => "Спаси " + run.RescueTarget + " из " + Expedition.RescueZones(step) + " групп",
                Route.Hunt => "Уничтожь трёх боссов",
                Route.Survival => "Переживи три волны",
                _ => Expedition.Rules[i]
            };
            string time = endless ? "" : Minutes((int)Expedition.Duration(route, 0, step));
            HudCaption(goal, 25, 406, 276, 34, 17, TextAnchor.MiddleLeft, content);
            Label(time, 302, 405, 62, 34, 16, Gold, TextAnchor.MiddleRight);
            // The first-stage briefing is part of the launch screen. It has
            // no timer, and never requires a second confirmation to play.
            if(step==0)
            {
                Block("first stage accent",24,447,3,78,tint);
                Label("КАК ИГРАТЬ",34,444,327,22,12,Gold,TextAnchor.MiddleLeft);
                Label(RouteBriefings[i],34,466,327,62,14,Color.white,TextAnchor.UpperLeft,false);
            }
            else Label(RouteBriefings[i],25,449,340,82,15,Color.white,TextAnchor.UpperLeft,false);
            Block("reward divider", 25, 530, 340, 1, HudRim);
            if (endless)
            {
                Label("За первый километр  +100 монет", 25, 539, 340, 36, 16, Gold, TextAnchor.MiddleLeft);
                Label("При поражении сохраняется половина добычи. Рекорд измеряется в метрах.", 25, 579, 340, 59, 14, TextMuted, TextAnchor.MiddleLeft, false);
            }
            else
            {
                bool medal = (run.medalMask & (1 << step)) != 0;
                int reward = route == Route.Daily ? Expedition.DailyPrize(day, g.Read("daily")) : Expedition.TourReward(route);
                Label(medal ? "★  Медаль получена" : "★  " + Expedition.BonusGoal(route, step) + "   +" + Expedition.MedalReward,
                    25, 536, 340, 32, 14, Gold, TextAnchor.MiddleLeft);
                Label(reward > 0 ? "За финал серии   +" + Money(reward) + " монет" : "Награда дня получена",
                    25, 570, 340, 28, 15, Green, TextAnchor.MiddleLeft);
                if (run.CanChooseHorde)
                {
                    Button("ОБЫЧНЫЕ ВОЛНЫ", 22, 602, 158, 45, chooseHorde ? Cyan : Orange, () => chooseHorde = false, 13);
                    Button("ЧАЩЕ   +" + Expedition.HordeReward + " ЗА ПОБЕДУ", 184, 602, 183, 45, chooseHorde ? Orange : Cyan, () => chooseHorde = true, 12);
                }
                else Label(run.FinalStage ? "Финал серии. Если проиграешь, сможешь повторить этот этап." : "Победа открывает следующий этап. При поражении можно повторить текущий.", 25, 599, 340, 48, 13, TextMuted, TextAnchor.MiddleLeft, false);
            }
            firstButton = Button(endless ? "НАЧАТЬ ЗАБЕГ" : "НАЧАТЬ ЭТАП  " + (step + 1) + " / " + stages,
                15, 671, 360, 61, Orange, () => { selectedMode = Route.Campaign; g.Launch(route, run.CanChooseHorde && chooseHorde); }, 19);
        }

        static readonly string[] JournalTabs = { "Бестиарий", "Хроника", "Ворота", "Задачи" };
        void OpenJournal(ZSRGame g, JournalSection section)
        {
            journalOrigin = g.State;
            journalSection = section;
            bookPage = g.ClearedLevel > 0 ? LogPage(g.ClearedLevel) : 0;
            specimen = FirstFound(g.Read(Expedition.StoryKey), 0, Expedition.Bodies);
            basicGates = false;
            g.OpenJournal();
        }

        void CloseJournal(ZSRGame g)
        {
            if (journalOrigin == ZSRState.Base) g.EnterBase();
            else if (journalOrigin == ZSRState.Bonuses) g.GoBonuses();
            else g.GoMenu();
        }

        void FieldGuide(ZSRGame g)
        {
            BaseHeader(g, "ЖУРНАЛ", "ПОЛЕВОЙ СПРАВОЧНИК", () => CloseJournal(g));
            for (int i = 0; i < JournalTabs.Length; i++)
            {
                var section = (JournalSection)i;
                bool selected = section == journalSection;
                Button(JournalTabs[i], 11 + i * 93, 92, 89, 46, selected ? Orange : Cyan,
                    () => journalSection = section, 13, redraw: !selected);
            }
            switch (journalSection)
            {
                case JournalSection.Bestiary: Bestiary(g); break;
                case JournalSection.Chronicle: Chronicle(g); break;
                case JournalSection.Gates: GateGuide(g); break;
                case JournalSection.Tasks: ChallengeLog(g); break;
            }
        }

        // Portrait order follows the art sheet, independent of the save's enum order.
        static readonly ZombieType[] Bodies = {
            ZombieType.Walker, ZombieType.Runner, ZombieType.Toxic, ZombieType.Armored,
            ZombieType.Brute, ZombieType.Crawler
        };
        static readonly string[] TypesRu = { "Бродяга", "Бегун", "Токсичный", "Бронированный", "Громила", "Ползун" };
        static readonly string[] Attacks = {
            "Идёт на сближение. Кусает, если оказаться прямо перед ним.",
            "Быстро сокращает дистанцию и бьёт когтями на ходу.",
            "Плюёт в отмеченную зону. Кислота жжёт 3 секунды. Аптечка снимает ожог.",
            "Выдерживает плотный огонь. Вплотную наносит тяжёлый удар.",
            "Бьёт с широкого замаха. Опасен даже на краю соседней полосы.",
            "Держится у самой земли. В толпе легко пропустить его укус."
        };
        static readonly string[] Counters = {
            "Сместись до замаха. Не возвращайся на линию укуса, пока он не останется позади.",
            "Освободи соседнюю полосу заранее. Если перезаряжаешься, дай ему пробежать мимо.",
            "Дождись плевка и выйди из метки. Беги дальше по свободной стороне дороги.",
            "Боеприпасы против брони дают +12% урона. Без них начни стрелять с дистанции.",
            "Обходи с запасом. Перед узким проходом используй гранату или щит.",
            "Следи за асфальтом между врагами. Если ползуны сбились в группу, брось гранату.",
            "Пока бегуны не окружили тебя, расчисти себе выход на соседнюю полосу.",
            "После предупреждения уйди в сторону. Место прыжка уже выбрано.",
            "Держи дистанцию до самого взрыва. При тесном контакте поставь щит.",
            "Он целится с упреждением. Смени направление, когда он пойдёт наперерез.",
            "Удар замедлит тебя на 1,6 с. Под щитом паразит не подействует.",
            "Уничтожь защитника первым. Он прикрывает соседей, а сам получает полный урон.",
            "Следи за силуэтом в луче фонаря. Оставь рядом свободное место для отхода.",
            "За секунду восстанавливает 6% здоровья. Добей одной очередью или гранатой.",
            "Как только он зафиксирует цель, сместись в сторону и пропусти его вперёд.",
            "После гибели выпускает двух ползунов. Оставь патроны на вторую волну.",
            "Уходи к ближайшему краю отмеченной зоны. После удара вернись на линию огня.",
            "После широкого удара дождись прицела. Как только полоса замрёт, сместись в сторону.",
            "После второго удара жди двух бегунов. Сохрани гранату для подкрепления.",
            "После первого удара придут бегуны. Следи за каждой новой полосой, не возвращайся к центру слишком рано."
        };

        static readonly string[] BossAttacks = {
            "Бьёт по широкой полосе прямо перед собой.",
            "Чередует широкий удар и удар по позиции героя.",
            "Зовёт стаю на втором ударе, затем через каждые три удара.",
            "Серия из широкого и трёх прицельных ударов. Вызывает стаю."
        };
        static readonly string[] BossShort = { "Мутант", "Каратель", "Повелитель", "Прародитель" };
        static readonly string[] Categories = { "Заражённые", "Мутации", "Боссы" };
        static readonly int[] Boundaries = { 0, Expedition.Bodies, Expedition.BossStart, Expedition.Dossiers };

        // Save bits for the six bodies follow ZombieType. Gallery order follows the art.
        static int DossierId(int index) => index < Expedition.Bodies ? (int)Bodies[index] : index;
        static bool Found(int records, int index) => (records & (1 << DossierId(index))) != 0;
        static int FirstFound(int records, int start, int end)
        {
            for (int i = start; i < end; i++) if (Found(records, i)) return i;
            return start;
        }
        static string EntryName(int index) => index < Expedition.Bodies ? TypesRu[index] :
            index < Expedition.BossStart ? Expedition.Strains[index - Expedition.Bodies + 1] :
            Expedition.BossNames[index - Expedition.BossStart];

        void PortraitTile(int index, int x, int y, int size, Transform parent)
        {
            if (index >= Expedition.BossStart)
            {
                if (bossAtlas == null) bossAtlas = Resources.Load<Texture2D>("UI/bosses");
                AtlasTile(bossAtlas, index - Expedition.BossStart, 2, 2, x, y, size, size, parent);
                return;
            }
            if (specimenAtlas == null) specimenAtlas = Resources.Load<Texture2D>("UI/bestiary");
            // Skip the single generic boss illustration on the old sheet.
            AtlasTile(specimenAtlas, index < Expedition.Bodies ? index : index + 1, 4, 5, x, y, size, size, parent);
        }

        void Bestiary(ZSRGame g)
        {
            int records = g.Read(Expedition.StoryKey);
            int group = specimen < Expedition.Bodies ? 0 : specimen < Expedition.BossStart ? 1 : 2;
            int start = Boundaries[group], end = Boundaries[group + 1];
            bool known = Found(records, specimen);
            var tint = group == 0 ? Cyan : group == 1 ? Gold : Orange;
            Label("ДОСЬЕ   " + (specimen + 1).ToString("00"), 16, 147, 143, 26, 12, tint, TextAnchor.MiddleLeft);
            Label("Открыто   " + Expedition.CountDossiers(records) + " / " + Expedition.Dossiers, 174, 147, 198, 26, 13, TextMuted, TextAnchor.MiddleRight);
            HudFrame("infected profile", 12, 179, 366, 294, HudRim);
            if (known)
            {
                PortraitTile(specimen, 20, 187, 157, content);
                string title = EntryName(specimen).ToUpperInvariant();
                HudCaption(title, 187, 190, 184, 31, title.Length > 14 ? 14 : title.Length > 10 ? 16 : 19, TextAnchor.MiddleLeft, content);
                int level = Math.Clamp(g.Read(Expedition.FoundKey(DossierId(specimen)), 1), 1, ZSRGame.MaxLevels);
                Label("Первая встреча  •  Ур. " + level, 188, 221, 175, 23, 12, Green, TextAnchor.MiddleLeft);
                string stat = group == 1 ? "МУТАЦИЯ" : Mathf.CeilToInt(new ZSRLevelPlan(level).EnemyHealth(
                    group == 0 ? Bodies[specimen] : ZombieType.Boss)) + " HP   •   УР. " + level;
                Label(stat, 188, 247, 176, 23, 12, tint, TextAnchor.MiddleLeft);
                string attack = group == 0 ? Attacks[specimen] : group == 1 ? Expedition.Tactics[specimen - start + 1] + "." : BossAttacks[specimen - start];
                Label(attack, 188, 271, 179, 75, 14, Color.white, TextAnchor.MiddleLeft, false);
                Block("dossier divider", 23, 354, 343, 1, HudRim);
                Label("ТАКТИКА", 25, 364, 310, 22, 12, Gold, TextAnchor.MiddleLeft);
                Label(Counters[specimen], 25, 388, 338, 74, 15, Color.white, TextAnchor.UpperLeft, false);
            }
            else
            {
                Image(ChapterSky(g.Chapter), 20, 187, 350, 147, true, alpha:.48f);
                Label("?", 25, 202, 340, 82, 56, tint);
                HudCaption("НЕИЗВЕСТНЫЙ ПРОТИВНИК", 25, 284, 340, 42, 17, TextAnchor.MiddleCenter, content);
                Label("Встреть его в основной кампании. Досье откроется даже при поражении.", 38, 350, 314, 66, 16, Color.white, TextAnchor.MiddleCenter, false);
                Label("В дополнительных режимах досье не открываются.", 31, 413, 328, 48, 13, TextMuted);
            }
            for (int i = 0; i < Categories.Length; i++)
            {
                int section = i;
                Button(Categories[i], 12 + 124 * i, 484, 118, 46, group == i ? Orange : Cyan,
                    () => specimen = FirstFound(records, Boundaries[section], Boundaries[section+1]), 14);
            }
            int columns = group == 0 ? 3 : group == 1 ? 5 : 4;
            int stride = 370 / columns;
            for (int i = start; i < end; i++)
            {
                int index = i, offset = i - start;
                bool open = Found(records, i), chosen = i == specimen;
                int w = stride - 6, h = group == 2 ? 110 : 91, size = h - 29;
                var button = ButtonSurface(open ? EntryName(i) : "Досье " + (i + 1), 13 + offset % columns * stride,
                    542 + offset / columns * 100, w, h, Cyan, () => specimen = index, redraw: !chosen,
                    skinTint: chosen ? Orange : PanelLight);
                if (chosen) firstButton = button;
                var card = button.transform;
                if (open) PortraitTile(i, (w - size) / 2, 3, size, card);
                else
                {
                    Block("undiscovered", 3, 3, w - 6, size, HudGlass, card);
                    Label("?", 3, 3, w - 6, size, 27, chosen ? Orange : TextMuted, parent: card);
                }
                string name = !open ? "№ " + (i + 1).ToString("00") : i == 3 ? "В броне" :
                    group == 2 ? BossShort[offset] : EntryName(i);
                Label(name, 1, h - 26, w - 2, 24, name.Length > 9 ? 9 : 11, chosen ? Dark : Color.white, parent: card);
            }
            if (group == 2) Label("Боссы открываются при встрече в сюжетном забеге.", 24, 669, 342, 54, 14, TextMuted);
        }

        const int NotesPerPage = 5;
        static int LogPage(int level) => Expedition.Chapters.Length + (level - 1) / NotesPerPage;

        void FieldLog(ZSRGame g)
        {
            int cleared = Math.Min(g.ClearedLevel, ZSRLevelPlan.Count);
            int page = Math.Min(bookPage, LogPage(cleared));
            int first = (page - Expedition.Chapters.Length) * NotesPerPage + 1;
            int last = Math.Min(first + NotesPerPage - 1, cleared);
            int choice = g.Read("choice");

            Label("ПУТЕВЫЕ ЗАПИСКИ", 28, 223, 334, 23, 12, TextMuted);
            Label(ZSRChronicle.Title(first).ToUpperInvariant(), 24, 246, 342, 32, 19, Color.white);
            for (int level = first; level <= last; level++)
            {
                int y = 282 + (level - first) * 64;
                if ((level - first) % 2 == 0) Block("Entry", 20, y, 350, 64, PanelLight);
                Label(level.ToString(), 22, y, 45, 64, 13, Gold);
                Label(ZSRChronicle.After(level, choice), 71, y, 292, 64, 14, Color.white,
                    TextAnchor.MiddleLeft, false);
            }
            Button("‹", 23, 611, 88, 48, Cyan, () => bookPage = page - 1, 24, first > 1);
            Label(first + "–" + last + " / " + cleared, 111, 611, 168, 48, 14, TextMuted);
            Button("›", 279, 611, 88, 48, Cyan, () => bookPage = page + 1, 24, last < cleared);
            Button("ГЛАВЫ", 23, 671, 146, 48, Cyan, () => bookPage = Expedition.Arc(first), 14);
            Button("К ПОСЛЕДНЕЙ", 177, 671, 190, 48, Cyan, () => bookPage = LogPage(cleared), 14, last < cleared);
        }

        void Chronicle(ZSRGame g)
        {
            HudFrame("field notebook", 12, 152, 366, 586, HudRim);
            Label("ХРОНИКА", 25, 165, 141, 33, 15, Gold, TextAnchor.MiddleLeft);
            Label(g.ClearedLevel + " / " + ZSRGame.MaxLevels + " записей", 166, 165, 194, 33, 14, TextMuted, TextAnchor.MiddleRight);
            Block("page divider", 24, 207, 342, 1, HudRim);
            if (bookPage >= Expedition.Chapters.Length && g.ClearedLevel > 0)
            {
                FieldLog(g);
                return;
            }
            int count = Expedition.Chapters.Length;
            int n = Math.Clamp(bookPage, 0, count - 1);
            int start = n == 0 ? 1 : Expedition.ArcEnd(n - 1) + 1;
            bool unlocked = g.Read("note" + n) > 0 || g.ClearedLevel >= Expedition.ArcEnd(n);
            if (g.ClearedLevel >= start) StoryArt(unlocked && n == count - 1 ? count : n, 21, 221, 348, 168, .35f);
            else Image(ChapterSky(new ZSRLevelPlan(start).Environment), 21, 221, 348, 168, true, alpha:.6f);
            Block("chapter title", 21, 344, 348, 45, HudGlass);
            HudCaption(Expedition.Chapters[n].ToUpperInvariant(), 25, 344, 340, 45, 19, TextAnchor.MiddleCenter, content);
            int finish = Expedition.ArcEnd(n);
            int found = Math.Clamp(g.ClearedLevel - start + 1, 0, finish - start + 1);
            Label("Записи главы   " + found + " / " + (finish - start + 1),
                25, 414, 340, 29, 15, Gold);
            string hint = found > 0
                ? "Можно читать уже найденные записи. Итог главы откроется после уровня " + finish + "."
                : "Первая запись откроется после уровня " + start + ".";
            string summary = unlocked ? Expedition.Journal[n] : hint;
            if (unlocked && n == count - 1) summary = g.Ending;
            Label(summary, 37, 456, 316, 122, 16, Color.white);
            Button("‹", 23, 586, 90, 54, Cyan, () => bookPage = n - 1, 24, n > 0);
            Label((n + 1) + " / " + count, 120, 586, 150, 54, 16, TextMuted);
            Button("›", 277, 586, 90, 54, Cyan, () => bookPage = n + 1, 24, n + 1 < count);
            Button("ТЕКУЩАЯ ГЛАВА", 23, 670, 177, 48, Cyan, () => bookPage = Expedition.Arc(g.Level), 13);
            Button("ЧИТАТЬ", 208, 670, 159, 48, Orange, () => bookPage = LogPage(start), 14, g.ClearedLevel >= start);
        }

        void GateGuide(ZSRGame g)
        {
            HudFrame("gate notes", 12, 152, 366, 586, HudRim);
            Button("Особые", 21, 166, 168, 46, basicGates ? Cyan : Orange, () => basicGates = false, 15, redraw: basicGates);
            Button("Базовые", 201, 166, 168, 46, basicGates ? Orange : Cyan, () => basicGates = true, 15, redraw: !basicGates);
            int lab = Math.Clamp(g.Read("room7"), 0, 3);
            int count = basicGates ? 6 : Expedition.Gates.Length;
            int step = basicGates ? 73 : 44;
            for (int i = 0; i < count; i++)
            {
                int y = 225 + step * i;
                var kind = (BonusKind)(basicGates ? i : 6 + i);
                var art = ZSRVeilGateView.Appearance(kind);
                int h = step - 5;
                Block("gate tab", 23, y, 72, h, Color.Lerp(Panel, art.tint, .2f));
                Label(art.label, 23, y, 72, h, art.label == "∞" ? 19 : 14, art.tint);
                string description = basicGates ? GateDescription(g, kind) : art.title;
                Label(description, 104, y, 214, h, 14, Color.white, TextAnchor.MiddleLeft, false);
                float duration = basicGates ? g.BonusDuration(kind) : Expedition.PowerSeconds(i, lab);
                if (duration > 0) Label(duration.ToString("0.##", Russian) + " с", 315, y, 49, h, 12, art.tint, TextAnchor.MiddleRight);
            }
            Label("Разные ворота за " + ExpeditionRun.LinkSeconds.ToString("0.#", Russian) +
                " с дают +" + ExpeditionRun.LinkCoins + " монет и +12 заряда.\n" +
                "Вторые ворота на 4 с дают один эффект", 24, 663, 342, 34, 12, TextMuted);
            Label(basicGates ? "ЩИТ / HP   +5 м, при торможении орда не догоняет\nМАГНИТ   +50% за подбор     •     Прочие   +15% урона"
                : "GOLD   +50% за подбор монет\nОстальные ворота   +15% к урону оружия",
                24, 696, 342, 38, 12, Gold);
        }

        void ChallengeLog(ZSRGame g)
        {
            HudFrame("missions", 12, 152, 366, 586, HudRim);
            HudCaption("ЗАДАЧИ И ДОСТИЖЕНИЯ", 25, 164, 340, 35, 18, TextAnchor.MiddleLeft, content);
            int day = displayedDay = Expedition.Day;
            int prize = Expedition.DailyPrize(day, g.Read("daily"));
            int daily = Expedition.Stage(Route.Daily, g.Read(Expedition.StageKey(Route.Daily)), g.Read("trailDay"), day);
            int kills = g.Read("weekPeriod") == day / 7 ? g.Read("week") : 0;
            int dodge = g.Read("seasonPeriod") == day / 90 ? g.Read("season") : 0;
            string[] tasks = {
                prize == 0 ? "Испытание дня завершено" : "Этап  " + (daily+1) + "/5  •  " + Expedition.DailyGoal(day, daily), "Неделя   •   Убить 150 заражённых", "Сезон   •   50 уклонений",
                "Макс   •   10 побед", "Ева   •   10 побед", "Победа без урона", "Лучшая серия", "Звёзды кампании"
            };
            string[] values = {
                prize == 0 ? "Готово" : "+" + prize, kills + " / 150", dodge + " / 50",
                Math.Min(10, g.Read("hero0")) + " / 10", Math.Min(10, g.Read("hero1")) + " / 10",
                g.Read("clean") > 0 ? "Есть" : "+100", g.Read("combo").ToString(), g.Read("stars") + " / " + 3 * ZSRGame.MaxLevels
            };
            for (int i = 0; i < tasks.Length; i++)
            {
                int y = 231 + i * 51;
                Block("challenge card", 20, y, 350, 46, PanelLight);
                Label(tasks[i], 28, y, 240, 46, 13, Color.white, TextAnchor.MiddleLeft);
                Label(values[i], 270, y, 89, 46, 12, Gold, TextAnchor.MiddleRight);
            }
            Label("За неделю +1200, за сезон +3500 монет.\n10 побед героем открывают его полевой окрас.", 24, 646, 342, 70, 13, Cyan);
        }
    }
}
