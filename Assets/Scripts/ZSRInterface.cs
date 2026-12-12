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
    public sealed class ZSRInterface : MonoBehaviour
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
        Texture2D titleArt, sectionPlate, hudPanel, hudDock;
        enum Symbol { Home, Heroes, Arsenal, Pack, Map, Coin, Gate, Music, Medkit, Grenade, Drone, Armor, Chevron }
        Vector2? focusPosition;
        UnityEngine.UI.Button previousControl;
        readonly Texture2D[] heroCovers = new Texture2D[2];
        readonly Texture2D[] chapterSkies = new Texture2D[3];
        readonly Texture2D[] weaponArts = new Texture2D[4];
        readonly Texture2D[] arsenalPortraits = new Texture2D[4];
        readonly Texture2D[] itemArts = new Texture2D[3];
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
        UnityEngine.UI.Button firstButton;
        const float H = 844f;
        UnityEngine.UI.Image damageLeft, damageRight;
        Text hudAmmo, hudCoins, hudHealth, hudMessage, hudGrenade, hudMed, hudDrone;
        RectTransform bossBackdrop, noticeBackdrop;
        UnityEngine.UI.Image noticeAccent, healthInk;
        int healthBand;
        Meter hpFill, hpTrail, progressFill, bossFill, reloadFill, paceFill;
        float shownHealth = 1f, progressSteps;
        Text hudPace;
        bool? shownBoss;
        (ZSRNoticePriority priority, bool acid, bool boss)? shownAlert;
        (float intensity, float side, bool acid)? shownFlash;
        static readonly string SurgeLabel = "↑ РЫВОК +" + Mathf.RoundToInt(100f * (ZSRRunPace.SurgeScale - 1f)) + "%";
        ZSRPace lastPace;
        int lastPaceSeconds;
        int lastEarned, lastHealth, lastMedkits, lastGrenades;
        (int ammo, int magazine, bool reloading)? shownAmmo;
        (int value, bool countdown)? shownDrone;

        void Awake()
        {
            artMax = Resources.Load<Texture2D>("UI/hero_max") ?? Resources.Load<Texture2D>("Artwork/max");
            artEva = Resources.Load<Texture2D>("UI/hero_eva") ?? Resources.Load<Texture2D>("Artwork/eva");
            survivorsArt = Resources.Load<Texture2D>("UI/survivors_cover");
            itemArts[0] = Resources.Load<Texture2D>("UI/kit_medkit");
            itemArts[1] = Resources.Load<Texture2D>("UI/kit_grenade");
            itemArts[2] = Resources.Load<Texture2D>("UI/kit_drone");
            artRifle = Resources.Load<Texture2D>("Artwork/rifle");
            string[] weaponFiles = { "pistol", "rifle", "shotgun", "minigun" };
            for (int i=0; i<weaponFiles.Length; i++)
            {
                weaponArts[i] = Resources.Load<Texture2D>("Artwork/Weapons/" + weaponFiles[i]);
                // Studio portraits share one camera/material treatment and retain their
                // complete silhouette. Keep the four accepted illustrations as fallback.
                arsenalPortraits[i] = Resources.Load<Texture2D>("UI/Arsenal/" + weaponFiles[i]) ?? weaponArts[i];
            }
            sectionWallpaper = Resources.Load<Texture2D>("UI/section_wallpaper");
            symbolAtlas = Resources.Load<Texture2D>("UI/menu_symbols");
            titleArt = Resources.Load<Texture2D>("UI/SurvivalTitle");
            sectionPlate = Resources.Load<Texture2D>("UI/SurvivalPlate");
            hudPanel = Resources.Load<Texture2D>("UI/SurvivalHUD");
            hudDock = Resources.Load<Texture2D>("UI/SurvivalDock");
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
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (g.State == ZSRState.Briefing || (!IsBattle(g.State) && g.State != ZSRState.Menu)) g.GoMenu();
            }
            var viewport = root.rect;
            if (refresh || lastState != g.State || (g.State != ZSRState.Playing && lastCoins != g.Coins) || lastLevel != g.Level || lastHero != g.SelectedHero || lastWeapon != (int)g.Weapon || Mathf.Abs(viewport.height - lastHeight) > 1.5f || Mathf.Abs(viewport.width - lastWidth) > 1.5f || Screen.safeArea != lastSafeArea)
                Draw(); // DrawHUD already paints the first state of a rebuilt view.
            else if (g.State == ZSRState.Playing || g.State == ZSRState.Paused) UpdateHUD(g);
            AnimatePage(Time.unscaledDeltaTime);
        }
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
            label.text = s;
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.color = color;
            label.alignment = align;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = false;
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
            button.onClick.AddListener(() => { callback?.Invoke(); if (redraw) Invalidate(); });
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
                Color surface = selected ? new Color(.25f,.19f,.14f) : new Color(.09f,.13f,.17f);
                var button = ButtonSurface(label, x, y + 8, width, 64, Cyan, selected ? null : action,
                    redraw: !selected, skinTint: surface);
                Color ink = selected ? Gold : new Color(.75f,.83f,.88f);
                Icon(symbol, 23, 6, 24, ink, button.transform);
                ButtonCaption(label, 1, 33, width - 2, 21, 11, ink, TextAnchor.MiddleCenter, button.transform);
                if (selected) Block("current tab", 24, 58, 22, 2, Gold, button.transform);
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
            bool motionEnabled = !inBattle && lastState != g.State;
            if (g.State == ZSRState.Arsenal && lastState != ZSRState.Arsenal) inspectedWeapon = g.Weapon;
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
            if (content != null) Retire(content);
            int nextWallpaper = inBattle ? -1 : g.State == ZSRState.Menu ? g.Chapter : 3;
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
            float contentScale = Mathf.Min(1f, Mathf.Min(safeWidth / W, safeHeight / H));
            content = Rect("Current screen", root,
                lastSafeArea.xMin * unitsX + (safeWidth - W * contentScale) * .5f,
                (Screen.height - lastSafeArea.yMax) * unitsY + (safeHeight - H * contentScale) * .5f,
                W, H);
            content.localScale = Vector3.one * contentScale;
            pageRest = content.anchoredPosition;
            pageGroup = content.gameObject.AddComponent<CanvasGroup>();
            pageTime = motionEnabled ? 0f : PageDuration;
            firstButton = null;
            AnimatePage(0f);

            hudAmmo = hudCoins = hudHealth = hudMessage = hudGrenade = hudMed = hudDrone = null;
            hpFill = hpTrail = progressFill = bossFill = reloadFill = paceFill = default;
            bossBackdrop = noticeBackdrop = null; noticeAccent = healthInk = null;
            if (g.State == ZSRState.Briefing)
            {
                Dialogue(g);
                return;
            }
            if (inBattle)
            {
                // A half-physical-pixel step on the slow mission bar. Larger displays
                // and changes of safe area automatically get a new resolution.
                progressSteps = Mathf.Max(1, Mathf.RoundToInt(2f * ProgressWidth * contentScale / unitsX));
                DrawHUD(g);
                firstButton = null;
                if (g.State == ZSRState.Paused) PauseScreen(g);
                if (g.State == ZSRState.Victory || g.State == ZSRState.Defeat) ResultScreen(g, g.State == ZSRState.Victory);
                if (firstButton != null && EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(firstButton.gameObject);
                return;
            }
            switch (g.State)
            {
                case ZSRState.Menu: Menu(g); break;
                case ZSRState.Heroes: Heroes(g); break;
                case ZSRState.Arsenal: Arsenal(g); break;
                case ZSRState.Items: Items(g); break;
                case ZSRState.Bonuses: Bonuses(g); break;
                case ZSRState.Levels: Levels(g); break;
            }
            Navigation(g);
            if ((motionEnabled || focusPosition.HasValue) && EventSystem.current != null && firstButton != null)
                EventSystem.current.SetSelectedGameObject((previousControl ?? firstButton).gameObject);
        }

        void BuildAdaptiveBackground(ZSRGame g)
        {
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

        void Menu(ZSRGame g)
        {
            var style = ZSRCampaignStyle.For(g.Chapter);
            string heroName = g.SelectedHero == 0 ? "МАКС" : "ЕВА";
            int selected = g.SelectedHero;
            if (survivorsArt == null && heroCovers[selected] == null)
                heroCovers[selected] = Resources.Load<Texture2D>("UI/campaign_cover_" + (selected == 0 ? "max" : "eva"));
            Block("wallet card", 15, 15, 152, 44, new Color(.075f, .107f, .14f, .98f));
            Icon(Symbol.Coin, 24, 23, 27, Gold);
            ButtonCaption(Money(g.Coins), 57, 16, 103, 41, 16, Gold, TextAnchor.MiddleLeft, content);
            var music = ButtonSurface(g.MusicLabel, 227, 15, 148, 44, Cyan, g.CycleMusic,
                skinTint: new Color(.10f, .15f, .20f));
            Icon(Symbol.Music, 11, 11, 21, TextMuted, music.transform);
            ButtonCaption(g.MusicLabel, 33, 3, 108, 36, 11, TextMuted, TextAnchor.MiddleCenter, music.transform);

            if (titleArt != null) Image(titleArt, 42, 60, 306, 84, false);
            else ButtonCaption("ZOMBIE SURVIVAL RUN", 17, 70, 356, 49, 27, Color.white, TextAnchor.MiddleCenter, content);
            Block("hero portrait frame", 14, 146, 362, 347, Color.Lerp(Dark, style.Accent, .75f));
            Image(survivorsArt ?? heroCovers[selected] ?? (selected == 0 ? artMax : artEva), 15, 147, 360, 345);
#if UNITY_EDITOR
            if (g.IsTesting)
            {
                Block("test session", 15, 147, 360, 24, Dark);
                Label(TestNotice, 20, 147, 350, 24, 13, Gold);
            }
#endif
            Block("hero nameplate panel", 24, 421, 342, 61, new Color(.035f,.055f,.079f,.94f));
            ButtonCaption("МАКС И ЕВА", 37, 425, 203, 30, 21, Color.white, TextAnchor.MiddleLeft, content);
            Label("В забеге  •  " + heroName, 38, 452, 203, 23, 13, TextMuted, TextAnchor.MiddleLeft, false);
            Button("СМЕНИТЬ", 251, 429, 106, 45, Cyan, g.GoHeroes, 12, skinTint: new Color(.14f,.20f,.26f));

            Block("mission card", 15, 504, 360, 229, new Color(.058f,.086f,.123f,.99f));
            Block("chapter stripe", 19, 514, 3, 77, style.Accent);
            Label(g.Level <= 15 ? style.Title.ToUpperInvariant() : "РАЙОН " + (g.Plan.Sector + 1) + " / " + ZSRLevelPlan.SectorCount,
                30, 514, 215, 21, 11, style.Accent, TextAnchor.MiddleLeft);
            Label("УР. " + g.Level + " / " + ZSRGame.MaxLevels, 239, 514, 119, 21, 12, TextMuted, TextAnchor.MiddleRight);
            ButtonCaption(g.LevelTitle, 29, 539, 332, 45, 21, Color.white, TextAnchor.MiddleLeft, content);
            string mode = g.Level <= g.ClearedLevel ? "Повторная вылазка" : "Новый рубеж";
            Label(g.IsBossLevel ? mode + "  •  Босс" : mode, 30, 577, 330, 21, 13, TextMuted, TextAnchor.MiddleLeft, false);
            var loadout = ButtonSurface("СНАРЯЖЕНИЕ", 27, 602, 335, 44, Cyan, g.GoArsenal,
                skinTint: new Color(.105f,.15f,.19f));
            Icon(Symbol.Arsenal, 9, 10, 22, Cyan, loadout.transform);
            ButtonCaption(WeaponNames[(int)g.Weapon], 40, 3, 142, 35, 12, Color.white, TextAnchor.MiddleLeft, loadout.transform);
            Label("Ранг " + g.WeaponLevel, 183, 3, 111, 35, 12, TextMuted, TextAnchor.MiddleRight, false, loadout.transform);
            Icon(Symbol.Chevron, 306, 13, 16, TextMuted, loadout.transform);

            bool continuing = g.ClearedLevel > 0 && g.Level == g.ClearedLevel + 1;
            var play = Button(continuing ? "ПРОДОЛЖИТЬ" : "ИГРАТЬ", 27, 653, 211, 62, Orange,
                () => g.StartLevel(g.Level), continuing ? 18 : 20);
            firstButton = play;
            var bonuses = ButtonSurface("БОНУСЫ", 245, 653, 117, 62, Cyan, g.GoBonuses,
                skinTint: new Color(.13f,.20f,.26f));
            Icon(Symbol.Gate, 10, 19, 23, Cyan, bonuses.transform);
            ButtonCaption("БОНУСЫ", 37, 7, 73, 47, 13, Color.white, TextAnchor.MiddleLeft, bonuses.transform);
        }

        void Heroes(ZSRGame g)
        {
            TitleBar("ПЕРСОНАЖИ", g);
            for (int index = 0; index < 2; index++)
            {
                int chosen = index;
                bool active = g.SelectedHero == chosen;
                string name = chosen == 0 ? "МАКС" : "ЕВА";
                var portrait = ButtonSurface(name, 15 + index * 184, 110, 176, 337, Cyan, () => g.SelectHero(chosen),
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
            ButtonCaption((max ? 132 : 112) + " HP", 29, 547, 157, 35, 23, Color.white, TextAnchor.MiddleLeft, content);
            ButtonCaption(rate.ToString("0.#", Russian) + " / с", 201, 547, 150, 35, 23, Color.white, TextAnchor.MiddleLeft, content);
            Block("stat divider", 30, 596, 328, 1, new Color(.22f,.29f,.35f));
            Label(max ? "У Макса на 20 HP больше, чем у Евы." : "Ева делает больше выстрелов в секунду из того же оружия.",
                30, 605, 329, 49, 15, TextMuted, TextAnchor.MiddleLeft, false);
            Button("ОТКРЫТЬ АРСЕНАЛ", 29, 662, 332, 50, Cyan, g.GoArsenal, 13);
        }

        void Arsenal(ZSRGame g)
        {
            TitleBar("АРСЕНАЛ", g);
            Label(g.SelectedHero == 0 ? "СНАРЯЖЕНИЕ МАКСА" : "СНАРЯЖЕНИЕ ЕВЫ", 18, 105, 235, 23, 12, Cyan, TextAnchor.MiddleLeft);
            Block("wallet panel", 248, 101, 128, 31, PanelLight);
            Icon(Symbol.Coin, 256, 107, 18, Gold, content);
            ButtonCaption(Money(g.Coins), 278, 103, 89, 27, 14, Gold, TextAnchor.MiddleRight, content);
            var weapon = inspectedWeapon;
            var data = ZSRWeaponProfile.For(weapon);
            int level = g.WeaponLevelFor(weapon);
            bool unlocked = g.WeaponLevelUnlocked(weapon);
            bool owned = g.WeaponOwned(weapon);
            bool equipped = unlocked && g.Weapon == weapon;
            bool max = level >= ZSRGame.MaxUpgradeLevel;
            bool rankUnlocked = level < g.CampaignUpgradeCap;
            int cost = g.WeaponUpgradeCost(weapon);
            int price = g.WeaponPrice(weapon);
            Color accent = equipped ? Gold : Cyan;

            Block("weapon showcase", 13, 139, 364, 184, new Color(.060f, .095f, .126f, .99f));
            Block("weapon showcase edge", 25, 140, 340, 1, new Color(.31f, .44f, .51f, .80f));
            Block("weapon showcase light", 40, 191, 310, 93, new Color(.10f, .16f, .20f, .58f));
            ButtonCaption(WeaponNames[(int)weapon], 25, 149, 178, 28, 22, Color.white, TextAnchor.MiddleLeft, content);
            string badge = !unlocked ? "ЗАКРЫТО ДО УР. " + data.UnlockLevel : equipped ? "В ЗАБЕГЕ" :
                owned ? "В ИНВЕНТАРЕ" : g.Coins < price ? "НЕ ХВАТАЕТ МОНЕТ" : "ДОСТУПНО К ПОКУПКЕ";
            Color badgeColor = unlocked ? accent : TextMuted;
            Block("weapon state panel", 204, 150, 159, 24, Color.Lerp(Dark, badgeColor, .18f));
            ButtonCaption(badge, 209, 151, 149, 21, 10, badgeColor, TextAnchor.MiddleCenter, content);
            Image(arsenalPortraits[(int)weapon] ?? (weapon == WeaponType.Rifle ? artRifle : null),
                25, 176, 340, 122, false);
            Label(data.Role, 25, 300, 337, 18, 12, TextMuted, TextAnchor.MiddleLeft, false);

            for (int i = 0; i < WeaponNames.Length; i++)
            {
                float x = 14 + (i % 2) * 186;
                float y = 334 + (i / 2) * 74;
                var chosen = (WeaponType)i;
                bool open = g.WeaponLevelUnlocked(chosen);
                bool active = open && g.Weapon == chosen;
                bool inspecting = weapon == chosen;
                var slot = ButtonSurface(WeaponNames[i], x, y, 176, 66, Cyan, () => inspectedWeapon = chosen,
                    skinTint: Color.Lerp(Panel, Cyan, inspecting ? .24f : .055f));
                Image(arsenalPortraits[i], 6, 8, 88, 49, false, slot.transform, open ? 1f : .78f);
                ButtonCaption(WeaponNames[i], 98, 8, 73, 23, 12, Color.white, TextAnchor.MiddleLeft, slot.transform);
                string availability = !open ? "ОТ УР. " + g.WeaponUnlockLevel(chosen) : active ? "В ЗАБЕГЕ" :
                    g.WeaponOwned(chosen) ? "В ИНВЕНТАРЕ" : "● " + Money(g.WeaponPrice(chosen));
                Label(availability, 98, 33, 73, 22, 10, active ? Gold : TextMuted,
                    TextAnchor.MiddleLeft, parent: slot.transform);
                if (inspecting) Block("inspected weapon", 4, 13, 3, 40, Cyan, slot.transform);
            }

            Block("gun stats card", 13, 474, 364, 130, Panel);
            Label("РАНГ " + level + " / " + ZSRGame.MaxUpgradeLevel +
                (owned && !unlocked ? "  •  СОХРАНЁН" : ""),25,478,340,25,13,Gold,TextAnchor.MiddleLeft);
            string damage = data.Damage(level).ToString();
            if (unlocked && owned && rankUnlocked && !max) damage += " → " + data.Damage(level + 1);
            WeaponStat("УРОН", damage, 25, 516, 103, accent);
            WeaponStat("ВЫСТР./С", (1f / data.ShotInterval(g.SelectedHero)).ToString("0.#", Russian), 137, 516, 103, accent);
            WeaponStat("МАГАЗИН", data.Magazine.ToString(), 249, 516, 113, accent);
            Label("Перезарядка  " + data.Reload.ToString("0.##", Russian) + " с", 25, 576, 340, 21, 12, TextMuted);

            bool canEquip = unlocked && !equipped && (owned || g.Coins >= price);
            string action = !unlocked ? "ОТКРОЕТСЯ НА УРОВНЕ " + data.UnlockLevel :
                equipped ? "ОРУЖИЕ ВЫБРАНО" : owned ? "ВЗЯТЬ В ЗАБЕГ" :
                g.Coins >= price ? "КУПИТЬ И ВЗЯТЬ  ● " + Money(price) : "НЕ ХВАТАЕТ  ● " + Money(price - g.Coins);
            Button(action, 16, 616, 358, 50, Orange, () => g.SelectWeapon(weapon), 14, canEquip);
            string upgrade = max ? "МАКСИМАЛЬНЫЙ РАНГ" : !rankUnlocked ? RankUnlock(level + 1) :
                g.Coins >= cost ? "УЛУЧШИТЬ  ● " + Money(cost) : "ДО УЛУЧШЕНИЯ  ● " + Money(cost - g.Coins);
            if (owned && unlocked) Button(upgrade, 16, 675, 358, 54, canEquip ? Cyan : Orange, () => g.UpgradeWeapon(weapon), 15,
                !max && rankUnlocked && g.Coins >= cost);
        }

        void WeaponStat(string name, string value, float x, float y, float width, Color accent)
        {
            Block("weapon stat", x, y, width, 54, Color.Lerp(Panel, accent, .13f));
            Label(name, x, y + 4, width, 18, 10, TextMuted);
            Label(value, x, y + 20, width, 28, 17, Color.white);
        }

        static readonly BonusKind[] TimedBonuses =
        {
            BonusKind.DoubleDamage, BonusKind.RapidFire, BonusKind.Shield, BonusKind.Magnet, BonusKind.Turret
        };

        void Bonuses(ZSRGame g)
        {
            TitleBar("БОНУСЫ В ЗАБЕГЕ", g);
            Label("Выбирайте ворота по знаку на трассе.", 18, 102, 354, 27, 13, Cyan, TextAnchor.MiddleLeft, false);
            for (int i = 0; i < 6; i++)
            {
                var kind = (BonusKind)i;
                var art = ZSRVeilGateView.Appearance(kind);
                float y = 138 + i * 94;
                Block("bonus card", 15, y, 360, 85, Color.Lerp(Panel, art.tint, .12f));
                Block("bonus mark background", 25, y + 10, 80, 63, Color.Lerp(Panel, art.tint, .20f));
                Accent(25, y + 10, 80, art.tint);
                Label(art.label, 27, y + 16, 76, 50, art.label.Length > 3 ? 11 : 25, art.tint);
                Label(kind == BonusKind.Heal ? "Лечение" : art.title, 118, y + 8, 195, 25, 16, Color.white, TextAnchor.MiddleLeft);
                string detail = kind switch
                {
                    BonusKind.DoubleDamage => "Удваивает урон выстрелов",
                    BonusKind.RapidFire => "+" + Mathf.RoundToInt((1f / ZSRGame.RapidFireInterval - 1f) * 100f) + "% к темпу стрельбы",
                    BonusKind.Shield => "Поглощает весь входящий урон",
                    BonusKind.Heal => "Восстанавливает до " + ZSRGame.GateHealAmount + " HP",
                    BonusKind.Magnet => "Притягивает монеты до " + ZSRGame.MagnetRadius.ToString("0.#", Russian) + " м",
                    _ => "Вызывает дрон  •  " + ZSRGame.DroneDamage(g.ItemLevel(ItemType.Drone)) + " урона / выстрел"
                };
                Label(detail, 118, y + 35, 242, 38, 13, Color.white, TextAnchor.MiddleLeft, false);
                Label(kind == BonusKind.Heal ? "" : g.BonusDuration(kind).ToString("0.#", Russian) + " с",
                    313, y + 8, 52, 24, 12, art.tint);
            }
            Label("Двойной урон и высокий темп заменяют друг друга.", 17, 707, 356, 30, 12, TextMuted, TextAnchor.MiddleCenter, false);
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
                Accent(x, y, 173, tint);
                Block("item mark", x + 13, y + 13, 147, 42, Color.Lerp(Panel, tint, .25f));
                if (i<itemArts.Length && itemArts[i]!=null)
                    Image(itemArts[i],x+47,y-2,80,66,false);
                else Icon((Symbol)((int)Symbol.Medkit + i), x + 68, y + 15, 37, tint);
                Label(names[i], x + 6, y + 63, 161, 24, 15, Color.white);
                Label("РАНГ " + level + " / " + max, x + 7, y + 88, 159, 22, 12, tint);
                Label(ItemStats(item, level, next), x + 8, y + 115, 157, 61, 13, Color.white,
                    TextAnchor.UpperCenter, false);
                if (item != ItemType.Armor)
                    Label("На старте: " + StatChange(ZSRGame.ItemStartCount(item, level), ZSRGame.ItemStartCount(item, next)),
                        x + 8, y + 178, 157, 23, 12, TextMuted);
                string upgrade = level == next ? "МАКСИМУМ" : !rankUnlocked ? RankUnlock(next) :
                    g.Coins >= cost ? "УЛУЧШИТЬ  ● " + Money(cost) : "ЕЩЁ  ● " + Money(cost - g.Coins);
                Button(upgrade, x + 8, y + 205, 157, 44, tint, () => g.UpgradeItem(item), 11,
                    level < next && rankUnlocked && g.Coins >= cost);
            }
        }

        static string StatChange(float current, float next) =>
            current.ToString("0.#", Russian) + (current == next ? "" : " → " + next.ToString("0.#", Russian));

        static string ItemStats(ItemType item, int level, int next) => item switch
        {
            ItemType.Medkit => "+" + StatChange(ZSRGame.MedkitHealth(level), ZSRGame.MedkitHealth(next)) + " HP",
            ItemType.Grenade => "Урон " + StatChange(ZSRGame.GrenadeDamage(level), ZSRGame.GrenadeDamage(next)) +
                "\nРадиус " + StatChange(ZSRGame.GrenadeRadius(level), ZSRGame.GrenadeRadius(next)) + " м",
            ItemType.Drone => StatChange(ZSRGame.DroneDuration(level), ZSRGame.DroneDuration(next)) +
                " с в бою\nУрон " + StatChange(ZSRGame.DroneDamage(level), ZSRGame.DroneDamage(next)),
            _ => "Защита " + StatChange(ZSRGame.ArmorReduction(level) * 100f, ZSRGame.ArmorReduction(next) * 100f) +
                "%\nЩит " + StatChange(ZSRGame.ShieldSeconds(level), ZSRGame.ShieldSeconds(next)) + " с"
        };

        static string Money(int amount) => amount.ToString("N0", Russian);
        static string RankUnlock(int rank) => "РАНГ " + rank + " С УР. " + ZSRLevelPlan.UnlockForRank(rank);

        void Levels(ZSRGame g)
        {
            TitleBar("КАМПАНИЯ", g);
#if UNITY_EDITOR
            Button(g.IsTesting ? "ВЫЙТИ" : "ТЕСТ", 295, 16, 77, 50, g.IsTesting ? Orange : Cyan, () =>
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
            string earnings = (replay ? " + 65% добычи" : " + добыча") + (g.IsBossLevel ? "  •  БОСС" : "");
            Label("● " + Money(g.Plan.VictoryGrant(!replay)) + earnings, 36, 568, 329, 26, 13, Gold, TextAnchor.MiddleLeft);
            Button(replay ? "ПОВТОРИТЬ УРОВЕНЬ " + g.Level : "ИГРАТЬ УРОВЕНЬ " + g.Level, 24, 604, 342, 54, Orange,
                () => g.StartLevel(g.Level), 18);

            int previous = g.ReplayLevel;
            if (previous > 0)
                Button("ЗАРАБОТАТЬ МОНЕТЫ  •  УР. " + previous, 24, 680, 342, 49, Cyan, () => g.StartLevel(previous), 13);
        }

        const float ProgressWidth = 175f;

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
            lastEarned = lastHealth = lastMedkits = lastGrenades = -1;
            shownAmmo = null;
            shownDrone = null;
            shownBoss = null;
            shownAlert = null;
            shownFlash = null;
            damageLeft = Block("left damage feedback", 0, 112, 7, 605, Color.clear).GetComponent<UnityEngine.UI.Image>();
            damageRight = Block("right damage feedback", 383, 112, 7, 605, Color.clear).GetComponent<UnityEngine.UI.Image>();
            if (hudPanel != null) Image(hudPanel, 0, 0, W, 107, false);
            else Block("HUD top", 3, 0, W - 6, 93, Dark);
            ButtonCaption("УРОВЕНЬ " + g.Level + " / " + ZSRGame.MaxLevels, 64, 10, 184, 28, 14,
                Color.white, TextAnchor.MiddleLeft, content);
#if UNITY_EDITOR
            if (g.IsTesting)
                Label(TestNotice, 92, 89, 207, 18, 11, Gold);
#endif
            hudCoins = ButtonCaption("", 266, 10, 105, 31, 14, Gold, TextAnchor.MiddleCenter, content);
            Button("Ⅱ", 9, 10, 48, 46, Cyan, g.TogglePause, 18, g.IsRunning, redraw: false);
            Block("run progression bg", 68, 42, ProgressWidth, 5, PanelLight);
            progressFill = Bar("run progression", 68, 42, ProgressWidth, 5, Orange);
            hudHealth = ButtonCaption("HP", 35, 57, 105, 24, 12, Color.white, TextAnchor.MiddleLeft, content);
            Block("health bar", 145, 64, 222, 10, new Color(.28f, .13f, .14f, 1));
            hpTrail = Bar("health damage trail", 145, 64, 222, 10, new Color(.96f,.30f,.16f));
            shownHealth = g.Hero.Health / (float)Mathf.Max(1, g.Hero.MaxHealth);
            var healthBar = Block("health fill", 145, 64, 222, 10, Green);
            hpFill = new Meter(healthBar, 222, 10);
            healthInk = healthBar.GetComponent<UnityEngine.UI.Image>();
            healthBand = 0;
            for (int i = 1; i < 10; i++)
                Block("health notch", 145 + 22.2f * i, 64, 1.5f, 10, Dark);
            for (int i = 0; i < hudBonuses.Length; i++)
            {
                var tint = ZSRVeilGateView.Appearance(TimedBonuses[i]).tint;
                var plate = Block("bonus slot", 9, 108, 71, 21, new Color(.025f,.047f,.075f,.94f));
                bonusPlates[i] = plate;
                Block("bonus stripe", 4, 5, 2, 11, tint, plate);
                hudBonuses[i] = ButtonCaption("", 6, 0, 63, 21, 10, tint, TextAnchor.MiddleCenter, plate);
                bonusSeconds[i] = -1;
            }
            bossBackdrop = Block("boss hp backdrop panel", 32, 132, 326, 37, new Color(.075f,.036f,.052f,.93f));
            // After the first chapter the level title names a district, not the enemy.
            string bossName = g.Level <= 15 ? g.LevelTitle : "ПОВЕЛИТЕЛЬ ОРДЫ";
            ButtonCaption("БОСС  •  " + bossName, 7, 0, 312, 23, 13, Gold, TextAnchor.MiddleCenter, bossBackdrop);
            // The boss row is reserved only while the encounter is active.
            Block("boss life track", 8, 25, 310, 7, new Color(.28f,.07f,.09f,.9f), bossBackdrop);
            bossFill = Bar("boss health red", 8, 25, 310, 7, new Color(.97f, .18f, .11f, 1), bossBackdrop);
            noticeBackdrop = Block("notice contrast panel", 62, 132, 266, 24, new Color(.025f,.043f,.064f,.88f));
            noticeAccent = Block("notice signal", 4, 5, 3, 14, Gold, noticeBackdrop).GetComponent<UnityEngine.UI.Image>();
            hudMessage = ButtonCaption("", 8, 0, 252, 24, 12, Gold, TextAnchor.MiddleCenter, noticeBackdrop);
            noticeBackdrop.gameObject.SetActive(false);
            lastPaceSeconds = -1;
            float bottom = H - 107;
            if (hudDock != null) Image(hudDock, 0, bottom - 15, W, 122, false);
            else Block("HUD bottom", 0, bottom - 15, W, 122, Dark);
            hudPace = ButtonCaption("", 15, bottom - 6, 248, 19, 10, Cyan, TextAnchor.MiddleLeft, content);
            Block("pace track", 289, bottom + 2, 84, 5, Dark);
            paceFill = Bar("pace ready", 289, bottom + 2, 84, 5, Cyan);
            ButtonCaption(WeaponNames[(int)g.Weapon],14,bottom+17,133,18,11,TextMuted,TextAnchor.MiddleLeft,content);
            Image(weaponArts[(int)g.Weapon],13,bottom+32,133,40,false);
            hudAmmo = ButtonCaption("",13,bottom+69,134,23,16,Color.white,TextAnchor.MiddleLeft,content);
            reloadFill = Bar("weapon reload progress", 13, bottom+91, 130, 3, Cyan);
            hudMed = Ability(ItemType.Medkit,"АПТЕЧКА",158,bottom+16,72,Cyan,g.UseMedkit,g.IsRunning);
            hudGrenade = Ability(ItemType.Grenade,"ГРАНАТА",236,bottom+16,72,Orange,g.ThrowGrenade,g.IsRunning);
            hudDrone = Ability(ItemType.Drone,"ДРОН",314,bottom+16,72,Cyan,g.UseDrone,g.IsRunning);
            UpdateHUD(g);
        }

        Text Ability(ItemType item, string caption, float x, float y, float width, Color tint,
            Action action, bool enabled)
        {
            Color accent = item == ItemType.Medkit ? Green : tint;
            var button = ButtonSurface(caption,x,y,width,80,tint,action,enabled,false,
                skinTint:Color.Lerp(Panel, accent, .13f));
            itemButtons[(int)item] = button;
            Block("item signal", 10, 1, 25, 2, accent, button.transform);
            if (itemArts[(int)item]!=null) Image(itemArts[(int)item],1,6,width-2,57,false,button.transform);
            else Icon((Symbol)((int)Symbol.Medkit+(int)item),22,20,28,Color.white,button.transform);
            Block("item quantity panel",width-29,3,26,18,new Color(.025f,.043f,.060f,.95f),button.transform);
            ButtonCaption(caption,2,61,width-4,16,10,Color.white,TextAnchor.MiddleCenter,button.transform);
            return ButtonCaption("",width-29,2,26,19,11,Gold,TextAnchor.MiddleCenter,button.transform);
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
            SetCounter(hudCoins, g.Earned, ref lastEarned, "● ");
            SetCounter(hudHealth, g.Hero.Health, ref lastHealth, "ЗДОРОВЬЕ ");
            var ammo = (g.Ammo, g.Magazine, g.IsReloading);
            if (shownAmmo != ammo)
            {
                if (shownAmmo?.reloading != g.IsReloading) reloadFill.Show(g.IsReloading);
                shownAmmo = ammo;
                hudAmmo.text = g.IsReloading ? "ПЕРЕЗАРЯДКА" : g.Ammo + " / " + g.Magazine;
                hudAmmo.fontSize = g.IsReloading ? 12 : 16;
                hudAmmo.color = g.IsReloading ? Cyan : Color.white;
            }
            if (g.IsReloading) reloadFill.Set(g.ReloadProgress);

            bool boss = g.BossAlive;
            if (shownBoss != boss)
            {
                shownBoss = boss;
                bossBackdrop.gameObject.SetActive(boss);
            }
            if (boss) bossFill.Set(g.BossHealthFraction);
            UpdateAlert(g, boss);
            UpdatePace(g);

            int active = 0;
            bool reflow = false;
            for (int i = 0; i < hudBonuses.Length; i++)
            {
                int seconds = Mathf.CeilToInt(g.BonusRemaining(TimedBonuses[i]));
                int previous = bonusSeconds[i];
                if (previous != seconds)
                {
                    bonusSeconds[i] = seconds;
                    if (previous < 0 || (previous > 0) != (seconds > 0))
                    {
                        bonusPlates[i].gameObject.SetActive(seconds > 0);
                        reflow = true;
                    }
                    if (seconds > 0) hudBonuses[i].text = ZSRVeilGateView.Appearance(TimedBonuses[i]).label + " " + seconds;
                }
                if (seconds <= 0) continue;
                if (reflow) bonusPlates[i].anchoredPosition = new Vector2(9 + active * 75, -108);
                active++;
            }
            SetCounter(hudMed, g.Medkits, ref lastMedkits);
            SetCounter(hudGrenade, g.Grenades, ref lastGrenades);
            bool droneActive = g.DroneSeconds > 0f;
            int droneValue = droneActive ? Mathf.CeilToInt(g.DroneSeconds) : g.Drones;
            if (shownDrone != (droneValue, droneActive))
            {
                shownDrone = (droneValue, droneActive);
                hudDrone.text = droneActive ? droneValue + "с" : droneValue.ToString();
            }
            bool canUse = g.IsRunning && g.Hero.Health > 0;
            SetEnabled(itemButtons[0], canUse && g.Medkits>0 && g.Hero.Health<g.Hero.MaxHealth && !g.Hero.IsUsingItem);
            SetEnabled(itemButtons[1], canUse && g.Grenades>0 && !g.Hero.IsUsingItem);
            SetEnabled(itemButtons[2], canUse && g.Drones > 0 && !droneActive);
            progressFill.Set(Mathf.RoundToInt(progressSteps * g.Progress) / progressSteps);
            float health = g.Hero.Health / (float)Mathf.Max(1, g.Hero.MaxHealth);
            if (health >= shownHealth) shownHealth = health;
            else if (g.DamageFlash < .43f && g.IsRunning)
                shownHealth = Mathf.MoveTowards(shownHealth, health, Time.unscaledDeltaTime*.9f);
            hpTrail.Set(shownHealth);
            hpFill.Set(health);
            // Keep the health number white and the damage trail orange. Only
            // the remaining segments change tone at four and two segments left.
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

        void UpdateAlert(ZSRGame g, bool boss)
        {
            string message = g.CurrentNotice;
            if (hudMessage.text != message)
            {
                bool wasVisible = !string.IsNullOrEmpty(hudMessage.text);
                bool visible = !string.IsNullOrEmpty(message);
                if (visible != wasVisible) noticeBackdrop.gameObject.SetActive(visible);
                hudMessage.text = message;
            }
            bool acid = g.LastDamageKind == ZSRDamageKind.Acid;
            // The flash is shorter than a notice. Keep the actual alert type
            // readable even when a boss warning overrides a recent hit.
            var priority = g.CurrentNoticePriority;
            var alert = (priority, acid, boss);
            if (shownAlert != alert)
            {
                shownAlert = alert;
                // Allow a full line for evasive instructions in the bold face.
                bool threat = priority == ZSRNoticePriority.Threat;
                noticeBackdrop.anchoredPosition = new Vector2(threat ? 32 : 62, boss ? -172 : -132);
                noticeBackdrop.sizeDelta = new Vector2(threat ? 326 : 266, 24);
                hudMessage.rectTransform.sizeDelta = new Vector2(threat ? 312 : 252, 24);
                Color ink = priority switch
                {
                    ZSRNoticePriority.Damage => acid ? new Color(.84f,1f,.44f) : new Color(1f,.83f,.64f),
                    ZSRNoticePriority.Threat => new Color(1f,.76f,.62f),
                    _ => Gold
                };
                hudMessage.color = ink;
                noticeAccent.color = threat ? new Color(1f,.26f,.10f) : ink;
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
                hudPace.text = g.Pace switch
                {
                    ZSRPace.Surge => SurgeLabel,
                    ZSRPace.Walk => "↓ БЫСТРЫЙ ШАГ",
                    _ => rechargeSeconds > 0 ? "РЫВОК / ШАГ ЧЕРЕЗ " + rechargeSeconds + " С" : "↑ РЫВОК     ↓ ШАГ"
                };
                hudPace.color = g.Pace == ZSRPace.Surge ? Gold : Cyan;
            }
            paceFill.Set(1f - g.PaceRecharge / ZSRRunPace.RechargeSeconds);
        }

        float ModalDark(float height)
        {
            var scrim = Block("pause scrim", 0, 0, W, H, new Color(.006f, .012f, .018f, .83f));
            scrim.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
            float top = (H - height) * .5f;
            Block("modal panel", 17, top, 356, height, Panel);
            Accent(30, top + 5, 68, Orange);
            return top;
        }

        void Dialogue(ZSRGame g)
        {
            BlockStretch("dialogue base", Dark, content);
            Image(survivorsArt, 15, 12, 360, 400, true);
            Label("УРОВЕНЬ " + g.Level + " / " + ZSRGame.MaxLevels, 26, 24, 337, 26, 13,
                Color.white, TextAnchor.UpperRight);
            const float top = 397f;
            Block("dialogue panel", 15, top, 360, 432, new Color(.045f,.067f,.10f,.99f));
            int speaker = g.DialogueIndex;
            string name = speaker == 0 ? "МАКС" : "ЕВА";
            Color tint = speaker == 0 ? Orange : Cyan;
            Image(Resources.Load<Texture2D>("UI/dialogue_face_" + (speaker == 0 ? "max" : "eva")),
                31, top + 17, 68, 68, false);
            ButtonCaption(name, 114, top + 19, 231, 32, 22, tint, TextAnchor.MiddleLeft, content);
            Label("БРАТ И СЕСТРА  •  " + (speaker + 1) + " / 2", 115, top + 53, 226, 23, 11,
                TextMuted, TextAnchor.MiddleLeft);
            Label((g.Briefing.Title ?? "").ToUpperInvariant(), 31, top + 101, 328, 27, 17,
                Gold, TextAnchor.MiddleLeft);
            Label(g.Briefing.Line(speaker), 31, top + 143, 328, 128, 18,
                Color.white, TextAnchor.UpperLeft, false);
            Button(speaker == 0 ? "ДАЛЕЕ  ›" : "НАЧАТЬ ЗАБЕГ", 31, top + 294, 328, 60,
                Orange, g.AdvanceDialogue, 18);
            Button("В МЕНЮ", 31, top + 367, 328, 46, Cyan, g.GoMenu, 14);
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

        void ResultScreen(ZSRGame g, bool victory)
        {
            bool lastLevel = g.Level == ZSRGame.MaxLevels;
            bool canAdvance = victory && !lastLevel;
            int previous = g.ReplayLevel;
            bool offerReplay = canAdvance || (!victory && previous > 0);
            float top = ModalDark(offerReplay ? 428 : 370);
            string title = victory ? (lastLevel ? "КАМПАНИЯ ПРОЙДЕНА" : "ПОБЕДА") : "ПОРАЖЕНИЕ";
            Label(title, 28, top + 20, 334, 44, lastLevel && victory ? 24 : 31, victory ? Gold : Orange);
            string reward = "ЗОМБИ: " + g.Eliminated + "   •   ● +" + Money(g.Payout);
#if UNITY_EDITOR
            if (g.IsTesting)
                reward = "ТЕСТ  •  +" + Money(g.Payout) + " без сохранения";
#endif
            Label(reward, 28, top + 66, 334, 27, 16, Gold);

            if (victory && (lastLevel || g.HasStoryBeat))
                Label(lastLevel ? ZSRStory.Epilogue : g.StoryBeat.After, 37, top + 97, 316, 65, 14,
                    Color.white, TextAnchor.MiddleCenter, false);
            else if (!victory && previous > 0 && g.WeaponLevel < g.CampaignUpgradeCap && g.Coins < g.UpgradeCost)
                Label("До улучшения оружия не хватает " + Money(g.UpgradeCost - g.Coins) +
                    " монет. Их можно заработать на пройденном уровне.", 37, top + 97, 316, 65, 14,
                    TextMuted, TextAnchor.MiddleCenter, false);
            else if (victory)
                Label(g.Replaying ? "Монеты за повтор зачислены." : "Следующий рубеж открыт.", 37, top + 103, 316, 43, 14, TextMuted);
            else
                Label("В Арсенале можно сменить оружие или улучшить его.", 37, top + 103, 316, 57, 14, TextMuted);

            Button(canAdvance ? "СЛЕДУЮЩИЙ УРОВЕНЬ" : "ПОВТОРИТЬ", 39, top + 175, 312, 59, Orange,
                canAdvance ? new Action(g.NextLevel) : g.Retry, 18);
            Button("АРСЕНАЛ", 39, top + 244, 312, 49, Cyan, g.GoArsenal, 16);
            int replay = victory ? g.Level : previous;
            if (offerReplay)
                Button("ЗАРАБОТАТЬ МОНЕТЫ  •  УР. " + replay, 39, top + 301, 312, 49, Cyan,
                    () => g.StartLevel(replay), 13);
            Button("В МЕНЮ", 39, top + (offerReplay ? 359 : 301), 312, 49, Cyan, g.GoMenu, 16);
        }
    }
}
