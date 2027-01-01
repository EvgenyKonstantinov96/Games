using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace ZombieSurvivalRun
{
    /// <summary>Unity Canvas UI. Menu wallpaper is fullscreen; gameplay 3D is never obscured by a solid overlay.</summary>
    // Present once after ZSRRunFrame (30) resolves grenade, spit and finish
    // events. Keep keyboard navigation in Update with the other input.
    [DefaultExecutionOrder(50)]
    public sealed partial class ZSRInterface : MonoBehaviour
    {
        static readonly Color Dark = new Color(.020f, .031f, .047f, 1);
        static readonly Color Panel = new Color(.062f, .092f, .123f, .95f);
        static readonly Color PanelLight = new Color(.11f, .15f, .19f, .98f);
        static readonly Color Orange = new Color(1f, .56f, .14f, 1);
        static readonly Color Gold = new Color(1f, .80f, .35f, 1);
        static readonly Color Cyan = new Color(.34f, .77f, .93f, 1);
        static readonly Color TextMuted = new Color(.64f, .75f, .80f, 1);
        static readonly Color Green = new Color(.26f, .83f, .39f, 1);
        static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
        const float W=390f;

        Canvas canvas;
        RectTransform root, content, background;
        Font font, buttonFont;
        Texture2D artMax, artEva, survivorsArt, artRifle, sectionWallpaper, symbolAtlas;
        Texture2D titleArt, sectionPlate;
        enum Symbol { Home, Heroes, Arsenal, Pack, Map, Coin, Gate, Music, Medkit, Grenade, Drone, Armor, Chevron, Settings }
        Vector2? focusPosition;
        UnityEngine.UI.Button previousControl;
        readonly Texture2D[] heroCovers = new Texture2D[2];
        readonly Texture2D[] chapterSkies = new Texture2D[3];
        readonly Texture2D[] arsenalPortraits = new Texture2D[4];
        readonly Texture2D[] itemArts = new Texture2D[4];
        readonly UnityEngine.UI.Button[] itemButtons = new UnityEngine.UI.Button[3];
        static readonly string[] WeaponNames = { "ПИСТОЛЕТ", "АВТОМАТ", "ДРОБОВИК", "ПУЛЕМЁТ" };
        Sprite primarySprite, secondarySprite, mutedSprite, panelSprite;
        ZSRState lastState = (ZSRState)(-1);
        int lastCoins = -1, lastLevel = -1, lastHero = -1, lastWeapon = -1;
        float lastHeight, lastWidth;
        UnityEngine.Rect lastSafeArea;
        bool refresh;
        int wallpaper = -1;
        CanvasGroup pageGroup;
        WeaponType inspectedWeapon;
        int levelPage;
        Vector2 pageRest;
        float pageTime;
        const float PageDuration = .24f;
        readonly Text[] hudBonuses = new Text[5];
        readonly RectTransform[] bonusPlates = new RectTransform[5];
        readonly int[] bonusSeconds = new int[5];
        readonly Meter[] bonusMeters = new Meter[5];
        readonly float[] bonusDurations = new float[5];
        UnityEngine.UI.Button firstButton;
        const float H = 844f;
        UnityEngine.UI.Image damageLeft, damageRight;
        Text hudAmmo, hudCoins, hudHealth, hudMessage;
        RectTransform bossBackdrop, noticeBackdrop;
        UnityEngine.UI.Image noticeAccent, healthInk;
        int healthBand;
        Meter hpFill, hpTrail, progressFill, bossFill, reloadFill, paceFill;
        float shownHealth = 1f, progressSteps;
        Text hudPace;
        bool? shownBoss;
        Text bossCaption;
        string bossTitle;
        int shownBossKind;
        Meter strikeTimer;
        (bool aimed, int direction)? shownStrike;
        (ZSRNoticePriority priority, bool acid, bool boss, bool toxic)? shownAlert;
        (float intensity, float side, bool acid)? shownFlash;
        static readonly string SurgeLabel = "↑ РЫВОК +" + Mathf.RoundToInt(100f * (ZSRRunPace.SurgeScale - 1f)) + "%";
        ZSRPace lastPace;
        int lastPaceSeconds;
        int lastEarned, lastHealth;
        (int ammo, int magazine, bool reloading)? shownAmmo;

        bool settingsOpen, choosingLanguage, refreshRegion;
        string lastAlertSource;

        void OnApplicationFocus(bool focused)
        {
            // Keep an active run in one language, including pooled signs.
            if (focused && root!=null && ZSRLocale.Automatic) refreshRegion=true;
        }

        void Awake()
        {
            ZSRLocale.Refresh();
            artMax = Resources.Load<Texture2D>("UI/hero_max") ?? Resources.Load<Texture2D>("Artwork/max");
            artEva = Resources.Load<Texture2D>("UI/hero_eva") ?? Resources.Load<Texture2D>("Artwork/eva");
            survivorsArt = Resources.Load<Texture2D>("UI/survivors_cover");
            itemArts[0] = Resources.Load<Texture2D>("UI/kit_medkit");
            itemArts[1] = Resources.Load<Texture2D>("UI/kit_grenade");
            itemArts[2] = Resources.Load<Texture2D>("UI/kit_drone");
            itemArts[3] = Resources.Load<Texture2D>("UI/kit_armor");
            string[] weaponFiles = { "pistol", "rifle", "shotgun", "minigun" };
            for (int i=0; i<weaponFiles.Length; i++)
            {
                // Studio portraits share one camera/material treatment and retain their
                // complete silhouette. Keep the four accepted illustrations as fallback.
                arsenalPortraits[i] = Resources.Load<Texture2D>("UI/Arsenal/" + weaponFiles[i]) ?? Resources.Load<Texture2D>("Artwork/Weapons/" + weaponFiles[i]);
            }
            if (arsenalPortraits[(int)WeaponType.Rifle] == null) artRifle = Resources.Load<Texture2D>("Artwork/rifle");
            sectionWallpaper = Resources.Load<Texture2D>("UI/section_wallpaper");
            symbolAtlas = Resources.Load<Texture2D>("UI/menu_symbols");
            titleArt = Resources.Load<Texture2D>("UI/SurvivalTitle");
            sectionPlate = Resources.Load<Texture2D>("UI/SurvivalPlate");
            primarySprite = MakeSlicedSprite("UI/btn_primary");
            secondarySprite = MakeSlicedSprite("UI/btn_secondary");
            mutedSprite = MakeSlicedSprite("UI/btn_muted");
            panelSprite = MakeSlicedSprite("UI/panel");
            buttonFont = Resources.Load<Font>("UI/ZSRButtonFont");
            font = Resources.Load<Font>("UI/ZSRMenuFont");
            if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Roboto", "Noto Sans", "DejaVu Sans" }, 24);
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var eventSystem = FindFirstObjectByType<EventSystem>();
            if (eventSystem == null)
            {
                var go = new GameObject("Mobile UI EventSystem");
                go.AddComponent<EventSystem>();
                go.AddComponent<InputSystemUIInputModule>();
            }
            else if (eventSystem.GetComponent<InputSystemUIInputModule>() == null)
            {
                var old = eventSystem.GetComponent<StandaloneInputModule>();
                if (old != null) old.enabled = false;
                eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
            }

            var r = new GameObject("ZSR Premium UI - Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            r.transform.SetParent(transform, false);
            canvas = r.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = r.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(390, 844);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            root = r.GetComponent<RectTransform>();
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero; root.offsetMax = Vector2.zero;
        }

        static Sprite MakeSlicedSprite(string resourcePath)
        {
            Texture2D tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null) return null;
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, tex.width, tex.height),
                new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(20f, 20f, 20f, 20f));
        }

        void Start() { Draw(); }
        void Update()
        {
            var g = ZSRGame.Instance; if (g == null || root == null) return;
            if(g.Ads.Busy)return;
            if(g.GiftOpen && Keyboard.current?.escapeKey.wasPressedThisFrame==true)
            { g.GiftOpen=false;Invalidate();return; }
            if(g.GiftOpen && giftDayShown!=Expedition.Day)Invalidate();
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if(demoPage!=0){demoPage=0;Invalidate();return;}
                if (handbook) { handbook=false; Invalidate(); }
                else if (showControls) { showControls=false; Invalidate(); }
                else if (choosingLanguage) { choosingLanguage=false; Invalidate(); }
                else if (settingsOpen) { settingsOpen=false; Invalidate(); }
                else if (g.State == ZSRState.Modes && selectedMode != Route.Campaign)
                {
                    selectedMode = Route.Campaign;
                    Invalidate();
                }
                else if (g.State == ZSRState.Journal) { CloseJournal(g); Invalidate(); }
                else if (g.State == ZSRState.Base && baseTab == 9) { baseTab = 0; Invalidate(); }
                else if (g.State == ZSRState.Briefing || (!IsBattle(g.State) && g.State != ZSRState.Menu)) g.GoMenu();
            }
        }

        void LateUpdate()
        {
            var g = ZSRGame.Instance; if (g == null || root == null) return;
            if (refreshRegion && !IsBattle(g.State))
            {
                refreshRegion=false;
                if (ZSRLocale.Automatic && ZSRLocale.Refresh()) Invalidate();
            }
            if ((g.State == ZSRState.Modes || (g.State == ZSRState.Journal && journalSection == JournalSection.Tasks))
                && displayedDay != Expedition.Day) Invalidate();
            var viewport = root.rect;
            if (refresh || lastState != g.State || (g.State != ZSRState.Playing && lastCoins != g.Coins) || lastLevel != g.Level || lastHero != g.SelectedHero || lastWeapon != (int)g.Weapon || Mathf.Abs(viewport.height - lastHeight) > 1.5f || Mathf.Abs(viewport.width - lastWidth) > 1.5f || Screen.safeArea != lastSafeArea)
                Draw(); // DrawHUD already paints the first state of a rebuilt view.
            else if (g.State == ZSRState.Playing || g.State == ZSRState.Paused) UpdateHUD(g);
            AnimatePage(Time.unscaledDeltaTime);
#if UNITY_EDITOR
            if (ReviewFrame != null && pageTime >= PageDuration && lastState == g.State && !refresh)
            {
                var page = ReviewPage(g);
                ReviewFrame(g, page.section, page.detail);
            }
#endif
        }
#if UNITY_EDITOR
        // Kept out of player builds. The editor recorder only observes screens
        // already visited by the player and never changes the run or the save.
        public static event Action<ZSRGame,int,int> ReviewFrame;
        (int section, int detail) ReviewPage(ZSRGame g) => g.State switch
        {
            ZSRState.Modes => ((int)selectedMode, 0),
            ZSRState.Base => (baseTab, baseTab == ConversationTab
                ? (talkingToMedic ? 1 : -1) * (memoryIndex + 1) : 0),
            ZSRState.Journal => ((int)journalSection, journalSection == JournalSection.Bestiary ? specimen :
                journalSection == JournalSection.Chronicle ? bookPage : journalSection == JournalSection.Gates && basicGates ? 1 : 0),
            ZSRState.Briefing => (g.DialogueIndex, 0),
            ZSRState.Arsenal => ((int)inspectedWeapon, 0),
            ZSRState.Levels => (levelPage, 0),
            ZSRState.Playing => ((int)g.Run.route, g.BossAlive ? 11 :
                g.Run.eventKind >= 0 && g.Run.eventTime <= 1.65f ? g.Run.eventKind + 1 : 0),
            _ => (0, 0)
        };
#endif
        void Invalidate() { refresh = true; }

        RectTransform Rect(string n, Transform p, float x, float y, float w, float h)
        {
            var go = new GameObject(n, typeof(RectTransform));
            go.transform.SetParent(p, false);
            var t = go.GetComponent<RectTransform>();
            t.anchorMin = t.anchorMax = new Vector2(0, 1);
            t.pivot = new Vector2(0, 1);
            t.anchoredPosition = new Vector2(x, -y);
            t.sizeDelta = new Vector2(w, h);
            return t;
        }

        RectTransform RectStretch(string n, Transform p)
        {
            var go = new GameObject(n, typeof(RectTransform));
            go.transform.SetParent(p, false);
            var t = go.GetComponent<RectTransform>();
            t.anchorMin = Vector2.zero;
            t.anchorMax = Vector2.one;
            t.offsetMin = Vector2.zero;
            t.offsetMax = Vector2.zero;
            return t;
        }

        RectTransform Block(string n, float x, float y, float w, float h, Color color, Transform p = null)
        {
            var t = Rect(n, p == null ? content : p, x, y, w, h);
            var image = t.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = color; image.raycastTarget = false;
            if (panelSprite != null &&
                (n.Contains("card") || n.Contains("slot") || n.Contains("panel") || n.Contains("resources") || n.Contains("weapon showcase") || n.Contains("soft shadow")))
            {
                image.sprite = panelSprite;
                image.type = UnityEngine.UI.Image.Type.Sliced;
            }
            return t;
        }

        RectTransform BlockStretch(string n, Color color, Transform p)
        {
            var t = RectStretch(n, p);
            var image = t.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = color; image.raycastTarget = false;
            return t;
        }

        void Accent(float x, float y, float w, Color c) { Block("accent", x, y, w, 3, c); }

        Text Label(string s, float x, float y, float w, float h, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter, bool bold = true, Transform parent = null)
        {
            var t = Rect("TEXT: " + s, parent == null ? content : parent, x, y, w, h);
            var label = t.gameObject.AddComponent<Text>();
            label.font = font;
            label.text = ZSRLocale.Text(s);
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.color = color;
            label.alignment = align;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            if (ZSRLocale.Code!="ru" && size>10)
            {
                label.resizeTextMinSize = Mathf.Max(9, size * 7 / 10);
                label.resizeTextMaxSize = size;
                label.resizeTextForBestFit = true;
            }
            label.raycastTarget = false;
            return label;
        }

        void Image(Texture2D tex, float x, float y, float w, float h, bool crop = true, Transform parent = null, float alpha = 1f)
        {
            if (tex == null) return;
            if (!crop)
            {
                float aspect = tex.width / (float)tex.height;
                if (aspect > w/h)
                {
                    float fitted = w/aspect;
                    y += (h-fitted)*.5f;
                    h = fitted;
                }
                else
                {
                    float fitted = h*aspect;
                    x += (w-fitted)*.5f;
                    w = fitted;
                }
            }
            var rt = Rect("painted game art", parent == null ? content : parent, x, y, w, h);
            var im = rt.gameObject.AddComponent<RawImage>();
            im.texture = tex; im.raycastTarget = false; im.color = new Color(1, 1, 1, alpha);
            if (crop)
            {
                float dst = w / h, src = tex.width / (float)tex.height;
                if (src > dst) { float u = dst / src; im.uvRect = new UnityEngine.Rect((1 - u) * .5f, 0, u, 1); }
                else { float v = src / dst; im.uvRect = new UnityEngine.Rect(0, (1 - v) * .5f, 1, v); }
            }
        }

        void StretchImage(Texture2D tex, Transform parent, float alpha, bool crop = true)
        {
            if (tex == null) return;
            var rt = RectStretch("background art", parent);
            var im = rt.gameObject.AddComponent<RawImage>();
            im.texture = tex; im.raycastTarget = false; im.color = new Color(1, 1, 1, alpha);
            if (crop)
            {
                float dst = Mathf.Max(1f, root.rect.width) / Mathf.Max(1f, root.rect.height);
                float src = tex.width / (float)tex.height;
                if (src > dst)
                {
                    float u = dst / src;
                    im.uvRect = new Rect((1 - u) * .5f, 0, u, 1);
                }
                else
                {
                    float v = src / dst;
                    im.uvRect = new Rect(0, (1 - v) * .5f, 1, v);
                }
            }
        }

        void Icon(Symbol symbol, float x, float y, float size, Color color, Transform parent = null)
        {
            if (symbolAtlas == null) return;
            var rt = Rect(symbol.ToString(), parent ?? content, x, y, size, size);
            var image = rt.gameObject.AddComponent<RawImage>();
            image.texture = symbolAtlas;
            image.color = color;
            image.raycastTarget = false;
            int cell = (int)symbol;
            image.uvRect = new UnityEngine.Rect((cell % 4) * .25f, (3 - cell / 4) * .25f, .25f, .25f);
        }

        Text ButtonCaption(string text, float x, float y, float w, float h, int size, Color color,
            TextAnchor align, Transform parent)
        {
            var caption = Label(text, x, y, w, h, size, color, align, buttonFont == null, parent);
            if (buttonFont != null) caption.font = buttonFont;
            return caption;
        }

        UnityEngine.UI.Button Button(string txt, float x, float y, float w, float h, Color accent,
            Action callback, int textSize = 16, bool enabled = true, bool redraw = true, Color? skinTint = null)
        {
            var button = ButtonSurface(txt, x, y, w, h, accent, callback, enabled, redraw, skinTint);
            ButtonCaption(txt, 5, 3, w - 10, h - 8, textSize, enabled ? Color.white : TextMuted,
                TextAnchor.MiddleCenter, button.transform);
            return button;
        }

        UnityEngine.UI.Button ButtonSurface(string txt, float x, float y, float w, float h, Color accent,
            Action callback, bool enabled = true, bool redraw = true, Color? skinTint = null)
        {
            var t = Rect("BUTTON: " + txt, content, x, y, w, h);
            var img = t.gameObject.AddComponent<UnityEngine.UI.Image>();
            bool primary = accent.r > .80f && accent.g < .70f;
            Sprite sprite = primary ? primarySprite : secondarySprite;
            if (skinTint.HasValue && enabled) sprite = panelSprite;
            if (!enabled) sprite = mutedSprite;
            if (sprite != null)
            {
                img.sprite = sprite;
                img.type = UnityEngine.UI.Image.Type.Sliced;
                img.color = enabled && skinTint.HasValue ? skinTint.Value : Color.white;
            }
            else img.color = primary ? new Color(.77f, .28f, .066f) : PanelLight;
            var button = t.gameObject.AddComponent<UnityEngine.UI.Button>();
            // Space and arrows belong to play controls after a pointer tap.
            if (ZSRGame.Instance.State == ZSRState.Playing)
                button.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
            button.targetGraphic = img;
            button.interactable = enabled;
            var colors = button.colors;
            colors.colorMultiplier = 1.1f;
            colors.normalColor = new Color(.91f, .91f, .91f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(.78f, .84f, .90f);
            colors.selectedColor = new Color(.96f, .97f, 1f);
            colors.disabledColor = new Color(.64f, .69f, .74f, .85f);
            colors.fadeDuration = .13f;
            button.colors = colors;
            button.onClick.AddListener(() => {
                var game=ZSRGame.Instance;
                if(game==null || game.Ads.Busy || !button.interactable || !button.gameObject.activeInHierarchy)return;
                callback?.Invoke();
                if(redraw)Invalidate();
            });

            if (enabled && firstButton == null) firstButton = button;
            if (enabled && focusPosition.HasValue &&
                focusPosition.Value.x == x && focusPosition.Value.y == -y) previousControl = button;
            return button;
        }

#if UNITY_EDITOR
        const string TestNotice = "Тестовый режим без сохранения";
#endif

        void TitleBar(string name, ZSRGame g)
        {
            Block("section header", 0, 0, W, 96, new Color(.025f, .040f, .060f, .97f));
            Button("‹", 14, 16, 48, 50, Cyan, g.GoMenu, 30);
            bool testControl = false;
#if UNITY_EDITOR
            testControl = g.State == ZSRState.Levels;
#endif
            Image(sectionPlate, 70, 20, testControl ? 220 : 310, 42, false);
            ButtonCaption(name, 86, 20, testControl ? 132 : 204, 42, 16, Color.white, TextAnchor.MiddleLeft, content);
#if UNITY_EDITOR
            if (g.IsTesting)
                Label(TestNotice, 76, 65, 295, 20, 12, Gold, TextAnchor.MiddleLeft);
#endif
            Block("section divider", 14, 86, 362, 1, new Color(.33f, .45f, .54f, .61f));
        }

        void Navigation(ZSRGame g)
        {
            if (g.State != ZSRState.Items) focusedItem = null;
            if (ShowsApartment(g))
            {
                LoftNavigation(g);
                return;
            }
            const float y = 751f, width = 70f, step = 73f;
            Block("navigation panel", 9, y, 372, 80, new Color(.050f, .076f, .107f, .99f));
            NavButton("Главная", Symbol.Home, ZSRState.Menu, g.GoMenu);
            NavButton("Герои", Symbol.Heroes, ZSRState.Heroes, g.GoHeroes);
            NavButton("Арсенал", Symbol.Arsenal, ZSRState.Arsenal, g.GoArsenal);
            NavButton("Предметы", Symbol.Pack, ZSRState.Items, g.GoItems);
            NavButton("Уровни", Symbol.Map, ZSRState.Levels, g.GoLevels);

            void NavButton(string label, Symbol symbol, ZSRState state, Action action)
            {
                float x = 14 + (int)symbol * step;
                bool selected = g.State == state;
                Color surface = selected ? new Color(.32f,.17f,.075f) : HudGlass;
                var button = ButtonSurface(label, x, y + 8, width, 64, Cyan, selected ? null : action,
                    redraw: !selected, skinTint: surface);
                Icon(symbol, 20, 4, 30, selected ? Orange : Color.white, button.transform);
                ButtonCaption(label, 1, 34, width - 2, 21, 12, selected ? Gold : Color.white, TextAnchor.MiddleCenter, button.transform);
                if (selected) Block("current tab", 19, 58, 32, 2, Orange, button.transform);
            }
        }

        static bool IsBattle(ZSRState state) => state == ZSRState.Briefing || state == ZSRState.Playing || state == ZSRState.Paused ||
            state == ZSRState.Victory || state == ZSRState.Defeat;

        static void Retire(RectTransform view)
        {
            view.gameObject.SetActive(false);
            Destroy(view.gameObject);
        }

        void AnimatePage(float dt)
        {
            if (pageGroup == null || pageTime >= PageDuration) return;
            pageTime = Mathf.Min(PageDuration, pageTime + dt);
            float t = pageTime / PageDuration;
            float remaining = (1f - t) * (1f - t) * (1f - t);
            pageGroup.alpha = 1f - remaining;
            pageGroup.blocksRaycasts = t >= .56f;
            pageGroup.interactable = pageGroup.blocksRaycasts;
            content.anchoredPosition = pageRest + Vector2.down * (remaining * 15f);
        }

        void Draw()
        {
            var g = ZSRGame.Instance;
            if (g == null || root == null || root.rect.width < 1f || root.rect.height < 1f) return;
            bool inBattle = IsBattle(g.State);
            if (g.State!=lastState) { settingsOpen=false; choosingLanguage=false; showControls=false; handbook=false; }
            if (g.State != ZSRState.Modes) selectedMode = Route.Campaign;
            bool motionEnabled = !inBattle && lastState != g.State;
            if (g.State == ZSRState.Arsenal && lastState != ZSRState.Arsenal &&
                !(lastState==ZSRState.Base && workshopFromArsenal && baseTab==3)) inspectedWeapon = g.Weapon;
            if (g.State == ZSRState.Levels && lastState != ZSRState.Levels)
                levelPage = (g.Level - 1) / ZSRLevelPlan.SectorSize;
            bool viewportChanged = Mathf.Abs(root.rect.width - lastWidth) > 1.5f ||
                                   Mathf.Abs(root.rect.height - lastHeight) > 1.5f;
            focusPosition = null;
            previousControl = null;
            if (!inBattle && lastState == g.State && EventSystem.current != null)
            {
                var selected = EventSystem.current.currentSelectedGameObject;
                if (selected != null && selected.transform.parent == content)
                    focusPosition = ((RectTransform)selected.transform).anchoredPosition;
            }
            lastSafeArea = Screen.safeArea;
            lastHeight = root.rect.height; lastWidth = root.rect.width; lastState = g.State;
            lastCoins = g.Coins; lastLevel = g.Level; lastHero = g.SelectedHero; lastWeapon = (int)g.Weapon;
            refresh = false;
            // Preserve the live apartment, animation graph and camera while switching
            // between the floor plan and room details. Both use the same viewport.
            if (apartmentView!=null && ShowsApartment(g) && apartmentCleared==g.ClearedLevel
                && apartmentHero==g.SelectedHero && apartmentQuality==g.Read("quality"))
                apartmentView.SetParent(root,false);
            else apartmentView=null;
            if (content != null) Retire(content);
            int nextWallpaper = inBattle ? -1 : ShowsApartment(g) ? 4 : g.State == ZSRState.Menu ? g.Chapter : 3;
            if (wallpaper != nextWallpaper || (nextWallpaper >= 0 && viewportChanged))
            {
                if (background != null) { Retire(background); background = null; }
                wallpaper = nextWallpaper;
                if (wallpaper >= 0)
                {
                    background = RectStretch("Menu background", root);
                    BuildAdaptiveBackground(g);
                }
            }
            float unitsX = root.rect.width / Mathf.Max(1, Screen.width);
            float unitsY = root.rect.height / Mathf.Max(1, Screen.height);
            float safeWidth = lastSafeArea.width * unitsX;
            float safeHeight = lastSafeArea.height * unitsY;
            float reserved=0;
            if(g.AdsOnline && !choosingLanguage && !handbook && (g.State==ZSRState.Levels || g.State==ZSRState.Journal))
            {
                int space=(int)(lastSafeArea.height*.105f);
                reserved=space*unitsY;
                safeHeight-=reserved;
                g.ReserveBanner((int)lastSafeArea.width,(int)(Screen.height-lastSafeArea.yMax),space-8);
            }
            else g.ReserveBanner(0,0,0);

            float contentScale = Mathf.Min(1f, Mathf.Min(safeWidth / W, safeHeight / H));
            content = Rect("Current screen", root,
                lastSafeArea.xMin * unitsX + (safeWidth - W * contentScale) * .5f,
                (Screen.height - lastSafeArea.yMax) * unitsY + reserved + (safeHeight - H * contentScale) * .5f,
                W, H);
            content.localScale = Vector3.one * contentScale;
            pageRest = content.anchoredPosition;
            pageGroup = content.gameObject.AddComponent<CanvasGroup>();
            pageTime = motionEnabled ? 0f : PageDuration;
            firstButton = null;
            AnimatePage(0f);

            hudAmmo = hudCoins = hudHealth = hudMessage = null;
            hpFill = hpTrail = progressFill = bossFill = reloadFill = paceFill = default;
            bossCaption = null;
            strikeTimer = default;
            shownStrike = null;
            bossBackdrop = noticeBackdrop = null; noticeAccent = healthInk = null;
            if (g.State == ZSRState.Briefing)
            {
                if (showControls) ControlsLesson(g);
                else Dialogue(g);
                return;
            }
            if (inBattle)
            {
                // A half-physical-pixel step on the slow mission bar. Larger displays
                // and changes of safe area automatically get a new resolution.
                progressSteps = Mathf.Max(1, Mathf.RoundToInt(2f * ProgressWidth * contentScale / unitsX));
                // Keep new drags off the entire action bar, including on tall
                // phones where the reference canvas is centred in the safe area.
                g.HudTouchFloor = lastSafeArea.y + ((safeHeight - H * contentScale) * .5f +
                    FieldControlsHeight * contentScale) / unitsY;
                DrawHUD(g);
                firstButton = null;
                if(g.RescuePending) { RescueScreen(g);return; }
                if (g.State == ZSRState.Paused) PauseScreen(g);
                if (g.State == ZSRState.Victory || g.State == ZSRState.Defeat) ResultScreen(g, g.State == ZSRState.Victory);
                if (firstButton != null && EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(firstButton.gameObject);
                return;
            }
            if(g.GiftOpen && g.State==ZSRState.Menu){ GiftScreen(g);return; }
            if(g.State!=ZSRState.Menu)demoPage=0;
            if(demoPage!=0){DemoScreen();return;}
            if (handbook) { ControlsLesson(g); return; }
            if (settingsOpen)
            {
                if (choosingLanguage) LanguagePanel();
                else SettingsPanel(g);
                if (EventSystem.current!=null)
                    EventSystem.current.SetSelectedGameObject((previousControl ?? firstButton).gameObject);
                return;
            }
            switch (g.State)
            {
                case ZSRState.Menu: Menu(g); break;
                case ZSRState.Base: Operations(g); break;
                case ZSRState.Modes: ModeGallery(g); break;
                case ZSRState.Journal: FieldGuide(g); break;
                case ZSRState.Heroes: Heroes(g); break;
                case ZSRState.Arsenal: Arsenal(g); break;
                case ZSRState.Items: Items(g); break;
                case ZSRState.Bonuses: Bonuses(g); break;
                case ZSRState.Levels: Levels(g); break;
            }
            Navigation(g);
            if(g.State==ZSRState.Menu) HomeLesson(g);
            if ((motionEnabled || focusPosition.HasValue) && EventSystem.current != null && firstButton != null)
                EventSystem.current.SetSelectedGameObject((previousControl ?? firstButton).gameObject);
        }

        void BuildAdaptiveBackground(ZSRGame g)
        {
            if (ShowsApartment(g))
            {
                BlockStretch("shelter backdrop", LoftDark, background);
                return;
            }
            bool home = g.State == ZSRState.Menu;
            BlockStretch("Cinematic base", Dark, background);
            StretchImage(home ? ChapterSky(g.Chapter) : sectionWallpaper, background, 1f, true);
            BlockStretch("Art contrast", new Color(.01f, .019f, .034f, home ? .61f : .48f), background);
        }

        Texture2D ChapterSky(int chapter)
        {
            if (chapterSkies[chapter] == null) chapterSkies[chapter] = Resources.Load<Texture2D>(ZSRCampaignStyle.For(chapter).SkyResource);
            return chapterSkies[chapter];
        }

        static string GateDescription(ZSRGame g, BonusKind kind) => kind switch
        {
            BonusKind.DoubleDamage => "Удваивает урон выстрелов",
            BonusKind.RapidFire => "+" + Mathf.RoundToInt((1f / ZSRGame.RapidFireInterval - 1f) * 100f) + "% к темпу стрельбы",
            BonusKind.Shield => "Поглощает весь входящий урон",
            BonusKind.Heal => "До +" + (ZSRGame.GateHealAmount + Expedition.ExtraHealing(g.GateRank)) + " HP. При полном HP — запас или заряд.",
            BonusKind.Magnet => "Притягивает монеты до " + ZSRGame.MagnetRadius.ToString("0.#", Russian) + " м",
            _ => "Вызывает дрон  •  " + ZSRGame.DroneDamage(g.ItemLevel(ItemType.Drone)) + " урона / выстрел"
        };

        static readonly string[] Quality={"Авто","Экономия","Высокое"};

        void SettingsPanel(ZSRGame g)
        {
            HudFrame("Preferences",12,24,366,795,HudRim);
            Button("←",25,38,49,48,Cyan,()=>settingsOpen=false,24);
            HudCaption("НАСТРОЙКИ",80,38,230,48,23,TextAnchor.MiddleCenter,content);
            Icon(Symbol.Settings,323,45,32,Gold);
            Block("Preferences divider",26,98,338,1,HudRim);

            Button(ZSRLocale.Text("Язык")+"  •  "+ZSRLocale.Name,26,112,338,52,Cyan,()=>choosingLanguage=true,16);
            bool muted=g.Read("muteVoice")==1;
            Button(muted?"ГОЛОСА  •  ВЫКЛ.":"ГОЛОСА  •  ВКЛ.",26,173,165,52,Cyan,
                ()=>g.Setting("muteVoice",muted?0:1),13);
            Button(g.MusicLabel,199,173,165,52,Cyan,g.CycleMusic,13);

            Label("Качество графики",26,237,338,30,15,Gold);
            int quality=g.Read("quality");
            for(int i=0;i<Quality.Length;i++)
            {
                int n=i;
                Button(Quality[i],26+115*i,274,108,48,quality==n?Orange:Cyan,
                    ()=>g.Setting("quality",n),13);
            }

            Label("ОБУЧЕНИЕ",26,335,338,29,14,Gold);
            bool hints=LessonsEnabled(g.Lessons);
            Button(hints?"ПРОПУСТИТЬ ОБУЧЕНИЕ":"ВЕРНУТЬ ПОДСКАЗКИ",26,370,338,50,Cyan,
                ()=>g.SaveLessons(hints?-1:0),15);

            Label("ГЕРОИ",26,434,338,29,14,Gold);
            for(int i=0;i<2;i++)
            {
                int n=i;
                bool available=g.Read("hero"+i)>=10;
                int skin=g.Read("skin"+i);
                Button((i==0?"Макс":"Ева")+"   •   "+(!available?"Нужно 10 побед":skin==1?"Полевой":"Стандартный"),
                    26,469+i*54,338,47,Cyan,()=>g.Setting("skin"+n,1-skin),14,available);
            }
            Label("Макс • Ярость, 6 с без перезарядки.\nРывком можно пробить завал.\nЕва • Концентрация, 5 с замедления.\nНавык заряжают убийства и уклонения.\n\nQ — навык   •   1 / 2 / 3 — предметы\nW — рывок   •   S — замедление",25,584,340,143,14,TextMuted);
            Button("В МЕНЮ",26,741,338,58,Orange,()=>settingsOpen=false,18);
        }

        void LanguagePanel()
        {
            HudFrame("Languages",16,139,358,566,HudRim);
            HudCaption("ЯЗЫК",32,156,326,49,22,TextAnchor.MiddleCenter,content);
            Button("Авто",32,220,326,62,
                ZSRLocale.Automatic ? Orange : Cyan,()=>ChooseLanguage(""),16);
            for (int i=0; i<ZSRLocale.Codes.Length; i++)
            {
                string code=ZSRLocale.Codes[i];
                bool active=!ZSRLocale.Automatic && code==ZSRLocale.Code;
                // The language names are always written in their native alphabet.
                Button(ZSRLocale.Names[i],32+167*(i%2),297+84*(i/2),159,72,
                    active ? Orange : Cyan,()=>ChooseLanguage(code),16);
            }
            Label(ZSRLocale.Text("Авто")+"  •  "+ZSRLocale.AutoName,40,552,310,30,16,Gold);
            Button("ЗАКРЫТЬ",32,612,326,65,Cyan,()=>choosingLanguage=false,16);
        }

        void ChooseLanguage(string code)
        {
            ZSRLocale.Select(code);
            choosingLanguage=false;
        }

        void Menu(ZSRGame g)
        {
            var style = ZSRCampaignStyle.For(g.Chapter);
            string heroName = g.SelectedHero == 0 ? "МАКС" : "ЕВА";
            int selected = g.SelectedHero;
            if (survivorsArt == null && heroCovers[selected] == null)
                heroCovers[selected] = Resources.Load<Texture2D>("UI/campaign_cover_" + (selected == 0 ? "max" : "eva"));
            var cover = survivorsArt ?? heroCovers[selected] ?? (selected == 0 ? artMax : artEva);
            Image(cover, 0, 127, W, 352);
            if (titleArt != null) Image(titleArt, 10, 5, 202, 61, false);
            else HudCaption("ZOMBIE SURVIVAL RUN", 10, 9, 200, 46, 17, TextAnchor.MiddleLeft, content);
            Wallet(g.Coins, 210, 14);
            var music = ButtonSurface(g.MusicLabel, 334, 12, 46, 45, Cyan, g.CycleMusic);
            Icon(Symbol.Music, 11, 4, 24, Color.white, music.transform);
            Label(g.MusicLabel.Replace("МУЗЫКА ", ""), 1, 27, 44, 13, 9, TextMuted, parent: music.transform);
#if UNITY_EDITOR
            if (g.IsTesting)
            {
                Block("test session", 5, 230, 380, 28, Dark);
                Label(TestNotice, 5, 230, 380, 28, 13, Gold);
            }
            if(g.Training)Button("ВЕРНУТЬ ПРОФИЛЬ",12,181,173,44,Cyan,()=>{g.ToggleTraining();levelPage=g.Plan.Sector;},13);
#endif
            Button("ПОДАРОК",12,79,100,44,Orange,()=>{g.AdError=false;g.GiftOpen=true;},14);
            if(g.AdsPreview)
                Button("ДЕМО РЕКЛАМЫ",119,79,137,44,Cyan,OpenAdPreview,12);
            var settings = ButtonSurface("НАСТРОЙКИ",326,79,54,44,Cyan,()=>settingsOpen=true);
            Icon(Symbol.Settings,11,5,32,Color.white,settings.transform);
            var heroes = ButtonSurface("СМЕНИТЬ", 17, 418, 120, 45, Cyan, g.GoHeroes);
            Icon(Symbol.Heroes, 13, 10, 25, Color.white, heroes.transform);
            HudCaption(heroName, 47, 5, 68, 34, 15, TextAnchor.MiddleLeft, heroes.transform);
            var gear = ButtonSurface("СНАРЯЖЕНИЕ", 176, 418, 197, 45, Cyan, g.GoArsenal);
            Icon(Symbol.Arsenal, 12, 8, 29, Color.white, gear.transform);
            HudCaption(WeaponNames[(int)g.Weapon], 46, 5, 89, 34, 14, TextAnchor.MiddleLeft, gear.transform);
            Label("РАНГ " + g.WeaponLevel, 135, 6, 51, 32, 11, Gold, TextAnchor.MiddleRight, parent: gear.transform);
            HudFrame("mission", 12, 473, 366, 102, HudRim);
            var bonuses = ButtonSurface("БОНУСЫ", 20, 482, 108, 84, Cyan, g.GoBonuses);
            Image(ChapterSky(g.Chapter), 2, 2, 104, 80, true, bonuses.transform);
            Block("bonus link", 2, 59, 104, 23, Dark, bonuses.transform);
            Icon(Symbol.Gate, 11, 62, 16, Cyan, bonuses.transform);
            ButtonCaption("БОНУСЫ", 29, 59, 68, 22, 11, Color.white, TextAnchor.MiddleCenter, bonuses.transform);
            string district = g.Level <= 15 ? style.Title.ToUpperInvariant() : g.Plan.District.ToUpperInvariant();
            Label(district + (g.IsBossLevel ? "  •  БОСС" : ""), 139, 481, 230, 21, 11, TextMuted, TextAnchor.MiddleLeft);
            // Reserve room for both words of the longer district and mission names.
            string title = g.Level == 1 ? "СИГНАЛ ДЛЯ ДВОИХ" :
                g.IsBossLevel ? Expedition.BossNames[Expedition.StoryBoss(g.Level)].ToUpperInvariant() :
                ZSRChronicle.Title(g.Level).ToUpperInvariant();
            HudCaption(title, 139, 502, 230, 34, ZSRLocale.Text(title).Length >= 16 ? 17 : 19, TextAnchor.MiddleLeft, content);
            Block("campaign track", 140, 539, 224, 2, PanelLight);
            if (g.ClearedLevel > 0) Block("campaign progress", 140, 539, Mathf.Max(2f, 224f * g.ClearedLevel / ZSRGame.MaxLevels), 2, style.Accent);
            Label("Уровень " + g.Level + " / " + ZSRGame.MaxLevels + (g.Level <= g.ClearedLevel ? "  •  Повтор" : ""),
                140, 542, 225, 25, 13, Color.white, TextAnchor.MiddleLeft, false);
            bool continuing = g.ClearedLevel > 0 && g.Level == g.ClearedLevel + 1;
            var step=NextLesson(g);
            string primary=step!=Intro.None ? StepButton(step) : continuing ? "ПРОДОЛЖИТЬ" : "ИГРАТЬ";
            var play = ButtonSurface(primary, 18, 587, 354, 71, Orange,
                () => {
                    if(step!=Intro.None)VisitLesson(g,step);
                    else {if(g.Level==1)Complete(g,Launch);g.StartLevel(g.Level);}
                });
            HudCaption(primary, 7, 4, 340, 60, step==Intro.Choose?22:26, TextAnchor.MiddleCenter, play.transform);
            firstButton = play;
            Button("УБЕЖИЩЕ", 16, 670, 116, 59, Cyan, () => { baseTab = 0; g.EnterBase(); }, 14);
            Button("РЕЖИМЫ", 137, 670, 116, 59, Cyan, g.OpenModes, 14);
            Button("ЖУРНАЛ", 258, 670, 116, 59, Cyan, () => OpenJournal(g, JournalSection.Bestiary), 14);
        }

        void Heroes(ZSRGame g)
        {
            TitleBar("ПЕРСОНАЖИ", g);
            for (int index = 0; index < 2; index++)
            {
                int chosen = index;
                bool active = g.SelectedHero == chosen;
                string name = chosen == 0 ? "МАКС" : "ЕВА";
                var portrait = ButtonSurface(name, 15 + index * 184, 110, 176, 337, Cyan, () => { g.SelectHero(chosen); Complete(g,HeroLesson); },
                    skinTint: active ? new Color(.29f,.21f,.14f) : new Color(.10f,.15f,.20f));
                Image(chosen == 0 ? artMax : artEva, 7, 8, 162, 232, true, portrait.transform);
                ButtonCaption(name, 12, 247, 152, 30, 21, Color.white, TextAnchor.MiddleLeft, portrait.transform);
                Label(chosen == 0 ? "Штурмовик" : "Разведчица", 13, 278, 149, 22, 13, TextMuted,
                    TextAnchor.MiddleLeft, false, portrait.transform);
                Label(active ? "✓ В ЗАБЕГЕ" : "ВЫБРАТЬ  ›", 13, 305, 151, 23, 12, active ? Gold : Cyan,
                    TextAnchor.MiddleLeft, true, portrait.transform);
            }

            bool max = g.SelectedHero == 0;
            Block("hero loadout card", 15, 464, 360, 265, Panel);
            ButtonCaption("Параметры бойца", 29, 479, 334, 30, 19, Color.white, TextAnchor.MiddleLeft, content);
            Label("ЗДОРОВЬЕ", 31, 525, 154, 21, 11, TextMuted, TextAnchor.MiddleLeft);
            Label("ТЕМП СТРЕЛЬБЫ", 203, 525, 151, 21, 11, TextMuted, TextAnchor.MiddleLeft);
            // Use the same weapon profile the combat loop reads for the selected survivor.
            float rate = 1f / ZSRWeaponProfile.For(g.Weapon).ShotInterval(g.SelectedHero);
            ButtonCaption(ZSRLevelPlan.HeroHealth(max ? 0 : 1, g.Read("room1")) + " HP", 29, 547, 157, 35, 23, Color.white, TextAnchor.MiddleLeft, content);
            ButtonCaption(rate.ToString("0.#", Russian) + " / с", 201, 547, 150, 35, 23, Color.white, TextAnchor.MiddleLeft, content);
            Block("stat divider", 30, 596, 328, 1, new Color(.22f,.29f,.35f));
            Label(max ? "У Макса на 20 HP больше, чем у Евы." : "Ева делает больше выстрелов в секунду из того же оружия.",
                30, 605, 329, 49, 15, TextMuted, TextAnchor.MiddleLeft, false);
            if(NextLesson(g) is Intro.Choose or Intro.First)
            {
                Button("ПРОПУСТИТЬ",29,662,136,50,Cyan,()=>g.SaveLessons(-1),12);
                firstButton=Button("К УРОВНЮ",174,662,187,50,Orange,()=>VisitLesson(g,Intro.First),15);
            }
            else Button("ОТКРЫТЬ АРСЕНАЛ", 29, 662, 332, 50, Cyan, g.GoArsenal, 13);
        }

        void Wallet(int coins, float x, float y)
        {
            var wallet = HudFrame("wallet", x, y, 117, 42, HudRim);
            Icon(Symbol.Coin, 4, 8, 26, Gold, wallet);
            int size = coins >= 10000000 ? 12 : coins >= 1000000 ? 14 : 16;
            HudCaption(Money(coins), 30, 1, 83, 39, size, TextAnchor.MiddleCenter, wallet);
        }

        void Arsenal(ZSRGame g)
        {
            focusedItem = null;
            Block("section header", 0, 0, W, 78, HudGlass);
            Button("←", 13, 13, 48, 49, Cyan, g.GoMenu, 25);
            HudCaption("АРСЕНАЛ", 75, 6, 175, 40, 25, TextAnchor.MiddleLeft, content);
            Wallet(g.Coins, 260, 16);
            string owner = g.SelectedHero == 0 ? "СНАРЯЖЕНИЕ МАКСА" : "СНАРЯЖЕНИЕ ЕВЫ";
#if UNITY_EDITOR
            if (g.IsTesting) owner = TestNotice;
#endif
            Label(owner, 76, 45, 182, 22, owner.Length > 20 ? 10 : 12, Cyan, TextAnchor.MiddleLeft);
            var weapon = inspectedWeapon;
            var data = ZSRWeaponProfile.For(weapon);
            int level = g.WeaponLevelFor(weapon);
            bool unlocked = g.WeaponLevelUnlocked(weapon);
            bool owned = g.WeaponOwned(weapon);
            bool equipped = unlocked && g.Weapon == weapon;
            bool max = level >= ZSRGame.MaxUpgradeLevel;
            int unlockAt = ZSRLevelPlan.WeaponRankLevel(data.UnlockLevel, level + 1);
            bool rankUnlocked = !max && g.UnlockedLevel >= unlockAt;
            int cost = g.WeaponUpgradeCost(weapon);
            int price = g.WeaponPrice(weapon);
            HudFrame("weapon showcase", 13, 81, 364, 249, HudRim);
            Image(ChapterSky(g.Chapter), 15, 83, 360, 243, true, alpha:.78f);
            Block("showcase header", 15, 83, 360, 40, HudGlass);
            ButtonCaption("///", 23, 85, 29, 34, 21, Orange, TextAnchor.MiddleLeft, content);
            HudCaption(WeaponNames[(int)weapon], 52, 84, 162, 36, 21, TextAnchor.MiddleLeft, content);
            HudCaption("РАНГ " + level + " / " + ZSRGame.MaxUpgradeLevel, 216, 85, 148, 35, 16, TextAnchor.MiddleRight, content);
            string badge = !unlocked ? "ЗАКРЫТО ДО УР. " + data.UnlockLevel : equipped ? "В ЗАБЕГЕ" :
                owned ? "В ИНВЕНТАРЕ" : g.Coins < price ? "НЕ ХВАТАЕТ МОНЕТ" : "ДОСТУПНО К ПОКУПКЕ";
            int mods=g.Modules(weapon);
            if (mods!=0) FittedWeapon(weapon,mods,-1,131);
            else Image(arsenalPortraits[(int)weapon] ?? (weapon == WeaponType.Rifle ? artRifle : null),
                16, 123, 358, 155, false);
            Block("weapon state panel", 15, 277, 360, 51, HudGlass);
            ButtonCaption(badge, 25, 279, 203, 23, 13, Gold, TextAnchor.MiddleLeft, content);
            if (owned && !unlocked)
                Label("РАНГ СОХРАНЁН", 227, 279, 138, 23, 12, TextMuted, TextAnchor.MiddleRight);
            bool canFit=owned && unlocked;
            Label(data.Role, 25, 301, canFit ? 212 : 340, 24, canFit ? 11 : 13, Color.white, TextAnchor.MiddleLeft, false);
            if (canFit)
                Button("МОДУЛИ  " + Expedition.BitCount(mods) + "/8", 241, 280, 129, 45, Cyan,
                    () => { OpenWorkshop(true); g.EnterBase(); }, 13);
            for (int i = 0; i < WeaponNames.Length; i++)
            {
                float x = 13 + i * 93;
                var chosen = (WeaponType)i;
                bool open = g.WeaponLevelUnlocked(chosen);
                bool selected = weapon == chosen;
                var slot = ButtonSurface(WeaponNames[i], x, 341, 85, 85, Cyan, () => inspectedWeapon = chosen,
                    skinTint: selected ? Orange : HudRim);
                float inset = selected ? 3 : 1;
                Block("slot inset panel", inset, inset, 85 - 2*inset, 85 - 2*inset, selected ? PanelLight : HudGlass, slot.transform);
                Image(arsenalPortraits[i], 2, 4, 81, 55, false, slot.transform);
                string availability = !open ? "ОТ УР. " + g.WeaponUnlockLevel(chosen) :
                    g.WeaponOwned(chosen) ? WeaponNames[i] : "● " + Money(g.WeaponPrice(chosen));
                ButtonCaption(availability, 3, 56, 79, 22, 12, selected ? Gold : Color.white, TextAnchor.MiddleCenter, slot.transform);
            }
            float scale=Expedition.DamageScale(g.Read("room0"),mods);
            int StatAt(int rank)=>Mathf.RoundToInt(data.Damage(rank)*scale);
            string damage = StatAt(level).ToString();
            if (unlocked && owned && rankUnlocked && !max) damage += " → " + StatAt(level + 1);
            WeaponStat("УРОН", damage, 13, 438, 116, Gold);
            WeaponStat("МАГАЗИН", Expedition.Magazine(data.Magazine,mods).ToString(), 137, 438, 116, Color.white);
            WeaponStat("ТЕМП", (1f / data.ShotInterval(g.SelectedHero)).ToString("0.#", Russian) + " / с", 261, 438, 116, Color.white);
            Label("Перезарядка  " + (data.Reload * Expedition.ReloadScale(g.SelectedHero,mods)).ToString("0.##", Russian) + " с", 25, 504, 340, 25, 13, Color.white);
            bool canEquip = unlocked && !equipped && (owned || g.Coins >= price);
            string action = !unlocked ? "ОТКРОЕТСЯ НА УРОВНЕ " + data.UnlockLevel :
                owned ? "ВЗЯТЬ В ЗАБЕГ" :
                g.Coins >= price ? "КУПИТЬ И ВЗЯТЬ  ● " + Money(price) : "НЕ ХВАТАЕТ  ● " + Money(price - g.Coins);
            bool twoActions = !equipped && owned && unlocked;
            if (!equipped)
                Button(action, 16, 534, 358, twoActions ? 48 : 63, Orange, () => { g.SelectWeapon(weapon); }, 17, canEquip);
            string upgrade = max ? "МАКСИМАЛЬНЫЙ РАНГ" : !rankUnlocked ? "РАНГ " + (level + 1) + " С УР. " + unlockAt :
                g.Coins >= cost ? "УЛУЧШИТЬ  ● " + Money(cost) : "ДО УЛУЧШЕНИЯ  ● " + Money(cost - g.Coins);
            if (owned && unlocked)
                Button(upgrade, 16, twoActions ? 588 : 534, 358, twoActions ? 48 : 63, twoActions ? Cyan : Orange,
                    () => { g.UpgradeWeapon(weapon); if(g.WeaponLevelFor(weapon)>level) Complete(g,Rank); }, twoActions ? 16 : 19, !max && rankUnlocked && g.Coins >= cost);
            var intro=NextLesson(g);
            if((intro==Intro.Upgrade || intro==Intro.Second) && weapon==g.Weapon && !twoActions)
            {
                HudFrame("Weapon tip",15,608,360,132,Gold);
                Label(intro==Intro.Upgrade ? "Монет хватает на новый ранг. В арсенале сравни урон до и после улучшения." : Prompt(intro),
                    27,613,336,67,15,Color.white,TextAnchor.MiddleLeft);
                Button("ПРОПУСТИТЬ",26,684,139,46,Cyan,()=>g.SaveLessons(-1),12);
                if(intro==Intro.Second)firstButton=Button(StepButton(intro),175,684,187,46,Orange,()=>VisitLesson(g,intro),15);
                else Button("БОНУСЫ",175,684,187,46,Cyan,g.GoBonuses,14);
                return;
            }
            for (int i = 0; i < itemArts.Length; i++)
            {
                var item = (ItemType)i;
                string name = item == ItemType.Medkit ? "АПТЕЧКА" : item == ItemType.Grenade ? "ГРАНАТА" :
                    item == ItemType.Drone ? "ДРОН" : "БРОНЯ";
                int height = twoActions ? 92 : 119;
                var tile = ButtonSurface("МОДУЛЬ " + name, 13 + 93*i, 738 - height, 85, height, Cyan,
                    () => { focusedItem = item; g.GoItems(); }, skinTint: HudRim);
                Block("kit panel", 1, 1, 83, height - 2, HudGlass, tile.transform);
                if (itemArts[i] != null) Image(itemArts[i], 2, 0, 81, height - 22, false, tile.transform);
                else Icon((Symbol)((int)Symbol.Medkit + i), 24, 12, 37, Gold, tile.transform);
                ButtonCaption(name, 2, height - 27, 81, 22, 12, Color.white, TextAnchor.MiddleCenter, tile.transform);
            }
        }

        ItemType? focusedItem;

        void WeaponStat(string name, string value, float x, float y, float width, Color accent)
        {
            HudFrame("weapon stat", x, y, width, 65, HudRim);
            HudCaption(name, x, y + 2, width, 23, 14, TextAnchor.MiddleCenter, content);
            Block("divider", x+9, y+26, width-18, 1, HudRim);
            ButtonCaption(value, x, y+27, width, 34, value.Length > 7 ? 19 : 22, accent, TextAnchor.MiddleCenter, content);
        }

        static readonly BonusKind[] TimedBonuses =
        {
            BonusKind.DoubleDamage, BonusKind.RapidFire, BonusKind.Shield, BonusKind.Magnet, BonusKind.Turret
        };

        void Bonuses(ZSRGame g)
        {
            TitleBar("БОНУСЫ В ЗАБЕГЕ", g);
            int rank = g.GateRank;
            bool max = rank == Expedition.GateMax;
            int price = max ? 0 : Expedition.GateCost(rank);
            int unlock = max ? 0 : Expedition.NextGateLevel(rank);
            bool ready = !max && g.UnlockedLevel >= unlock;
            HudFrame("gate research", 14, 96, 362, 78, HudRim);
            HudCaption("ВОРОТА   " + rank + " / " + Expedition.GateMax, 26, 102, 188, 26, 16, TextAnchor.MiddleLeft, content);
            Label(max ? "Все улучшения открыты" : "Шаг   +0,25 с   •   +2 HP", 26, 128, 185, 21, 12, Cyan, TextAnchor.MiddleLeft);
            Label("Баланс   " + Money(g.Coins), 26, 148, 185, 19, 11, Gold, TextAnchor.MiddleLeft);
            string quote = max ? "МАКСИМУМ" : !ready ? "С УРОВНЯ " + unlock :
                g.Coins < price ? "ЕЩЁ  ● " + Money(price - g.Coins) : "УЛУЧШИТЬ  ● " + Money(price);
            Button(quote, 204, 110, 161, 50, Orange, g.UpgradeGates, 13, ready && g.Coins >= price);
            for (int i = 0; i < 6; i++)
            {
                var kind = (BonusKind)i;
                var art = ZSRVeilGateView.Appearance(kind);
                float y = 182 + i * 80;
                Block("bonus card", 15, y, 360, 76, Color.Lerp(Panel, art.tint, .12f));
                Block("bonus mark background", 25, y + 8, 80, 60, Color.Lerp(Panel, art.tint, .20f));
                Accent(25, y + 8, 80, art.tint);
                Label(art.label, 27, y + 12, 76, 50, ZSRLocale.Text(art.label).Length > 3 ? 11 : 25, art.tint);
                Label(kind == BonusKind.Heal ? "Лечение" : art.title, 118, y + 8, 195, 25, 16, Color.white, TextAnchor.MiddleLeft);
                string detail = GateDescription(g, kind);
                Label(detail, 118, y + 35, 242, 38, 13, Color.white, TextAnchor.MiddleLeft, false);
                Label(kind == BonusKind.Heal ? "" : g.BonusDuration(kind).ToString("0.##", Russian) + " с",
                    313, y + 8, 52, 24, 12, art.tint);
            }
            Label("Разные ворота за 11,5 с дают +25 монет и +12 заряда.\nВыбери усиление на 4 с во вторых воротах.", 17, 668, 356, 30, 12, TextMuted, TextAnchor.MiddleCenter, false);
            Button("ЕЩЁ 10 ВИДОВ ВОРОТ",20,700,350,45,Cyan,() => OpenJournal(g, JournalSection.Gates),14);
        }

        void Items(ZSRGame g)
        {
            TitleBar("ПРЕДМЕТЫ И МОДУЛИ", g);
            Label("УЛУЧШЕНИЯ НА ВСЮ КАМПАНИЮ", 17, 103, 225, 24, 11, Cyan, TextAnchor.MiddleLeft);
            Label("● " + g.Coins.ToString("N0", Russian), 244, 103, 128, 24, 14, Gold);
            string[] names = { "АПТЕЧКА", "ГРАНАТА", "ДРОН", "БРОНЕМОДУЛЬ" };
            Color[] accents = { Green, Orange, Cyan, new Color(.78f, .64f, 1f) };
            for (int i = 0; i < names.Length; i++)
            {
                float x = 16 + i % 2 * 185;
                float y = 135 + i / 2 * 275;
                var item = (ItemType)i;
                int level = g.ItemLevel(item);
                int max = ZSRGame.MaximumItemRank(item);
                int next = Mathf.Min(max, level + 1);
                int cost = g.ItemUpgradeCost(item);
                bool rankUnlocked = level < g.ItemUpgradeCap(item);
                Color tint = accents[i];
                Block("item card", x, y, 173, 258, Color.Lerp(Panel, tint, .13f));
                if (item == focusedItem) Block("selected item", x, y, 173, 258, new Color(1f,.63f,.12f,.19f));
                Accent(x, y, 173, item == focusedItem ? Gold : tint);
                Block("item mark", x + 13, y + 13, 147, 42, Color.Lerp(Panel, tint, .25f));
                if (i<itemArts.Length && itemArts[i]!=null)
                    Image(itemArts[i],x+47,y-2,80,66,false);
                else Icon((Symbol)((int)Symbol.Medkit + i), x + 68, y + 15, 37, tint);
                Label(names[i], x + 6, y + 63, 161, 24, 15, Color.white);
                Label("РАНГ " + level + " / " + max, x + 7, y + 88, 159, 22, 12, tint);
                Label(ItemStats(item, level, next, Expedition.KitBonus(g.ClearedLevel)), x + 8, y + 115, 157, 61, 13, Color.white,
                    TextAnchor.UpperCenter, false);
                if (item != ItemType.Armor)
                    Label("На старте: " + StatChange(ZSRGame.ItemStartCount(item, level), ZSRGame.ItemStartCount(item, next)),
                        x + 8, y + 178, 157, 23, 12, TextMuted);
                string upgrade = level == next ? "МАКСИМУМ" : !rankUnlocked ? RankUnlock(next, item == ItemType.Medkit) :
                    g.Coins >= cost ? "УЛУЧШИТЬ  ● " + Money(cost) : "ЕЩЁ  ● " + Money(cost - g.Coins);
                Button(upgrade, x + 8, y + 205, 157, 44, tint, () => g.UpgradeItem(item), 11,
                    level < next && rankUnlocked && g.Coins >= cost);
            }
        }

        static string StatChange(float current, float next) =>
            current.ToString("0.#", Russian) + (current == next ? "" : " → " + next.ToString("0.#", Russian));

        static string ItemStats(ItemType item, int level, int next, int kit) => item switch
        {
            ItemType.Medkit => "+" + StatChange(ZSRGame.MedkitHealth(level)+kit, ZSRGame.MedkitHealth(next)+kit) + " HP" + (kit>0 ? "\nЛида  +10 учтено" : ""),
            ItemType.Grenade => "Урон " + StatChange(ZSRGame.GrenadeDamage(level), ZSRGame.GrenadeDamage(next)) +
                "\nРадиус " + StatChange(ZSRGame.GrenadeRadius(level), ZSRGame.GrenadeRadius(next)) + " м",
            ItemType.Drone => StatChange(ZSRGame.DroneDuration(level), ZSRGame.DroneDuration(next)) +
                " с в бою\nУрон " + StatChange(ZSRGame.DroneDamage(level), ZSRGame.DroneDamage(next)),
            _ => "Защита " + StatChange(ZSRGame.ArmorReduction(level) * 100f, ZSRGame.ArmorReduction(next) * 100f) +
                "%\nЩит " + StatChange(ZSRGame.ShieldSeconds(level), ZSRGame.ShieldSeconds(next)) + " с"
        };

        static string Money(int amount) => amount.ToString("N0", Russian);
        static string RankUnlock(int rank, bool medical) => "РАНГ " + rank + " С УР. " + ZSRLevelPlan.UnlockForRank(rank, medical);

        void Levels(ZSRGame g)
        {
            TitleBar("КАМПАНИЯ", g);
#if UNITY_EDITOR
            if(!g.Training)Button(g.IsTesting ? "ВЫЙТИ" : "ТЕСТ", 295, 16, 77, 50, g.IsTesting ? Orange : Cyan, () =>
            {
                g.ToggleTestProgress();
                levelPage = g.Plan.Sector;
            }, 11);
#endif
            const int pageSize = ZSRLevelPlan.SectorSize;
            int lower = levelPage * pageSize + 1, upper = lower + pageSize - 1;
            bool selectedHere = g.Level >= lower && g.Level <= upper;
            int environment = selectedHere ? g.Chapter : new ZSRLevelPlan(lower).Environment;
            var style = ZSRCampaignStyle.For(environment);
            int completed = Mathf.Clamp(g.ClearedLevel - lower + 1, 0, pageSize);
            Block("district card", 14, 105, 362, 69, Color.Lerp(Panel, style.Accent, .18f));
            Image(ChapterSky(environment), 16, 107, 358, 65, alpha: .34f);
            Label(ZSRLevelPlan.SectorName(levelPage), 26, 109, 251, 28, 18, Color.white, TextAnchor.MiddleLeft);
            Label((levelPage + 1) + " / " + ZSRLevelPlan.SectorCount, 278, 109, 83, 28, 13, Color.white, TextAnchor.MiddleRight);
            string range = "Уровни " + lower + "–" + upper;
            Label(range, 26, 136, 176, 23, 13, Color.white, TextAnchor.MiddleLeft, false);
            Label("Пройдено " + completed + " / " + pageSize, 204, 136, 157, 23, 12, TextMuted, TextAnchor.MiddleRight);
            Block("district progress track", 26, 162, 335, 4, Dark);
            if (completed > 0) Block("district progress", 26, 162, 335f * completed / pageSize, 4, Green);

            Button("−100", 15, 182, 60, 44, Cyan, () => levelPage = Mathf.Max(0, levelPage - 4), 13, levelPage > 0);
            Button("‹", 81, 182, 48, 44, Cyan, () => levelPage--, 24, levelPage > 0);
            Button("К ФРОНТУ", 135, 182, 120, 44, Cyan, () =>
            {
                g.SelectLevel(g.UnlockedLevel);
                levelPage = (g.UnlockedLevel - 1) / pageSize;
            }, 13);
            Button("›", 261, 182, 48, 44, Cyan, () => levelPage++, 24, levelPage + 1 < ZSRLevelPlan.SectorCount);
            Button("+100", 315, 182, 60, 44, Cyan, () => levelPage = Mathf.Min(ZSRLevelPlan.SectorCount - 1, levelPage + 4),
                13, levelPage + 1 < ZSRLevelPlan.SectorCount);

            for (int i = 0; i < pageSize; i++)
            {
                int id = lower + i;
                var plan = new ZSRLevelPlan(id);
                float x = 15 + (i % 5) * 73f, y = 243 + (i / 5) * 56f;
                bool available = id <= g.UnlockedLevel;
                Color tint = id == g.Level ? Gold : plan.IsBoss ? Orange : id <= g.ClearedLevel ? Green : style.Accent;
                Button(id.ToString(), x, y, 68, 49, tint, () => g.SelectLevel(id), 18, available,
                    skinTint: Color.Lerp(Dark, tint, id == g.Level ? .53f : .23f));
                if (available && (plan.IsBoss || id <= g.ClearedLevel || id == g.Level))
                    Accent(x + 17, y + 42, 34, tint);
            }

            if (!selectedHere)
            {
                bool locked = lower > g.UnlockedLevel;
                Block("district selection card", 15, 529, 360, 140, Panel);
                Label(locked ? "Район закрыт" : "Выберите уровень", 29, 535, 332, 29, 17,
                    locked ? Gold : Cyan, TextAnchor.MiddleLeft);
                Label(locked ? "Для открытия пройдите уровень " + (lower - 1) + "." :
                    "Нажмите на доступный номер в этом районе.", 29, 566, 332, 28, 13, TextMuted, TextAnchor.MiddleLeft, false);
                Button("К ВЫБРАННОМУ УРОВНЮ  •  " + g.Level, 24, 604, 342, 54, Cyan,
                    () => levelPage = g.Plan.Sector, 14);
                return;
            }

            bool replay = g.Level <= g.ClearedLevel;
            Color missionTint = g.IsBossLevel ? Orange : replay ? Green : Cyan;
            Block("selected level card", 15, 529, 360, 140, Color.Lerp(Panel, missionTint, .08f));
            Block("mission stripe", 24, 540, 3, 49, missionTint);
            Label(g.Level + "  •  " + g.LevelTitle, 36, 535, 329, 29, 15, Color.white, TextAnchor.MiddleLeft);
            string earnings = (replay ? " + 65% добычи" : " + вся добыча") + (g.IsBossLevel ? "  •  БОСС" : "");
            Icon(Symbol.Coin, 34, 568, 24, Gold);
            ButtonCaption(Money(g.Plan.VictoryGrant(!replay)) + earnings, 62, 567, 303, 26, 14, Gold, TextAnchor.MiddleLeft, content);
            Button(replay ? "ПОВТОРИТЬ УРОВЕНЬ " + g.Level : "ИГРАТЬ УРОВЕНЬ " + g.Level, 24, 604, 342, 54, Orange,
                () => g.StartLevel(g.Level), 18);

            Label("Звёзды  " + g.Read("stars"+g.Level) + " / 3    •    " + Expedition.Tasks[Expedition.Task(g.Level)],
                18, 730, 354, 20, 12, Gold);
            int previous = g.ReplayLevel;
            if (previous > 0)
                Button("ЗАРАБОТАТЬ МОНЕТЫ  •  УР. " + previous, 24, 680, 342, 49, Cyan, () => g.StartLevel(previous), 13);
        }

        const float ProgressWidth = 175f, HealthWidth = 289f;
        static readonly Color HudGlass = new Color(.035f, .064f, .121f, .97f);
        static readonly Color HudRim = new Color(.57f, .66f, .79f, .94f);
        float bonusTop;
        Text hudWeapon;

        // Use the same sliced panel at every aspect ratio. The rim stays one
        // design unit wide, regardless of the length of the status field.
        RectTransform HudFrame(string name, float x, float y, float width, float height,
            Color rim, Transform parent = null)
        {
            var edge = Block(name + " panel", x, y, width, height, rim, parent);
            Block("glass panel", 1, 1, width - 2, height - 2, HudGlass, edge);
            return edge;
        }

        Text HudCaption(string text, float x, float y, float width, float height, int size,
            TextAnchor align, Transform parent)
        {
            var label = ButtonCaption(text, x, y, width, height, size, Color.white, align, parent);
            label.fontStyle = FontStyle.BoldAndItalic;
            return label;
        }

        // Track the last fraction in managed memory, without querying the native
        // RectTransform every frame. Fast-changing combat meters retain full precision.
        struct Meter
        {
            readonly RectTransform rect;
            readonly float width, height;
            float shown;

            internal Meter(RectTransform rect, float width, float height)
            {
                this.rect = rect;
                this.width = width;
                this.height = height;
                shown = -1f;
            }

            internal void Set(float fraction)
            {
                if (fraction == shown) return;
                shown = fraction;
                rect.sizeDelta = new Vector2(width * fraction, height);
            }

            internal void Show(bool active) => rect.gameObject.SetActive(active);
        }

        Meter Bar(string name, float x, float y, float width, float height, Color color, Transform parent = null) =>
            new Meter(Block(name, x, y, width, height, color, parent), width, height);

        void DrawHUD(ZSRGame g)
        {
            lastEarned = lastHealth = -1;
            shownAmmo = null;
            shownBoss = null;
            shownAlert = null;
            lastAlertSource = "";
            CreateCoach(g);
            shownFlash = null;
            damageLeft = Block("left damage feedback", 0, 112, 7, 605, Color.clear).GetComponent<UnityEngine.UI.Image>();
            damageRight = Block("right damage feedback", 383, 112, 7, 605, Color.clear).GetComponent<UnityEngine.UI.Image>();
            var pause = ButtonSurface("Ⅱ", 8, 8, 46, 44, Cyan, g.TogglePause, g.IsRunning, false, skinTint: HudRim);
            Block("pause panel", 1, 1, 44, 42, HudGlass, pause.transform);
            Block("pause left", 16, 13, 5, 18, Color.white, pause.transform);
            Block("pause right", 25, 13, 5, 18, Color.white, pause.transform);
            Block("level panel", 60, 8, 199, 44, HudGlass);
            HudCaption(g.Run.Campaign ? "УРОВЕНЬ " + g.Level + " / " + ZSRGame.MaxLevels :
                Expedition.Routes[(int)g.Run.route] + (g.Run.Stages == 0 ? "" : "  " + (g.Run.stage + 1) + "/" + g.Run.Stages),
                69, 8, 183, 25, !g.Run.Campaign ? 13 : g.Level < 100 ? 16 : 15, TextAnchor.MiddleLeft, content);
            Block("progress track panel", 71, 34, ProgressWidth + 2, 10, HudRim);
            Block("run progression bg", 72, 35, ProgressWidth, 8, PanelLight);
            progressFill = Bar("run progression", 72, 35, ProgressWidth, 8, Orange);
            var wallet = HudFrame("run earnings", 265, 10, 117, 40, HudRim);
            Icon(Symbol.Coin, 5, 7, 26, Gold, wallet);
            ButtonCaption("ДОБЫЧА", 32, 1, 78, 15, 10, Gold, TextAnchor.MiddleCenter, wallet);
            hudCoins = HudCaption("", 32, 14, 78, 23, 17, TextAnchor.MiddleCenter, wallet);

            HudFrame("vitality", 8, 57, 374, 28, HudRim);
            hudHealth = HudCaption("", 13, 58, 66, 25, 16, TextAnchor.MiddleCenter, content);
            Block("health bar", 84, 65, HealthWidth, 12, PanelLight);
            hpTrail = Bar("health damage trail", 84, 65, HealthWidth, 12, new Color(.96f,.30f,.16f));
            shownHealth = g.Hero.Health / (float)Mathf.Max(1, g.Hero.MaxHealth);
            var healthBar = Block("health fill", 84, 65, HealthWidth, 12, Green);
            hpFill = new Meter(healthBar, HealthWidth, 12);
            healthInk = healthBar.GetComponent<UnityEngine.UI.Image>();
            healthBand = 0;
            bonusTop = 89f;
#if UNITY_EDITOR
            if (g.IsTesting)
            {
                Label(TestNotice, 92, bonusTop, 207, 18, 11, Gold);
                bonusTop += 20f;
            }
#endif
            float bossTop = bonusTop + 24f;
            for (int i = 0; i < hudBonuses.Length; i++)
            {
                var tint = ZSRVeilGateView.Appearance(TimedBonuses[i]).tint;
                var plate = Block("bonus slot", 9, bonusTop, 71, 21, new Color(.025f,.047f,.075f,.94f));
                bonusPlates[i] = plate;
                Block("bonus stripe", 4, 5, 2, 11, tint, plate);
                hudBonuses[i] = ButtonCaption("", 6, 0, 63, 21, TimedBonuses[i] == BonusKind.Magnet ? 10 : 12,
                    tint, TextAnchor.MiddleCenter, plate);
                bonusSeconds[i] = -1;
                // Ranks cannot change mid-run. Avoid polling PlayerPrefs on HUD refresh.
                bonusDurations[i] = g.BonusDuration(TimedBonuses[i]);
                bonusMeters[i] = Bar("bonus remaining", 2, 19, 67, 2, tint, plate);
            }
            bossBackdrop = Block("boss hp backdrop panel", 32, bossTop, 326, 37, new Color(.075f,.036f,.052f,.93f));
            shownBossKind = g.Run.BossKind(g.Level);
            bossTitle = ZSRLocale.Text("БОСС  •  " + Expedition.BossNames[shownBossKind].ToUpperInvariant());
            bossCaption = ButtonCaption(bossTitle, 7, 0, 312, 21, 13, Gold, TextAnchor.MiddleCenter, bossBackdrop);
            shownStrike = null;
            strikeTimer = Bar("boss strike countdown", 8, 21, 310, 2, Gold, bossBackdrop);
            strikeTimer.Show(false);
            // The boss row is reserved only while the encounter is active.
            Block("boss life track", 8, 25, 310, 7, new Color(.28f,.07f,.09f,.9f), bossBackdrop);
            bossFill = Bar("boss health red", 8, 25, 310, 7, new Color(.97f, .18f, .11f, 1), bossBackdrop);
            noticeBackdrop = Block("notice contrast panel", 62, bossTop, 266, 24, new Color(.025f,.043f,.064f,.88f));
            noticeAccent = Block("notice signal", 4, 5, 3, 14, Gold, noticeBackdrop).GetComponent<UnityEngine.UI.Image>();
            hudMessage = ButtonCaption("", 8, 0, 252, 24, 14, Gold, TextAnchor.MiddleCenter, noticeBackdrop);
            noticeBackdrop.gameObject.SetActive(false);
            lastPaceSeconds = -1;
            float bottom = H - 88;
            Block("pace panel", 8, bottom - 25, 374, 21, new Color(.026f, .048f, .083f, .84f));
            hudPace = ButtonCaption("", 18, bottom - 24, 254, 19, 13, Cyan, TextAnchor.MiddleLeft, content);
            Block("pace track", 287, bottom - 17, 84, 5, PanelLight);
            paceFill = Bar("pace ready", 287, bottom - 17, 84, 5, Cyan);

            var weapon = HudFrame("weapon status", 8, bottom, 144, 80, Gold);
            Image(arsenalPortraits[(int)g.Weapon], 4, 1, 136, 54, false, weapon);
            hudWeapon = HudCaption(WeaponNames[(int)g.Weapon], 7, 52, 69, 22, 11, TextAnchor.MiddleLeft, weapon);
            hudAmmo = HudCaption("", 7, 52, 130, 22, 15, TextAnchor.MiddleRight, weapon);
            reloadFill = Bar("weapon reload progress", 7, 73, 130, 3, Cyan, weapon);
            DrawFieldKit(g,bottom);
            UpdateHUD(g);
        }

        Text Ability(int slot, int tool, string caption, float x, float y, Action action, bool enabled)
        {
            const float width = 72f;
            // One tap target includes the illustration, its badge and its caption.
            var button = ButtonSurface(caption,x,y,width,80,Cyan,action,enabled,false,skinTint:HudGlass);
            itemButtons[slot] = button;
            HudFrame("kit", 1, 3, width-2, 59, HudRim, button.transform);
            var texture = ToolArt(tool);
            if (texture != null)
            {
                // The kit textures use square transparent canvases. Keep the
                // original silhouette and tint the art itself when unavailable.
                float side = tool == (int)ItemType.Medkit ? 65f : 72f;
                var tile = Rect("kit art", button.transform, (width-side)*.5f, 34f-side*.5f, side, side);
                var art = tile.gameObject.AddComponent<RawImage>();
                art.texture = texture;
                art.color = Color.white;
                art.raycastTarget = false;
                button.targetGraphic = art;
            }
            else if (tool < 3) Icon((Symbol)((int)Symbol.Medkit+tool),16,14,40,Color.white,button.transform);
            var badge = HudFrame("stock", width-31, 0, 31, 22, HudRim, button.transform);
            ButtonCaption(caption,1,61,width-2,18,caption.Length>7?10:12,Color.white,TextAnchor.MiddleCenter,button.transform);
            return ButtonCaption("",1,0,29,21,14,Color.white,TextAnchor.MiddleCenter,badge);
        }

        static void SetCounter(Text label, int value, ref int previous, string prefix = "")
        {
            if (value == previous) return;
            previous = value;
            label.text = prefix + value.ToString();
        }

        void UpdateHUD(ZSRGame g)
        {
            if (hudAmmo == null) return;
            if (lastEarned != g.Earned)
            {
                lastEarned = g.Earned;
                hudCoins.text = Money(lastEarned);
            }
            SetCounter(hudHealth, g.Hero.Health, ref lastHealth, "HP ");
            var ammo = (g.Ammo, g.Magazine, g.IsReloading);
            if (shownAmmo != ammo)
            {
                // A shot changes only the number. Reload gets the entire footer.
                if (shownAmmo?.reloading != g.IsReloading)
                {
                    reloadFill.Show(g.IsReloading);
                    hudWeapon.gameObject.SetActive(!g.IsReloading);
                    hudAmmo.fontSize = g.IsReloading ? 14 : 16;
                    hudAmmo.alignment = g.IsReloading ? TextAnchor.MiddleCenter : TextAnchor.MiddleRight;
                }
                bool low = g.Ammo * 5 <= g.Magazine;
                if (shownAmmo == null || shownAmmo.Value.reloading != g.IsReloading ||
                    low != (shownAmmo.Value.ammo * 5 <= shownAmmo.Value.magazine))
                    hudAmmo.color = g.IsReloading ? Cyan : low ? Gold : Color.white;
                shownAmmo = ammo;
                hudAmmo.text = g.IsReloading ? ZSRLocale.Text("ПЕРЕЗАРЯДКА") :
                    g.Run.Limited && g.Ammo == 0 ? ZSRLocale.Text("ПУСТО") : g.Ammo + " / " + g.Magazine;
            }
            if (g.IsReloading) reloadFill.Set(g.ReloadProgress);

            bool boss = g.BossAlive;
            if (shownBoss != boss)
            {
                shownBoss = boss;
                bossBackdrop.gameObject.SetActive(boss);
            }
            if (boss) UpdateBoss(g);
            bool acidThreat = g.AcidThreat;
            UpdateAlert(g, boss, acidThreat);
            UpdatePace(g);

            int active = 0;
            bool reflow = false;
            for (int i = 0; i < hudBonuses.Length; i++)
            {
                float remaining = g.BonusRemaining(TimedBonuses[i]);
                int seconds = Mathf.CeilToInt(remaining);
                int previous = bonusSeconds[i];
                if (previous != seconds)
                {
                    bonusSeconds[i] = seconds;
                    if (previous < 0 || (previous > 0) != (seconds > 0))
                    {
                        bonusPlates[i].gameObject.SetActive(seconds > 0);
                        reflow = true;
                    }
                    if (seconds > 0) hudBonuses[i].text = ZSRLocale.Text(ZSRVeilGateView.Appearance(TimedBonuses[i]).label) + " " + seconds;
                }
                if (seconds <= 0) continue;
                // Whole UI points keep the canvas clean between visible changes.
                float fraction = Mathf.Clamp01(remaining / bonusDurations[i]);
                bonusMeters[i].Set(Mathf.RoundToInt(fraction * 67f) / 67f);
                if (reflow) bonusPlates[i].anchoredPosition = new Vector2(9 + active * 75, -bonusTop);
                active++;
            }
            UpdateFieldKit(g, boss, acidThreat);
            if(coach!=null) UpdateCoach(g,boss || acidThreat);
            progressFill.Set(Mathf.RoundToInt(progressSteps * (g.Run.route==Route.Endless ? (g.Run.distance%1000f)/1000f : g.Progress)) / progressSteps);
            float health = g.Hero.Health / (float)Mathf.Max(1, g.Hero.MaxHealth);
            if (health >= shownHealth) shownHealth = health;
            else if (g.DamageFlash < .43f && g.IsRunning)
                shownHealth = Mathf.MoveTowards(shownHealth, health, Time.unscaledDeltaTime*.9f);
            hpTrail.Set(shownHealth);
            hpFill.Set(health);
            // Keep the health number white and the damage trail orange. Only
            // the continuous health fill changes tone below 40% and 20%.
            int band = health <= .2f ? 2 : health <= .4f ? 1 : 0;
            if (band != healthBand)
            {
                healthBand = band;
                healthInk.color = band == 0 ? Green : band == 1 ? Gold : new Color(1f, .14f, .22f);
            }
        }

        static void SetEnabled(UnityEngine.UI.Button button, bool enabled)
        {
            if (button.interactable != enabled) button.interactable = enabled;
        }

        void UpdateBoss(ZSRGame g)
        {
            bossFill.Set(g.BossHealthFraction);
            int kind = g.Run.BossKind(g.Level);
            if (shownBossKind != kind)
            {
                shownBossKind = kind;
                bossTitle = ZSRLocale.Text("БОСС  •  " + Expedition.BossNames[kind].ToUpperInvariant());
                if (shownStrike == null) bossCaption.text = bossTitle;
            }
            // The strike owns the boss row. Acid and damage notices remain
            // readable below it without changing the duration of this cue.
            if (!g.TryGetBossStrike(out var strike, out float seconds))
            {
                if (shownStrike == null) return;
                shownStrike = null;
                bossCaption.text = bossTitle;
                bossCaption.color = Gold;
                strikeTimer.Show(false);
                return;
            }

            int side = strike.EscapeDirection(g.Hero.PositionX, ZSRGame.RunLaneLimit, shownStrike?.direction ?? 0);
            if (shownStrike == null) strikeTimer.Show(true);
            strikeTimer.Set(Mathf.Clamp01(seconds / strike.Windup));
            if (shownStrike == (strike.Aimed, side)) return;
            shownStrike = (strike.Aimed, side);
            bossCaption.color = side == 0 ? Green : Gold;
            bossCaption.text = ZSRLocale.Text(strike.Aimed
                ? (side == 0 ? "ПРИЦЕЛЬНЫЙ УДАР  •  ВНЕ ЗОНЫ" : side < 0 ? "ПРИЦЕЛЬНЫЙ УДАР  •  ← ВЛЕВО" : "ПРИЦЕЛЬНЫЙ УДАР  •  ВПРАВО →")
                : (side == 0 ? "ШИРОКИЙ УДАР  •  ВНЕ ЗОНЫ" : side < 0 ? "ШИРОКИЙ УДАР  •  ← ВЛЕВО" : "ШИРОКИЙ УДАР  •  ВПРАВО →"));
        }

        void UpdateAlert(ZSRGame g, bool boss, bool toxic)
        {
            string message = toxic ? "ТОКСИН — СМЕНИ ПОЛОСУ" : g.CurrentNotice;
            if (lastAlertSource != message)
            {
                lastAlertSource = message;
                bool wasVisible = !string.IsNullOrEmpty(hudMessage.text);
                bool visible = !string.IsNullOrEmpty(message);
                if (visible != wasVisible) noticeBackdrop.gameObject.SetActive(visible);
                hudMessage.text = ZSRLocale.Text(message);
            }
            bool acid = g.LastDamageKind == ZSRDamageKind.Acid;
            // The flash is shorter than a notice. Keep the actual alert type
            // readable even when a threat overrides a recent hit.
            var priority = toxic ? ZSRNoticePriority.Threat : g.CurrentNoticePriority;
            var alert = (priority, acid, boss, toxic);
            if (shownAlert != alert)
            {
                shownAlert = alert;
                // Allow a full line for evasive instructions in the bold face.
                bool threat = priority == ZSRNoticePriority.Threat;
                noticeBackdrop.anchoredPosition = new Vector2(threat ? 32 : 62, -bonusTop - (boss ? 64f : 24f));
                noticeBackdrop.sizeDelta = new Vector2(threat ? 326 : 266, 24);
                hudMessage.rectTransform.sizeDelta = new Vector2(threat ? 312 : 252, 24);
                Color ink = priority switch
                {
                    ZSRNoticePriority.Damage => acid ? new Color(.84f,1f,.44f) : new Color(1f,.83f,.64f),
                    ZSRNoticePriority.Threat when toxic => new Color(.84f,1f,.44f),
                    ZSRNoticePriority.Threat => new Color(1f,.76f,.62f),
                    _ => Gold
                };
                hudMessage.color = ink;
                noticeAccent.color = toxic ? new Color(.62f,.96f,.12f) : threat ? new Color(1f,.26f,.10f) : ink;
            }
            float intensity = Mathf.Clamp01(g.DamageFlash / .65f);
            var flash = (intensity, g.DamageOffsetX, acid);
            if (shownFlash == flash) return;
            shownFlash = flash;
            Color damageColor = acid ? new Color(.66f, .9f, .17f) : new Color(1f, .21f, .12f);
            damageColor.a = intensity * .85f;
            damageLeft.color = g.DamageOffsetX <= 0f ? damageColor : Color.clear;
            damageRight.color = g.DamageOffsetX >= 0f ? damageColor : Color.clear;
        }

        void UpdatePace(ZSRGame g)
        {
            int rechargeSeconds = g.Pace == ZSRPace.Run ? Mathf.CeilToInt(g.PaceRecharge) : 0;
            if (g.Pace != lastPace || rechargeSeconds != lastPaceSeconds)
            {
                lastPace = g.Pace;
                lastPaceSeconds = rechargeSeconds;
                hudPace.text = ZSRLocale.Text(g.Pace switch
                {
                    ZSRPace.Surge => SurgeLabel,
                    ZSRPace.Walk => "↓ ЛЁГКИЙ БЕГ",
                    _ => rechargeSeconds > 0 ? "МАНЁВР ЧЕРЕЗ " + rechargeSeconds + " С" : "↑ РЫВОК     ↓ ЗАМЕДЛЕНИЕ"
                });
                hudPace.color = g.Pace == ZSRPace.Surge ? Gold : Cyan;
            }
            // Drain while active. Refill only during the remaining cooldown.
            float total = ZSRRunPace.RechargeSeconds;
            float duration = g.Pace == ZSRPace.Walk ? ZSRRunPace.WalkSeconds : ZSRRunPace.SurgeSeconds;
            float remaining = total - duration;
            paceFill.Set(Mathf.Clamp01(g.Pace == ZSRPace.Run ? 1f - g.PaceRecharge / remaining
                : (g.PaceRecharge - remaining) / duration));
        }

        float ModalDark(float height)
        {
            // The scrim covers the whole viewport, while the modal stays inside the safe area.
            float scale = Mathf.Max(.001f, content.localScale.x);
            var scrim = Block("pause scrim", -pageRest.x / scale, pageRest.y / scale,
                root.rect.width / scale, root.rect.height / scale, new Color(.006f, .012f, .018f, .83f));
            scrim.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
            float top = (H - height) * .5f;
            HudFrame("modal", 17, top, 356, height, HudRim);
            Accent(30, top + 5, 68, Orange);
            return top;
        }

        void Dialogue(ZSRGame g)
        {
            BlockStretch("dialogue base", Dark, content);
            // Keep the title clear of the crop on both speaker portraits.
            if (g.Level > 15 && g.DialogueIndex == 1)
            {
                StoryArt(Expedition.Arc(g.Level), 0, 63, W, 372);
                Block("episode caption", 0, 385, W, 47, HudGlass);
                Label(Expedition.Chapters[Expedition.Arc(g.Level)].ToUpperInvariant(), 24, 391, 342, 30, 14, Gold);
            }
            else Image(g.DialogueIndex == 0 ? survivorsArt : artEva ?? survivorsArt, 0, 63, W, 390);
            Image(titleArt, 11, 5, 187, 52, false);
            Block("level tag panel", 206, 18, 169, 35, HudGlass);
            Label("УРОВЕНЬ " + g.Level + " / " + ZSRGame.MaxLevels, 26, 24, 337, 26, 13,
                Color.white, TextAnchor.UpperRight);
            const float top = 432f;
            HudFrame("dialogue", 7, top, 376, 405, HudRim);
            int speaker = g.DialogueIndex;
            string name = speaker == 0 ? "МАКС" : "ЕВА";
            Color tint = speaker == 0 ? Orange : Cyan;
            Image(Resources.Load<Texture2D>("UI/dialogue_face_" + (speaker == 0 ? "max" : "eva")),
                25, top + 56, 72, 72, false);
            ButtonCaption(name, 111, top + 54, 145, 35, 23, tint, TextAnchor.MiddleLeft, content);
            Label("БРАТ И СЕСТРА  •  " + (speaker + 1) + " / 2", 112, top + 91, 226, 23, 11,
                TextMuted, TextAnchor.MiddleLeft);
            Label((g.Briefing.Title ?? "").ToUpperInvariant(), 25, top + 12, 340, 32, 17,
                Color.white, TextAnchor.MiddleCenter);
            Label(g.Briefing.Line(speaker), 27, top + 137, 336, 134, 18,
                Color.white, TextAnchor.UpperLeft, false);
            if(g.Level==990 && speaker==1)
            {
                Button("ПИТАТЬ МАЯК",24,top+274,166,62,Orange,()=>g.Choose(1),13);
                Button("ПИТАТЬ МЕДБЛОК",200,top+274,166,62,Cyan,()=>g.Choose(2),13);
            }
            else Button(speaker == 0 ? "ДАЛЕЕ  ›" :
                g.Level==1 && ActiveLesson(g,Controls) ? "УПРАВЛЕНИЕ" : "НАЧАТЬ ЗАБЕГ", 24, top + 274, 342, 62,
                Orange, ()=> {
                    if (speaker==1 && g.Level==1 && ActiveLesson(g,Controls)) showControls=true;
                    else g.AdvanceDialogue();
                }, 18);
            bool skip = g.Replaying && g.Level != 990 && speaker == 0;
            Button("В МЕНЮ", 24, top + 344, skip ? 164 : 342, 47, Cyan, g.GoMenu, 14);
            if (skip) Button("К ЗАБЕГУ", 202, top + 344, 164, 47, Cyan, g.SkipReplayDialogue, 14);
            if (firstButton != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(firstButton.gameObject);
        }

        void PauseScreen(ZSRGame g)
        {
            float top = ModalDark(360);
            Label("ПАУЗА", 32, top + 24, 326, 57, 30, Color.white);
            Button("ПРОДОЛЖИТЬ", 39, top + 112, 312, 68, Orange, g.TogglePause, 20);
            Button("ЗАНОВО", 39, top + 188, 312, 47, Cyan, g.Retry, 18);
            Button("В МЕНЮ", 39, top + 242, 312, 47, Cyan, g.GoMenu, 18);
            Button(g.MusicLabel, 39, top + 297, 312, 46, Cyan, g.CycleMusic, 14);
        }

        // A break can only run when leaving a settled victory, never on a HUD tap.
        Action LeaveResult(ZSRGame game,Action next)
        {
            return () =>
            {
                if(game.State==ZSRState.Victory && game.Ads.Due && (!game.Run.Campaign || game.Level>5))
                    game.RequestAd(Placement.Break,next);
                else next();
            };

        }

        void ResultScreen(ZSRGame g, bool victory)
        {
            if(!g.Run.Campaign){ModeResults(g,victory);return;}
            bool lastLevel = g.Level == ZSRGame.MaxLevels;
            bool canAdvance = victory && !lastLevel;
            int previous = g.ReplayLevel;
            bool offerReplay = canAdvance || (!victory && previous > 0);
            bool offerDouble=victory && g.Payout>0;

            float top = ModalDark((offerReplay ? 506 : 448) + (victory ? 16 : 0) + (offerDouble ? 55 : 0));
            string title = victory ? (lastLevel ? "КАМПАНИЯ ПРОЙДЕНА" : "ПОБЕДА") : "ПОРАЖЕНИЕ";
            HudCaption(title, 28, top + 14, 334, 43, lastLevel && victory ? 23 : 31, TextAnchor.MiddleCenter, content);
            int discovered = Expedition.CountDossiers(g.Run.newDossiers);
            ButtonCaption("УРОВЕНЬ " + g.Level + "   •   ЗОМБИ " + g.Eliminated +
                (discovered > 0 ? "   •   ДОСЬЕ +" + discovered : ""), 28, top + 59, 334, 24, discovered > 0 ? 12 : 14,
                TextMuted, TextAnchor.MiddleCenter, content);
            // Use the settled payout. ClearedLevel has already advanced on victory.
            bool temporary = false;
#if UNITY_EDITOR
            temporary = g.IsTesting;
#endif
            string reward = temporary ? "ТЕСТ  •  +" + Money(g.Payout) + " без сохранения" : "+" + Money(g.Payout);
            string detail = "Добыча " + Money(g.Earned + g.Earned * g.Run.rooms[3] / 20);
            if (victory)
                detail += (g.Replaying ? " × 65%" : "") + "  +  " + Money(g.Plan.VictoryGrant(!g.Replaying)) + " за уровень";
            if (victory) Label("Звёзды  " + g.StarsThisRun + " / 3    •    Доплата  +" + Money(g.Extra), 36, top+166, 318, 19, 12, Gold);
            Block("payout panel", 34, top + 89, 322, 76, PanelLight);
            Label(detail, 38, top + 93, 314, 24, 13, Color.white, TextAnchor.MiddleCenter, false);
            Icon(Symbol.Coin, 44, top + 123, 30, Gold);
            ButtonCaption(reward, 79, top + 117, temporary ? 266 : 107, 41, temporary ? 13 : 21, Gold, TextAnchor.MiddleLeft, content);
            if (!temporary)
                Label("Баланс  " + Money(g.Coins), 185, top + 121, 159, 34, 13, Color.white, TextAnchor.MiddleRight, false);
            top += victory ? 94f : 78f;

            if (victory && g.HasStoryBeat && (g.Level == Expedition.MedicAt || g.Level == Expedition.MechanicAt))
            {
                bool medic = g.Level == Expedition.MedicAt;
                CrewPortrait(Resources.Load<Texture2D>("UI/crew"),medic,true,36,top+99,60);
                Label(g.StoryBeat.After,106,top+93,250,72,14,Color.white,TextAnchor.MiddleLeft,false);
            }
            else if (victory && lastLevel)
            {
                StoryArt(11, 37, top + 96, 78, 70);
                Label(g.Ending, 124, top + 92, 233, 78, 13, Color.white, TextAnchor.MiddleLeft, false);
            }
            else if (victory && g.HasStoryBeat)
                Label(g.StoryBeat.After, 37, top + 97, 316, 65, 14,
                    Color.white, TextAnchor.MiddleCenter, false);
            else if (!victory && previous > 0 && g.WeaponLevel < ZSRGame.MaxUpgradeLevel &&
                     g.UnlockedLevel >= ZSRLevelPlan.WeaponRankLevel(g.WeaponUnlockLevel(g.Weapon), g.WeaponLevel + 1) &&
                     g.Coins < g.UpgradeCost)
                Label("До улучшения оружия не хватает " + Money(g.UpgradeCost - g.Coins) +
                    " монет. Их можно заработать на пройденном уровне.", 37, top + 97, 316, 65, 14,
                    TextMuted, TextAnchor.MiddleCenter, false);
            else if (victory)
            {
                Label(ZSRChronicle.Title(g.Level).ToUpperInvariant(), 37, top + 93, 316, 19, 12, Gold);
                Label(ZSRChronicle.After(g.Level, g.Read("choice")), 37, top + 114, 316, 52, 15,
                    Color.white, TextAnchor.MiddleCenter, false);
            }
            else
                Label("В Арсенале можно сменить оружие или улучшить его.", 37, top + 103, 316, 57, 14, TextMuted);

            if(offerDouble) {DoubleButton(g,top+175);top+=55;}
            var guided = canAdvance && !g.Replaying && g.Level==g.ClearedLevel ? NextLesson(g) : Intro.None;
            if(guided!=Intro.None)
                Button(StepButton(guided),39,top+175,312,59,Orange,()=>VisitLesson(g,guided),18);
            else Button(canAdvance ? "СЛЕДУЮЩИЙ УРОВЕНЬ" : "ПОВТОРИТЬ", 39, top + 175, 312, 59, Orange,
                canAdvance ? LeaveResult(g,g.NextLevel) : g.Retry, 18);
            if(guided==Intro.Upgrade)Button("БОНУСЫ",39,top+244,312,49,Cyan,()=>{g.GoMenu();g.GoBonuses();},16);
            else Button("АРСЕНАЛ", 39, top + 244, 312, 49, Cyan, g.GoArsenal, 16);
            int replay = victory ? g.Level : previous;
            if (offerReplay)
                Button("ЗАРАБОТАТЬ МОНЕТЫ  •  УР. " + replay, 39, top + 301, 312, 49, Cyan,
                    () => g.StartLevel(replay), 13);
            Button("В МЕНЮ", 39, top + (offerReplay ? 359 : 301), 312, 49, Cyan, LeaveResult(g,g.GoMenu), 16);
            // Above the modal's raycast scrim, after Play so keyboard focus stays there.
            if (victory) RewardLesson(g);
        }
    }
}
