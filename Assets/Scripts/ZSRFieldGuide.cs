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
        const int Types = 7;
        Texture2D routeAtlas, specimenAtlas;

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
            BaseHeader(g, "РЕЖИМЫ", "УРОВЕНЬ  " + g.Level + " / " + ZSRGame.MaxLevels, g.GoMenu);
            if (routeAtlas == null) routeAtlas = Resources.Load<Texture2D>("UI/routes");
            int day = displayedDay = Expedition.Day;
            for (int i = 0; i < Expedition.Routes.Length; i++)
            {
                var route = (Route)i;
                var tint = RouteTint(route);
                var button = ButtonSurface(Expedition.Routes[i], 12 + i % 2 * 188, 91 + i / 2 * 164,
                    178, 155, Cyan, () => g.Launch(route), skinTint: route == Route.Campaign ? Orange : HudRim);
                if (i == 0) firstButton = button;
                var card = button.transform;
                Block("mode panel", 1, 1, 176, 153, HudGlass, card);
                AtlasTile(routeAtlas, i, 2, 4, 5, 5, 168, 95, card, .86f);
                Block("route stripe", 5, 99, 168, 2, tint, card);
                int best = g.Read(Expedition.RecordKey(route));
                string badge = route switch
                {
                    Route.Campaign => g.ClearedLevel + " / " + ZSRGame.MaxLevels,
                    Route.Endless => best > 0 ? best + " м" : "∞",
                    Route.Daily when g.Read("daily") >= day => "ГОТОВО",
                    _ => Mathf.CeilToInt(Expedition.Duration(route, g.Plan.Duration)) + " с"
                };
                int badgeWidth = Math.Min(138, Math.Max(44, badge.Length * 8 + 14));
                Block("time plaque", 5, 76, badgeWidth, 23, HudGlass, card);
                Label(badge, 5, 76, badgeWidth, 23, badge == "∞" ? 18 : 12, tint, parent: card);
                string name = Expedition.Routes[i].ToUpperInvariant();
                HudCaption(name, 10, 102, 160, 25, name.Length > 16 ? 12 : 14, TextAnchor.MiddleLeft, card);
                string note = route switch
                {
                    Route.Campaign => "Уровень " + g.Level + (g.Plan.IsBoss ? "  •  Босс" : ""),
                    Route.Daily => (day % 3) switch { 0 => "Убей 12 заражённых", 1 => "Выживи в темноте", _ => "Серия из 6 убийств" },
                    _ => Expedition.Rules[i]
                };
                Label(note, 10, 124, 160, 24, 12, TextMuted, TextAnchor.MiddleLeft, false, card);
                if (best <= 0 || route is Route.Campaign or Route.Daily or Route.Endless) continue;
                string record = route switch
                {
                    Route.Hunt => best + " / 3", Route.Rescue => best + " / 5",
                    Route.LastMag => best + " с", _ => best + " уб."
                };
                int recordWidth = Math.Min(103, record.Length * 7 + 29);
                Block("record plaque", 173 - recordWidth, 76, recordWidth, 23, HudGlass, card);
                Label("★  " + record, 174 - recordWidth, 76, recordWidth - 2, 23, 11, Gold, parent: card);
            }
        }

        static readonly string[] JournalTabs = { "Бестиарий", "Хроника", "Ворота", "Задачи" };
        void OpenJournal(ZSRGame g, JournalSection section)
        {
            journalOrigin = g.State;
            journalSection = section;
            bookPage = g.ClearedLevel > 0 ? LogPage(g.ClearedLevel) : 0;
            specimen = 0;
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
            ZombieType.Brute, ZombieType.Crawler, ZombieType.Boss
        };
        static readonly string[] TypesRu = { "Бродяга", "Бегун", "Токсичный", "Бронированный", "Громила", "Ползун", "Босс" };
        static readonly string[] Attacks = {
            "Идёт на сближение. Кусает, если оказаться прямо перед ним.",
            "Быстро сокращает дистанцию и бьёт когтями на ходу.",
            "Замирает перед плевком. Кислота летит в отмеченное место.",
            "Выдерживает плотный огонь. Вплотную наносит тяжёлый удар.",
            "Бьёт с широкого замаха. Опасен даже на краю соседней полосы.",
            "Держится у самой земли. В толпе легко пропустить его укус.",
            "Перегораживает путь. Перед ударом отмечает опасную зону."
        };
        static readonly string[] Counters = {
            "Сместись до замаха. Не возвращайся на линию укуса, пока он не останется позади.",
            "Освободи соседнюю полосу заранее. Если перезаряжаешься, дай ему пробежать мимо.",
            "Дождись плевка и выйди из метки. Беги дальше по свободной стороне дороги.",
            "Боеприпасы против брони дают +12% урона. Без них начни стрелять с дистанции.",
            "Обходи с запасом. Перед узким проходом используй гранату или щит.",
            "Следи за асфальтом между врагами. Если ползуны сбились в группу, брось гранату.",
            "Выйди за край подсвеченной полосы до конца отсчёта. Оставь рывок для уклонения.",
            "Пока бегуны не окружили тебя, расчисти себе выход на соседнюю полосу.",
            "После предупреждения уйди в сторону. Место прыжка уже выбрано.",
            "Держи дистанцию до самого взрыва. При тесном контакте поставь щит.",
            "Он целится с упреждением. Смени направление, когда он пойдёт наперерез.",
            "Удар замедлит тебя на 1,6 с. Под щитом паразит не подействует.",
            "Уничтожь защитника первым. Он прикрывает соседей, а сам получает полный урон.",
            "Следи за силуэтом в луче фонаря. Оставь рядом свободное место для отхода.",
            "За секунду восстанавливает 6% здоровья. Добей одной очередью или гранатой.",
            "Как только он зафиксирует цель, сместись в сторону и пропусти его вперёд.",
            "После гибели выпускает двух ползунов. Оставь патроны на вторую волну."
        };

        static string EntryName(int id) => id < Types ? TypesRu[id] : Expedition.Strains[id - Types + 1];

        void Bestiary(ZSRGame g)
        {
            if (specimenAtlas == null) specimenAtlas = Resources.Load<Texture2D>("UI/bestiary");
            int known = g.Read("encounters");
            int count = Types + Expedition.Strains.Length - 1;
            int seen = 0, records = 0;
            for (int i = 0; i < count; i++)
            {
                bool found = i < Types ? (known & (1 << (int)Bodies[i])) != 0 : g.Read("strain" + (i - Types + 1)) > 0;
                if (found) { seen++; records |= 1 << i; }
            }
            bool mutation = specimen >= Types;
            int start = mutation ? Types : 0, end = mutation ? count : Types;
            bool met = (records & (1 << specimen)) != 0;
            var tint = mutation ? Gold : Cyan;
            Label("ДОСЬЕ   " + (specimen + 1).ToString("00") + " / " + count, 16, 147, 153, 26, 12, tint, TextAnchor.MiddleLeft);
            Label("Встречено   " + seen + " / " + count, 184, 147, 188, 26, 13, TextMuted, TextAnchor.MiddleRight);
            HudFrame("infected profile", 12, 179, 366, 294, HudRim);
            AtlasTile(specimenAtlas, specimen, 4, 5, 20, 187, 157, 157, content);
            string title = EntryName(specimen).ToUpperInvariant();
            HudCaption(title, 187, 190, 184, 31, title.Length > 10 ? 16 : 19, TextAnchor.MiddleLeft, content);
            Label(met ? "Встречен" : "Разведданные", 188, 221, 175, 23, 13, met ? Green : TextMuted, TextAnchor.MiddleLeft);
            string stat = mutation ? "МУТАЦИЯ" : Mathf.CeilToInt(g.Plan.EnemyHealth(Bodies[specimen])) + " HP   •   УР. " + g.Level;
            Label(stat, 188, 247, 176, 23, 12, tint, TextAnchor.MiddleLeft);
            string attack = mutation ? Expedition.Tactics[specimen - Types + 1] + "." : Attacks[specimen];
            Label(attack, 188, 271, 179, 75, 14, Color.white, TextAnchor.MiddleLeft, false);
            Block("dossier divider", 23, 354, 343, 1, HudRim);
            Label("ТАКТИКА", 25, 364, 310, 22, 12, Gold, TextAnchor.MiddleLeft);
            Label(Counters[specimen], 25, 388, 338, 74, 15, Color.white, TextAnchor.UpperLeft, false);
            Button("Заражённые", 13, 484, 177, 46, mutation ? Cyan : Orange, () => specimen = 0, 15);
            Button("Мутации", 200, 484, 177, 46, mutation ? Orange : Cyan, () => specimen = Types, 15);
            if (!mutation)
            {
                Block("sighting key", 175, 657, 26, 4, Green);
                Label("Встречен в бою", 209, 646, 161, 25, 13, Green, TextAnchor.MiddleLeft);
                Label("Отметки сохраняются после победы или поражения.", 175, 674, 196, 52, 13, TextMuted, TextAnchor.UpperLeft, false);
            }
            for (int id = start; id < end; id++)
            {
                int index = id, offset = id - start;
                bool chosen = id == specimen;
                var button = ButtonSurface(EntryName(id), 13 + offset % 5 * 74, 542 + offset / 5 * 100,
                    68, 91, Cyan, () => specimen = index, redraw: !chosen, skinTint: chosen ? Orange : PanelLight);
                if (chosen) firstButton = button;
                var card = button.transform;
                AtlasTile(specimenAtlas, id, 4, 5, 3, 3, 62, 62, card);
                if ((records & (1 << id)) != 0) Block("sighting", 3, 61, 62, 4, Green, card);
                string name = id == 3 ? "В броне" : EntryName(id);
                ButtonCaption(name, 1, 65, 66, 24, name.Length > 9 ? 9 : 11,
                    chosen ? Dark : Color.white, TextAnchor.MiddleCenter, card);
            }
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
            Image(ChapterSky(new ZSRLevelPlan(start).Environment), 21, 221, 348, 168, true, alpha:.8f);
            Block("chapter title", 21, 327, 348, 62, HudGlass);
            HudCaption(Expedition.Chapters[n].ToUpperInvariant(), 25, 333, 340, 50, 19, TextAnchor.MiddleCenter, content);
            int finish = Expedition.ArcEnd(n);
            int found = Math.Clamp(g.ClearedLevel - start + 1, 0, finish - start + 1);
            Label("Записи главы   " + found + " / " + (finish - start + 1),
                25, 414, 340, 29, 15, Gold);
            string hint = found > 0
                ? "Можно читать уже найденные записи. Итог главы откроется после уровня " + finish + "."
                : "Первая запись откроется после уровня " + start + ".";
            Label(unlocked ? Expedition.Journal[n] : hint, 37, 456, 316, 122, 16, Color.white);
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
            Label("Пройди двое разных ворот за " + ExpeditionRun.LinkSeconds.ToString("0.#", Russian) +
                " с и получи " + ExpeditionRun.LinkCoins + " монет и 12 заряда.", 28, 669, 334, 57, 14, TextMuted);
        }

        void ChallengeLog(ZSRGame g)
        {
            HudFrame("missions", 12, 152, 366, 586, HudRim);
            HudCaption("ЗАДАЧИ И ДОСТИЖЕНИЯ", 25, 164, 340, 35, 18, TextAnchor.MiddleLeft, content);
            int day = displayedDay = Expedition.Day;
            int prize = Expedition.DailyPrize(day, g.Read("daily"));
            int kills = g.Read("weekPeriod") == day / 7 ? g.Read("week") : 0;
            int dodge = g.Read("seasonPeriod") == day / 90 ? g.Read("season") : 0;
            string[] tasks = {
                ZSRGame.DailyGoal(day), "Неделя   •   Убить 150 заражённых", "Сезон   •   50 уклонений",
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
