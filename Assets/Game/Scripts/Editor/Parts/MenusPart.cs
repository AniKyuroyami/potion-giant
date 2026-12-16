using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 550, both scenes. MainMenu: the orbit camera and the MainMenu / Settings / Shop / Stats screens.
    /// Game: the Pause / Settings / EndScreen screens. Every screen is a child of the main canvas, saved inactive
    /// (except the main menu itself); the controllers that drive them sit on UI/Menus, which is always active.
    /// Positions inside a panel are measured from its top-left corner, y down, in 1920x1080 reference units.
    /// </summary>
    public class MenusPart : IScenePart
    {
        public int Order { get { return 550; } }
        public bool AppliesTo(SceneKind kind) { return true; }

        // ---- look ----
        static readonly Color PanelColor = new Color(0.085f, 0.07f, 0.13f, 0.965f);
        static readonly Color TileColor = new Color(1f, 1f, 1f, 0.055f);
        static readonly Color ButtonDark = new Color(0.22f, 0.18f, 0.31f, 1f);
        static readonly Color ButtonAccent = new Color(0.50f, 0.22f, 0.72f, 1f);
        static readonly Color ButtonDanger = new Color(0.50f, 0.13f, 0.17f, 1f);
        static readonly Color FocusColor = new Color(0.90f, 0.74f, 1f, 1f);
        static readonly Color RowFocusColor = new Color(0.72f, 0.35f, 0.95f, 0.22f);
        static readonly Color BackdropColor = new Color(0.03f, 0.02f, 0.06f, 0.66f);
        static readonly Color GoldDark = new Color(0.16f, 0.10f, 0.02f, 1f);

        const float PanelRadius = 26f;
        const float ButtonRadius = 16f;

        // ---- generated sprites ----
        const int RoundBorder = 24;
        const int ShadowBorder = 46;
        Sprite round, ring, shadow, white, shade, coin, disc;

        public void Build(SceneContext ctx)
        {
            MakeSprites(ctx.IsGame);
            GameObject controllers = ctx.Create("Menus", ctx.ui);
            if (ctx.IsGame) BuildGame(ctx, controllers);
            else BuildMainMenu(ctx, controllers);
        }

        void BuildGame(SceneContext ctx, GameObject controllers)
        {
            var pause = controllers.AddComponent<PauseMenu>();
            var end = controllers.AddComponent<EndScreen>();
            BuildPause(ctx, pause);
            pause.settings = BuildSettings(ctx, false);
            BuildEndScreen(ctx, end);
        }

        void BuildMainMenu(SceneContext ctx, GameObject controllers)
        {
            BuildCamera(ctx);
            var menu = controllers.AddComponent<MenuController>();
            menu.database = ctx.database;
            BuildMain(ctx, menu);
            menu.shop = BuildShop(ctx);
            menu.stats = BuildStats(ctx);
            menu.settings = BuildSettings(ctx, true);

            // Fade from / to black. Saved inactive so the scene is visible in the editor; the controller switches it on.
            Image black = UiKit.Image("Scene Fade", ctx.canvas.transform, null, Color.black, true);
            UiKit.Stretch(black.rectTransform);
            CanvasGroup fade = UiKit.Group(black.gameObject);
            fade.blocksRaycasts = false;
            fade.interactable = false;
            black.gameObject.SetActive(false);
            menu.sceneFade = fade;
        }

        // ================================================ camera ================================================

        static void BuildCamera(SceneContext ctx)
        {
            GameObject go = ctx.Create("Menu Camera", ctx.actors);
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 900f;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.renderShadows = true;
            go.AddComponent<AudioListener>();
            var orbit = go.AddComponent<MenuOrbitCamera>();
            orbit.Snap();
            ctx.mainCamera = cam;
        }

        // ================================================ main menu ================================================

        void BuildMain(SceneContext ctx, MenuController menu)
        {
            RectTransform root = ScreenRoot(ctx, "MainMenu");
            Image dark = UiKit.Image("Shade", root, shade, new Color(0.035f, 0.02f, 0.07f, 0.88f));
            dark.rectTransform.anchorMin = new Vector2(0f, 0f);
            dark.rectTransform.anchorMax = new Vector2(0f, 1f);
            dark.rectTransform.pivot = new Vector2(0f, 0.5f);
            dark.rectTransform.anchoredPosition = Vector2.zero;
            dark.rectTransform.sizeDelta = new Vector2(1050f, 0f);

            RectTransform column = UiKit.Rect("Column", root);
            UiKit.Stretch(column);

            Text title = Txt("Title", column, "<color=#C77DFF>POTION</color> GIANT", 108, 106f, 70f, 1100f, 130f, TextAnchor.MiddleLeft, UiKit.TextMain, true);
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            Shadowed(title, 4f);
            menu.title = title.rectTransform;
            Text sub = Txt("Subtitle", column, "One giant. Eight potions. Nowhere is safe for long.", 30, 112f, 204f, 900f, 44f, TextAnchor.MiddleLeft, UiKit.TextDim);
            Shadowed(sub, 2f);

            const float x = 110f, w = 400f;
            menu.playButton = Btn("Play", column, "PLAY", x, 296f, w, 92f, ButtonAccent, 42);
            menu.dailyButton = Btn("Daily Run", column, "DAILY RUN", x, 406f, w, 88f, ButtonDark, 30);
            menu.dailyBestText = SubLabel(menu.dailyButton, "Daily Best", "not played today", UiKit.Gold);
            menu.shopButton = Btn("Shop", column, "SHOP", x, 512f, w, 66f, ButtonDark, 28);
            menu.statsButton = Btn("Stats", column, "STATS", x, 594f, w, 66f, ButtonDark, 28);
            menu.settingsButton = Btn("Settings", column, "SETTINGS", x, 676f, w, 66f, ButtonDark, 28);
            menu.quitButton = Btn("Quit", column, "QUIT", x, 758f, w, 66f, ButtonDark, 28);
            NavColumn(menu.playButton, menu.dailyButton, menu.shopButton, menu.statsButton, menu.settingsButton, menu.quitButton);

            Text hint = UiKit.Label("Hint", root, "Arrows / stick: move     Enter / A: select     Esc / B: back", 20, TextAnchor.LowerLeft, UiKit.TextDim);
            UiKit.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(112f, 36f), new Vector2(900f, 30f));
            Shadowed(hint, 1.5f);

            // Profile card.
            RectTransform card = UiKit.Rect("Profile Card", root);
            UiKit.Place(card, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-64f, -64f), new Vector2(460f, 330f));
            PanelBack(card);
            Txt("Header", card, "YOUR PROFILE", 20, 32f, 22f, 260f, 28f, TextAnchor.MiddleLeft, UiKit.TextDim, true);
            menu.bestWaveText = Txt("Best Wave", card, "Best wave  -", 22, 228f, 20f, 200f, 30f, TextAnchor.MiddleRight, UiKit.TextMain, true);
            CoinIcon(card, 32f, 64f, 54f);
            menu.coinsText = Fit(Txt("Coins", card, "0", 52, 100f, 58f, 328f, 66f, TextAnchor.MiddleLeft, UiKit.Gold, true), 26);
            Line(card, 32f, 140f, 396f);
            menu.levelText = Txt("Level", card, "LEVEL 1", 32, 32f, 154f, 200f, 42f, TextAnchor.MiddleLeft, UiKit.TextMain, true);
            menu.xpText = Fit(Txt("Xp", card, "0 XP to next level", 20, 220f, 158f, 208f, 36f, TextAnchor.MiddleRight, UiKit.TextDim), 14);
            menu.xpFill = Bar("Xp Bar", card, 32f, 206f, 396f, 24f, UiKit.Accent);
            menu.nextUnlockText = Fit(Txt("Next Unlock", card, "next: -", 24, 32f, 244f, 396f, 62f, TextAnchor.UpperLeft, UiKit.TextMain), 16);

            menu.mainScreen = Finish(root, column, new Vector2(-70f, 0f), menu.playButton, true);
        }

        // ================================================ settings (both scenes) ================================================

        SettingsScreen BuildSettings(SceneContext ctx, bool withReset)
        {
            // The whole window must stay below 880 units: phones show the menus on a canvas 900 units high.
            RectTransform root = ScreenRoot(ctx, "Settings");
            Backdrop(root);
            float height = withReset ? 870f : 792f;
            RectTransform panel = Window(root, 1000f, height);
            Heading(panel, "SETTINGS", 1000f);

            var s = root.gameObject.AddComponent<SettingsScreen>();
            const float rowH = 58f, step = 63f;
            float y = 124f;

            s.sensitivitySlider = SliderRow(panel, "Mouse Sensitivity", "Look sensitivity", y, rowH, 0.2f, 3f, 1f, "1.00", out s.sensitivityValue);
            y += step;
            s.fovSlider = SliderRow(panel, "Field Of View", "Field of view", y, rowH, 60f, 100f, 75f, "75", out s.fovValue);
            y += step;
            s.volumeSlider = SliderRow(panel, "Master Volume", "Master volume", y, rowH, 0f, 1f, 0.8f, "80%", out s.volumeValue);
            y += step;
            s.musicSlider = SliderRow(panel, "Music Volume", "Music volume", y, rowH, 0f, 1f, 0.7f, "70%", out s.musicValue);
            y += step;

            RectTransform quality = At(UiKit.Rect("Quality", panel), 36f, y, 928f, 92f);
            Txt("Label", quality, "Quality", 26, 24f, 0f, 260f, rowH, TextAnchor.MiddleLeft, UiKit.TextMain);
            string[] tiers = { "Auto", "Low", "Medium", "High", "Ultra" };
            s.qualityButtons = new Button[tiers.Length];
            s.qualityImages = new Image[tiers.Length];
            for (int i = 0; i < tiers.Length; i++)
            {
                s.qualityButtons[i] = Btn(tiers[i], quality, tiers[i], 290f + i * 124f, 4f, 116f, 50f, i == 0 ? s.qualityOnColor : s.qualityOffColor, 23);
                s.qualityImages[i] = (Image)s.qualityButtons[i].targetGraphic;
            }
            s.qualityInfo = Fit(Txt("Running", quality, "Auto uses High on this device, drawn at 100% resolution", 19, 24f, 60f, 880f, 28f,
                TextAnchor.MiddleRight, UiKit.TextDim), 12);
            y += 98f;

            s.resolutionSlider = SliderRow(panel, "Resolution", "Highest resolution", y, rowH, 0.5f, 1f, 1f, "100%", out s.resolutionValue);
            y += step;
            s.steadyToggle = ToggleHalf(panel, "Steady Frame Rate", "Steady frame rate", 36f, y, rowH, true);
            s.invertYToggle = ToggleHalf(panel, "Invert Y", "Invert Y axis", 506f, y, rowH, false);
            y += step;
            s.unlockToggle = ToggleRow(panel, "Unlock Everything", "Unlock everything (testing)", y, rowH, true);
            y += step;

            if (withReset)
            {
                RectTransform normal = At(UiKit.Rect("Reset Progress", panel), 36f, y, 928f, rowH);
                Txt("Label", normal, "Progress", 26, 24f, 0f, 380f, rowH, TextAnchor.MiddleLeft, UiKit.TextMain);
                s.resetButton = Btn("Reset", normal, "Reset progress", 410f, 2f, 486f, 54f, ButtonDanger, 24);
                s.resetNormal = normal.gameObject;

                RectTransform confirm = At(UiKit.Rect("Reset Confirm", panel), 36f, y, 928f, rowH);
                Fit(Txt("Question", confirm, "Erase coins, level, perks and records?", 24, 24f, 0f, 370f, rowH, TextAnchor.MiddleLeft, UiKit.Bad, true), 16);
                s.confirmYesButton = Btn("Yes", confirm, "Yes, erase it", 410f, 2f, 236f, 54f, ButtonDanger, 24);
                s.confirmNoButton = Btn("No", confirm, "No, keep it", 660f, 2f, 236f, 54f, ButtonDark, 24);
                s.confirmRoot = confirm.gameObject;
                confirm.gameObject.SetActive(false);
                y += step;
                s.statusText = Txt("Status", panel, "", 20, 60f, y - 4f, 880f, 26f, TextAnchor.MiddleCenter, UiKit.Good);
            }

            s.backButton = Btn("Back", panel, "BACK", 340f, height - 78f, 320f, 58f, ButtonAccent, 28);

            // Keyboard / gamepad: one column, with the quality buttons and the two small toggles as rows in it.
            // Left / right on a slider moves it.
            Button auto = s.qualityButtons[0];
            Nav(s.sensitivitySlider, s.backButton, s.fovSlider);
            Nav(s.fovSlider, s.sensitivitySlider, s.volumeSlider);
            Nav(s.volumeSlider, s.fovSlider, s.musicSlider);
            Nav(s.musicSlider, s.volumeSlider, auto);
            for (int i = 0; i < tiers.Length; i++)
                Nav(s.qualityButtons[i], s.musicSlider, s.resolutionSlider, i > 0 ? s.qualityButtons[i - 1] : null,
                    i + 1 < tiers.Length ? s.qualityButtons[i + 1] : null);
            Nav(s.resolutionSlider, auto, s.steadyToggle);
            Nav(s.steadyToggle, s.resolutionSlider, s.unlockToggle, null, s.invertYToggle);
            Nav(s.invertYToggle, s.resolutionSlider, s.unlockToggle, s.steadyToggle, null);
            if (withReset)
            {
                Nav(s.unlockToggle, s.steadyToggle, s.resetButton);
                Nav(s.resetButton, s.unlockToggle, s.backButton);
                Nav(s.confirmYesButton, null, s.backButton, null, s.confirmNoButton);
                Nav(s.confirmNoButton, null, s.backButton, s.confirmYesButton, null);
                // Back stays on automatic navigation: "up" must find the reset button or the confirm buttons, whichever is there.
            }
            else
            {
                Nav(s.unlockToggle, s.steadyToggle, s.backButton);
                Nav(s.backButton, s.unlockToggle, s.sensitivitySlider);
            }

            s.screen = Finish(root, panel, new Vector2(0f, -40f), s.sensitivitySlider, false);
            return s;
        }

        /// <summary>Toggle that takes half a row: the box first, then the label.</summary>
        Toggle ToggleHalf(RectTransform panel, string name, string label, float x, float y, float h, bool value)
        {
            Toggle toggle = ToggleRow(panel, name, label, y, h, value);
            At((RectTransform)toggle.transform, x, y, 458f, h);
            At((RectTransform)toggle.targetGraphic.transform, 24f, (h - 44f) * 0.5f, 44f, 44f);
            Text text = LabelOf(toggle);
            if (text != null) At(text.rectTransform, 84f, 0f, 360f, h);
            return toggle;
        }

        Slider SliderRow(RectTransform panel, string name, string label, float y, float h, float min, float max, float value, string shown, out Text valueText)
        {
            RectTransform row = At(UiKit.Rect(name, panel), 36f, y, 928f, h);
            Image glow = Box("Focus", row, RowFocusColor, ButtonRadius, false);
            UiKit.Stretch(glow.rectTransform);
            glow.enabled = false;
            Txt("Label", row, label, 26, 24f, 0f, 380f, h, TextAnchor.MiddleLeft, UiKit.TextMain);
            Slider slider = UiKit.Slider("Slider", row, min, max, value, new Vector2(380f, 44f));
            At((RectTransform)slider.transform, 410f, (h - 44f) * 0.5f, 380f, 44f);
            // A thicker track than the kit's default: easier to hit and to read.
            var track = slider.transform.Find("Background") as RectTransform;
            if (track != null)
            {
                UiKit.Stretch(track, 0f, 15f, 0f, 15f);
                var img = track.GetComponent<Image>();
                if (img != null) img.color = new Color(1f, 1f, 1f, 0.20f);
            }
            var handle = slider.handleRect;
            if (handle != null) handle.sizeDelta = new Vector2(34f, -10f);
            var knob = slider.targetGraphic as Image;
            if (knob != null) knob.sprite = disc;
            valueText = Txt("Value", row, shown, 26, 806f, 0f, 100f, h, TextAnchor.MiddleRight, UiKit.Gold, true);
            Fx(slider, glow, 1f, 0f);
            return slider;
        }

        Toggle ToggleRow(RectTransform panel, string name, string label, float y, float h, bool value)
        {
            Toggle toggle = UiKit.Toggle(name, panel, label, value);
            var row = At((RectTransform)toggle.transform, 36f, y, 928f, h);
            Image hit = row.gameObject.AddComponent<Image>();      // the whole row is clickable
            hit.color = Color.clear;
            hit.raycastTarget = true;
            Image glow = Box("Focus", row, RowFocusColor, ButtonRadius, false);
            UiKit.Stretch(glow.rectTransform);
            glow.transform.SetAsFirstSibling();
            glow.enabled = false;
            var box = (Image)toggle.targetGraphic;
            box.sprite = round;
            box.pixelsPerUnitMultiplier = RoundBorder / 10f;
            box.color = new Color(1f, 1f, 1f, 0.24f);
            At(box.rectTransform, 410f, (h - 44f) * 0.5f, 44f, 44f);
            Text text = LabelOf(toggle);
            if (text != null)
            {
                At(text.rectTransform, 24f, 0f, 380f, h);
                text.fontSize = 26;
            }
            Fx(toggle, glow, 1f, 0f);
            return toggle;
        }

        // ================================================ shop ================================================

        ShopScreen BuildShop(SceneContext ctx)
        {
            RectTransform root = ScreenRoot(ctx, "Shop");
            Backdrop(root);
            const float width = 1480f, height = 870f;
            RectTransform panel = Window(root, width, height);
            var shop = root.gameObject.AddComponent<ShopScreen>();

            Txt("Title", panel, "SHOP", 54, 56f, 28f, 400f, 66f, TextAnchor.MiddleLeft, UiKit.TextMain, true);
            Txt("Subtitle", panel, "Perks are yours for good. Two can be equipped at a time.", 24, 56f, 92f, 800f, 32f, TextAnchor.MiddleLeft, UiKit.TextDim);
            shop.coinsText = Fit(Txt("Coins", panel, "0", 46, 1080f, 30f, 280f, 60f, TextAnchor.MiddleRight, UiKit.Gold, true), 24);
            CoinIcon(panel, 1374f, 35f, 50f);
            shop.equippedText = Txt("Equipped", panel, "0/2 equipped", 26, 1080f, 92f, 344f, 34f, TextAnchor.MiddleRight, UiKit.TextDim, true);

            int count = ShopScreen.PerkCount;
            const float cardW = 440f, cardH = 286f, gap = 24f;
            shop.cards = new ShopPerkCard[count];
            shop.perkIcons = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                var perk = (PerkId)i;
                shop.perkIcons[i] = UiKit.Icon("perk_" + perk);
                float x = 56f + (i % 3) * (cardW + gap), y = 148f + (i / 3) * (cardH + gap);
                shop.cards[i] = PerkCard(panel, perk, shop.perkIcons[i], x, y, cardW, cardH);
            }

            shop.messageText = Txt("Message", panel, "", 26, 56f, 752f, 1368f, 36f, TextAnchor.MiddleCenter, UiKit.Gold, true);
            shop.backButton = Btn("Back", panel, "BACK", 580f, 792f, 320f, 60f, ButtonAccent, 28);

            for (int i = 0; i < count; i++)
            {
                int col = i % 3, row = i / 3;
                Selectable up = row > 0 ? shop.cards[i - 3].actionButton : shop.backButton;
                Selectable down = row == 0 && i + 3 < count ? shop.cards[i + 3].actionButton : shop.backButton;
                Nav(shop.cards[i].actionButton, up, down, col > 0 ? shop.cards[i - 1].actionButton : null,
                    col < 2 && i + 1 < count ? shop.cards[i + 1].actionButton : null);
            }
            Nav(shop.backButton, shop.cards[4].actionButton, shop.cards[1].actionButton);

            shop.screen = Finish(root, panel, new Vector2(0f, -40f), shop.cards[0].actionButton, false);
            return shop;
        }

        ShopPerkCard PerkCard(RectTransform panel, PerkId perk, Sprite icon, float x, float y, float w, float h)
        {
            string label = ObjectNames.NicifyVariableName(perk.ToString());
            RectTransform root = At(UiKit.Rect(label, panel), x, y, w, h);
            var card = root.gameObject.AddComponent<ShopPerkCard>();
            card.perk = perk;
            RectTransform body = UiKit.Rect("Body", root);
            UiKit.Stretch(body);
            card.body = body;
            Image back = Box("Back", body, TileColor, 20f, false);
            UiKit.Stretch(back.rectTransform);

            Image iconBack = UiKit.Image("Icon Back", body, disc, new Color(0.50f, 0.22f, 0.72f, 0.55f));
            At(iconBack.rectTransform, 24f, 22f, 84f, 84f);
            card.monogram = Txt("Monogram", body, label.Substring(0, 1), 46, 24f, 22f, 84f, 84f, TextAnchor.MiddleCenter, UiKit.TextMain, true);
            card.monogram.enabled = icon == null;
            card.icon = UiKit.Image("Icon", body, icon, Color.white);
            card.icon.preserveAspect = true;
            card.icon.enabled = icon != null;
            At(card.icon.rectTransform, 34f, 32f, 64f, 64f);

            card.nameText = Fit(Txt("Name", body, label, 32, 126f, 24f, w - 146f, 42f, TextAnchor.MiddleLeft, UiKit.TextMain, true), 20);
            card.statusText = Fit(Txt("Status", body, "price", 24, 126f, 66f, w - 146f, 34f, TextAnchor.MiddleLeft, UiKit.Gold, true), 15);
            card.descriptionText = Fit(Txt("Description", body, "What the perk does.", 23, 24f, 122f, w - 48f, 76f, TextAnchor.UpperLeft, UiKit.TextDim), 16);
            card.actionButton = Btn("Action", body, "BUY", 24f, h - 76f, w - 48f, 54f, ButtonDark, 25);
            card.actionImage = (Image)card.actionButton.targetGraphic;
            card.actionLabel = LabelOf(card.actionButton);

            card.equippedBadge = Pill("Equipped Badge", body, "EQUIPPED", w - 152f, -14f, 132f, 30f, UiKit.Good, new Color(0.03f, 0.14f, 0.05f, 1f), 17).gameObject;
            card.equippedBadge.SetActive(false);
            return card;
        }

        // ================================================ stats ================================================

        StatsScreen BuildStats(SceneContext ctx)
        {
            RectTransform root = ScreenRoot(ctx, "Stats");
            Backdrop(root);
            const float width = 1480f, height = 870f;
            RectTransform panel = Window(root, width, height);
            var stats = root.gameObject.AddComponent<StatsScreen>();
            Txt("Title", panel, "STATS", 54, 56f, 28f, 600f, 66f, TextAnchor.MiddleLeft, UiKit.TextMain, true);

            // Records: 2 x 3 tiles on the left.
            const float tileW = 268f, tileH = 138f, gx = 24f, gy = 20f, x0 = 56f, y0 = 124f;
            stats.bestWaveText = Tile(panel, "Best Wave", "BEST WAVE", x0, y0, tileW, tileH, UiKit.Gold);
            stats.dailyBestText = Tile(panel, "Daily Best", "TODAY'S DAILY BEST", x0 + tileW + gx, y0, tileW, tileH, UiKit.Gold);
            stats.potionsText = Tile(panel, "Potions Survived", "POTIONS SURVIVED", x0, y0 + tileH + gy, tileW, tileH, UiKit.Good);
            stats.coinsBankedText = Tile(panel, "Coins Banked", "COINS BANKED", x0 + tileW + gx, y0 + tileH + gy, tileW, tileH, UiKit.Gold);
            stats.runsText = Tile(panel, "Runs", "RUNS", x0, y0 + (tileH + gy) * 2f, tileW, tileH, UiKit.TextMain);
            stats.deathsText = Tile(panel, "Deaths", "DEATHS", x0 + tileW + gx, y0 + (tileH + gy) * 2f, tileW, tileH, UiKit.Bad);
            stats.summaryText = Fit(Txt("Summary", panel, "No runs yet. The giant is waiting.", 24, x0 + 4f, 606f, 552f, 140f, TextAnchor.UpperLeft, UiKit.TextDim), 17);

            // One row per potion on the right.
            const float tx = 656f, tw = 768f;
            Txt("Head Potion", panel, "POTION", 19, tx + 76f, 92f, 300f, 28f, TextAnchor.MiddleLeft, UiKit.TextDim, true);
            Txt("Head Survived", panel, "SURVIVED", 19, tx + 500f, 92f, 130f, 28f, TextAnchor.MiddleCenter, UiKit.TextDim, true);
            Txt("Head Deaths", panel, "DEATHS", 19, tx + 634f, 92f, 120f, 28f, TextAnchor.MiddleCenter, UiKit.TextDim, true);
            const float rowH = 70f, rowStep = 78f;
            stats.rows = new StatsPotionRow[PotionCatalog.Count];
            for (int i = 0; i < PotionCatalog.Count; i++)
            {
                var type = (PotionType)i;
                RectTransform rowRt = At(UiKit.Rect(PotionCatalog.Name(type), panel), tx, 124f + i * rowStep, tw, rowH);
                Image back = Box("Back", rowRt, TileColor, 14f, false);
                UiKit.Stretch(back.rectTransform);
                var row = rowRt.gameObject.AddComponent<StatsPotionRow>();
                row.type = type;
                PotionDefinition def = ctx.database != null ? ctx.database.Potion(type) : null;
                Sprite icon = def != null ? def.icon : null;
                row.swatch = UiKit.Image("Swatch", rowRt, disc, PotionCatalog.Color(type));
                At(row.swatch.rectTransform, 16f, 13f, 44f, 44f);
                row.swatch.enabled = icon == null;
                row.icon = UiKit.Image("Icon", rowRt, icon, Color.white);
                row.icon.preserveAspect = true;
                row.icon.enabled = icon != null;
                At(row.icon.rectTransform, 12f, 9f, 52f, 52f);
                row.nameText = Fit(Txt("Name", rowRt, PotionCatalog.Name(type) + "  -  " + PotionCatalog.DisasterName(type), 24, 76f, 8f, 420f, 34f,
                    TextAnchor.MiddleLeft, UiKit.TextMain), 16);
                row.shareFill = Bar("Share", rowRt, 76f, 48f, 410f, 10f, PotionCatalog.Color(type), 1f);
                row.survivedText = Txt("Survived", rowRt, "0", 28, 500f, 0f, 130f, rowH, TextAnchor.MiddleCenter, UiKit.Good, true);
                row.deathsText = Txt("Deaths", rowRt, "0", 28, 634f, 0f, 120f, rowH, TextAnchor.MiddleCenter, UiKit.Bad, true);
                stats.rows[i] = row;
            }

            stats.backButton = Btn("Back", panel, "BACK", 580f, 784f, 320f, 62f, ButtonAccent, 28);
            Nav(stats.backButton, null, null);
            stats.screen = Finish(root, panel, new Vector2(0f, -40f), stats.backButton, false);
            return stats;
        }

        // ================================================ pause ================================================

        void BuildPause(SceneContext ctx, PauseMenu pause)
        {
            RectTransform root = ScreenRoot(ctx, "Pause");
            Backdrop(root);
            const float width = 660f, height = 560f;
            RectTransform panel = Window(root, width, height);
            Heading(panel, "PAUSED", width);
            pause.infoText = Fit(Txt("Info", panel, "Wave 1", 25, 40f, 128f, width - 80f, 36f, TextAnchor.MiddleCenter, UiKit.Gold, true), 16);

            // Resume covers the middle of the screen, where the unlocked cursor appears.
            const float x = 90f, w = 480f;
            pause.resumeButton = Btn("Resume", panel, "RESUME", x, 230f, w, 92f, ButtonAccent, 36);
            pause.settingsButton = Btn("Settings", panel, "SETTINGS", x, 340f, w, 68f, ButtonDark, 28);
            pause.quitButton = Btn("Quit To Menu", panel, "QUIT TO MENU", x, 426f, w, 92f, ButtonDanger, 28);
            pause.quitWarningText = SubLabel(pause.quitButton, "Warning", "unbanked coins are lost", new Color(1f, 0.80f, 0.72f, 1f));
            NavColumn(pause.resumeButton, pause.settingsButton, pause.quitButton);

            pause.screen = Finish(root, panel, new Vector2(0f, -30f), pause.resumeButton, false);
            pause.screen.fadeInTime = 0.14f;
            pause.screen.fadeOutTime = 0.08f;
        }

        // ================================================ end screen ================================================

        void BuildEndScreen(SceneContext ctx, EndScreen end)
        {
            RectTransform root = ScreenRoot(ctx, "EndScreen");
            end.backdrop = Backdrop(root);
            const float width = 1180f, height = 872f;
            RectTransform panel = Window(root, width, height);
            const float x0 = 60f, inner = width - 120f;

            end.titleText = Txt("Title", panel, "YOU DIED", 84, 0f, 20f, width, 100f, TextAnchor.MiddleCenter, UiKit.Bad, true);
            Shadowed(end.titleText, 3f);
            Pivot(end.titleText.rectTransform, new Vector2(0.5f, 0.5f));

            // What killed you, and the tip.
            end.killerSwatch = UiKit.Image("Killer Swatch", panel, disc, UiKit.Accent);
            At(end.killerSwatch.rectTransform, x0 + 6f, 136f, 60f, 60f);
            end.killerIcon = UiKit.Image("Killer Icon", panel, null, Color.white);
            end.killerIcon.preserveAspect = true;
            end.killerIcon.enabled = false;
            At(end.killerIcon.rectTransform, x0, 130f, 72f, 72f);
            end.causeText = Fit(Txt("Cause", panel, "Burned in the fire", 34, x0 + 92f, 124f, inner - 92f, 44f, TextAnchor.MiddleLeft, UiKit.TextMain, true), 20);
            end.tipText = Fit(Txt("Tip", panel, "Fire spreads through wood. Run for rock, water or a stone circle.", 25, x0 + 92f, 168f, inner - 92f, 38f,
                TextAnchor.MiddleLeft, UiKit.TextDim), 16);

            // Three tiles for the run, three for the money.
            const float gap = 20f, tileW = (inner - gap * 2f) / 3f, tileH = 118f;
            float x1 = x0 + tileW + gap, x2 = x0 + (tileW + gap) * 2f;
            end.waveText = Tile(panel, "Wave Reached", "WAVE REACHED", x0, 224f, tileW, tileH, UiKit.TextMain);
            end.potionsText = Tile(panel, "Potions Survived", "POTIONS SURVIVED", x1, 224f, tileW, tileH, UiKit.TextMain);
            end.timeText = Tile(panel, "Time", "TIME", x2, 224f, tileW, tileH, UiKit.TextMain);
            end.coinsKeptText = Tile(panel, "Coins Kept", "COINS KEPT", x0, 358f, tileW, tileH, UiKit.Gold);
            end.coinsKeptLabel = TileLabel(end.coinsKeptText);
            end.coinsLostText = Tile(panel, "Coins Lost", "LOST HALF", x1, 358f, tileW, tileH, UiKit.Bad);
            end.coinsLostLabel = TileLabel(end.coinsLostText);
            end.walletText = Tile(panel, "Your Coins", "YOUR COINS", x2, 358f, tileW, tileH, UiKit.TextMain);
            CoinIcon((RectTransform)end.walletText.transform.parent, 18f, 52f, 44f);

            end.bestBadge = Pill("New Best Wave", panel, "NEW BEST WAVE", 850f, 50f, 262f, 48f, UiKit.Gold, GoldDark, 25);
            end.bestBadge.localRotation = Quaternion.Euler(0f, 0f, -4f);
            end.bestBadge.gameObject.SetActive(false);

            // XP and unlocks.
            end.levelText = Txt("Level", panel, "LEVEL 1", 36, x0, 492f, 230f, 48f, TextAnchor.MiddleLeft, UiKit.TextMain, true);
            Pivot(end.levelText.rectTransform, new Vector2(0f, 0.5f));
            end.levelUpBadge = Pill("Level Up", panel, "LEVEL UP!", x0 + 240f, 496f, 190f, 40f, UiKit.Gold, GoldDark, 23);
            end.levelUpBadge.gameObject.SetActive(false);
            end.xpGainedText = Txt("Xp Gained", panel, "+0 XP", 30, x0 + inner - 400f, 492f, 400f, 48f, TextAnchor.MiddleRight, new Color(0.84f, 0.62f, 1f, 1f), true);
            end.xpFill = Bar("Xp Bar", panel, x0, 546f, inner, 30f, end.xpColor, 0.4f);
            end.nextUnlockText = Fit(Txt("Next Unlock", panel, "Next unlock: -", 25, x0, 582f, inner, 36f, TextAnchor.MiddleLeft, UiKit.TextDim), 16);

            const int rows = 4;
            end.unlockRows = new RectTransform[rows];
            end.unlockTexts = new Text[rows];
            const float uw = (inner - gap) * 0.5f;
            for (int i = 0; i < rows; i++)
            {
                RectTransform row = Pill("Unlock " + (i + 1), panel, "New potion", x0 + (i % 2) * (uw + gap), 626f + (i / 2) * 50f, uw, 42f,
                    new Color(0.50f, 0.22f, 0.72f, 0.85f), UiKit.TextMain, 23);
                end.unlockRows[i] = row;
                end.unlockTexts[i] = row.GetComponentInChildren<Text>(true);
                row.gameObject.SetActive(false);
            }

            end.dailyText = Txt("Daily Run", panel, "DAILY RUN  -  today's best: wave 1", 24, x0, 728f, inner, 34f, TextAnchor.MiddleCenter, UiKit.Gold, true);
            end.dailyRow = end.dailyText.gameObject;
            end.dailyRow.SetActive(false);

            end.runAgainButton = Btn("Run Again", panel, "RUN AGAIN", x0, 768f, 680f, 78f, ButtonAccent, 38);
            end.mainMenuButton = Btn("Main Menu", panel, "MAIN MENU", x0 + 700f, 768f, inner - 700f, 78f, ButtonDark, 28);
            Nav(end.runAgainButton, null, null, end.mainMenuButton, end.mainMenuButton);
            Nav(end.mainMenuButton, null, null, end.runAgainButton, end.runAgainButton);

            end.screen = Finish(root, panel, new Vector2(0f, -70f), end.runAgainButton, false);
            end.screen.fadeInTime = 0.3f;
        }

        // ================================================ building blocks ================================================

        /// <summary>Full-screen root of one screen under the main canvas.</summary>
        static RectTransform ScreenRoot(SceneContext ctx, string name)
        {
            RectTransform root = UiKit.Rect(name, ctx.canvas.transform);
            UiKit.Stretch(root);
            UiKit.Group(root.gameObject);
            return root;
        }

        /// <summary>Adds the MenuScreen (fade, slide, focus) and saves the screen active or inactive.</summary>
        static MenuScreen Finish(RectTransform root, RectTransform slide, Vector2 slideOffset, Selectable first, bool active)
        {
            var screen = root.gameObject.AddComponent<MenuScreen>();
            screen.group = UiKit.Group(root.gameObject);
            screen.slideTarget = slide;
            screen.slideOffset = slideOffset;
            screen.firstSelected = first;
            root.gameObject.SetActive(active);
            return screen;
        }

        /// <summary>Full-screen dim that also swallows clicks meant for whatever is behind.</summary>
        static Image Backdrop(RectTransform root)
        {
            Image img = UiKit.Image("Backdrop", root, null, BackdropColor, true);
            UiKit.Stretch(img.rectTransform, -4f, -4f, -4f, -4f);
            return img;
        }

        /// <summary>Centred rounded panel with a soft shadow. Content goes straight into the returned rect.</summary>
        RectTransform Window(RectTransform root, float w, float h)
        {
            RectTransform panel = UiKit.Rect("Panel", root);
            UiKit.Place(panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h));
            PanelBack(panel);
            return panel;
        }

        void PanelBack(RectTransform panel)
        {
            Image soft = UiKit.Image("Shadow", panel, shadow, new Color(0f, 0f, 0f, 0.55f));
            soft.type = Image.Type.Sliced;
            UiKit.Stretch(soft.rectTransform, -26f, -18f, -26f, -34f);
            Image back = Box("Back", panel, PanelColor, PanelRadius, true);
            UiKit.Stretch(back.rectTransform);
            Image edge = UiKit.Image("Edge", panel, ring, new Color(0.72f, 0.45f, 0.95f, 0.30f));
            edge.type = Image.Type.Sliced;
            edge.pixelsPerUnitMultiplier = RoundBorder / PanelRadius;
            UiKit.Stretch(edge.rectTransform);
        }

        void Heading(RectTransform panel, string text, float width)
        {
            Txt("Title", panel, text, 56, 0f, 30f, width, 70f, TextAnchor.MiddleCenter, UiKit.TextMain, true);
            Image line = Box("Underline", panel, UiKit.Accent, 3f, false);
            At(line.rectTransform, width * 0.5f - 60f, 106f, 120f, 6f);
        }

        /// <summary>Rounded rectangle with a given corner radius (9-sliced generated sprite).</summary>
        Image Box(string name, Transform parent, Color color, float radius, bool raycast)
        {
            Image img = UiKit.Image(name, parent, round, color, raycast);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = RoundBorder / Mathf.Max(1f, radius);
            return img;
        }

        /// <summary>Label + big value on a soft tile. Returns the value text.</summary>
        Text Tile(RectTransform panel, string name, string label, float x, float y, float w, float h, Color valueColor)
        {
            RectTransform tile = At(UiKit.Rect(name, panel), x, y, w, h);
            Image back = Box("Back", tile, TileColor, 18f, false);
            UiKit.Stretch(back.rectTransform);
            Fit(Txt("Label", tile, label, 19, 14f, 12f, w - 28f, 28f, TextAnchor.MiddleCenter, UiKit.TextDim, true), 13);
            Text value = Fit(Txt("Value", tile, "0", 52, 14f, 40f, w - 28f, h - 50f, TextAnchor.MiddleCenter, valueColor, true), 22);
            Pivot(value.rectTransform, new Vector2(0.5f, 0.5f));
            return value;
        }

        static Text TileLabel(Text value)
        {
            Transform label = value.transform.parent.Find("Label");
            return label != null ? label.GetComponent<Text>() : null;
        }

        /// <summary>Small filled badge with centred text. Pivot in the middle so it pops from its centre.</summary>
        RectTransform Pill(string name, Transform parent, string text, float x, float y, float w, float h, Color color, Color textColor, int size)
        {
            Image img = Box(name, parent, color, h * 0.5f, false);
            RectTransform rt = At(img.rectTransform, x, y, w, h);
            Pivot(rt, new Vector2(0.5f, 0.5f));
            Text t = UiKit.Label("Label", rt, text, size, TextAnchor.MiddleCenter, textColor, FontStyle.Bold);
            UiKit.Stretch(t.rectTransform, 12f, 2f, 12f, 2f);
            Fit(t, 12);
            return rt;
        }

        /// <summary>Progress bar. Returns the fill image: drive it with fillAmount.</summary>
        Image Bar(string name, Transform parent, float x, float y, float w, float h, Color color, float amount = 0.3f)
        {
            Image back = Box(name, parent, new Color(1f, 1f, 1f, 0.12f), Mathf.Min(8f, h * 0.5f), false);
            At(back.rectTransform, x, y, w, h);
            Image fill = UiKit.Image("Fill", back.transform, white, color);
            float inset = h > 16f ? 4f : 1f;
            UiKit.Stretch(fill.rectTransform, inset, inset, inset, inset);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = amount;
            return fill;
        }

        void CoinIcon(Transform parent, float x, float y, float size)
        {
            Image img = UiKit.Image("Coin", parent, coin, Color.white);
            At(img.rectTransform, x, y, size, size);
        }

        static void Line(Transform parent, float x, float y, float w)
        {
            Image img = UiKit.Image("Line", parent, null, new Color(1f, 1f, 1f, 0.12f));
            At(img.rectTransform, x, y, w, 2f);
        }

        Button Btn(string name, Transform parent, string label, float x, float y, float w, float h, Color color, int fontSize)
        {
            Button b = UiKit.Button(name, parent, label, new Vector2(w, h), color, fontSize);
            var img = (Image)b.targetGraphic;
            img.sprite = round;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = RoundBorder / ButtonRadius;
            // Scale from the centre on hover.
            At((RectTransform)b.transform, x, y, w, h);
            Pivot((RectTransform)b.transform, new Vector2(0.5f, 0.5f));
            Text text = LabelOf(b);
            if (text != null) Fit(text, 14);

            Image focus = UiKit.Image("Focus", b.transform, ring, FocusColor);
            focus.type = Image.Type.Sliced;
            focus.pixelsPerUnitMultiplier = RoundBorder / (ButtonRadius + 5f);
            UiKit.Stretch(focus.rectTransform, -5f, -5f, -5f, -5f);
            focus.enabled = false;
            Fx(b, focus, w > 420f ? 1.025f : 1.045f, 0.06f);
            return b;
        }

        static void Fx(Selectable s, Graphic frame, float hoverScale, float punch)
        {
            var fx = s.gameObject.AddComponent<UiButtonFx>();
            fx.target = (RectTransform)s.transform;
            fx.selectionFrame = frame;
            fx.hoverScale = hoverScale;
            fx.pressPunch = punch;
        }

        /// <summary>Second, smaller line on a button; moves the main label up to make room.</summary>
        static Text SubLabel(Button b, string name, string text, Color color)
        {
            Text main = LabelOf(b);
            if (main != null) UiKit.Stretch(main.rectTransform, 12f, 10f, 12f, 38f);
            Text sub = UiKit.Label(name, b.transform, text, 20, TextAnchor.MiddleCenter, color);
            RectTransform rt = sub.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 10f);
            rt.sizeDelta = new Vector2(-24f, 28f);
            return Fit(sub, 13);
        }

        static Text LabelOf(Component widget)
        {
            Transform t = widget.transform.Find("Label");
            return t != null ? t.GetComponent<Text>() : null;
        }

        static Text Txt(string name, Transform parent, string text, int size, float x, float y, float w, float h, TextAnchor align, Color color, bool bold = false)
        {
            Text t = UiKit.Label(name, parent, text, size, align, color, bold ? FontStyle.Bold : FontStyle.Normal);
            At(t.rectTransform, x, y, w, h);
            return t;
        }

        /// <summary>Shrinks the text to its box when it would not fit (long unlock names, big coin totals).</summary>
        static Text Fit(Text t, int minSize)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = Mathf.Min(minSize, t.fontSize);
            t.resizeTextMaxSize = t.fontSize;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        static void Shadowed(Text t, float distance)
        {
            var s = t.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0f, 0f, 0f, 0.75f);
            s.effectDistance = new Vector2(distance, -distance);
        }

        /// <summary>Places a rect by its top-left corner, y down.</summary>
        static RectTransform At(RectTransform rt, float x, float y, float w, float h)
        {
            var corner = new Vector2(0f, 1f);
            return UiKit.Place(rt, corner, corner, new Vector2(x, -y), new Vector2(w, h));
        }

        /// <summary>Changes the pivot without moving the rect.</summary>
        static void Pivot(RectTransform rt, Vector2 pivot)
        {
            Vector2 shift = Vector2.Scale(pivot - rt.pivot, rt.sizeDelta);
            rt.pivot = pivot;
            rt.anchoredPosition += shift;
        }

        static void Nav(Selectable s, Selectable up, Selectable down, Selectable left = null, Selectable right = null)
        {
            var n = new Navigation { mode = Navigation.Mode.Explicit };
            n.selectOnUp = up;
            n.selectOnDown = down;
            n.selectOnLeft = left;
            n.selectOnRight = right;
            s.navigation = n;
        }

        /// <summary>One vertical column that wraps around.</summary>
        static void NavColumn(params Selectable[] items)
        {
            for (int i = 0; i < items.Length; i++)
                Nav(items[i], items[(i + items.Length - 1) % items.Length], items[(i + 1) % items.Length]);
        }

        // ================================================ generated sprites ================================================

        void MakeSprites(bool redraw)
        {
            round = MakeSprite("menu_round", 64, RoundBorder, RoundPixel, redraw);
            ring = MakeSprite("menu_ring", 64, RoundBorder, RingPixel, redraw);
            shadow = MakeSprite("menu_shadow", 96, ShadowBorder, ShadowPixel, redraw);
            white = MakeSprite("menu_white", 8, 0, WhitePixel, redraw);
            shade = MakeSprite("menu_shade", 64, 0, ShadePixel, redraw);
            coin = MakeSprite("menu_coin", 128, 0, CoinPixel, redraw);
            disc = MakeSprite("menu_disc", 128, 0, DiscPixel, redraw);
        }

        /// <summary>Icon from UiKit.MakeIcon plus a 9-slice border. Drawn once per build run (the Game scene builds first).</summary>
        static Sprite MakeSprite(string name, int size, int border, Func<float, float, Color> pixel, bool redraw)
        {
            Sprite sprite = redraw ? null : UiKit.Icon(name);
            if (sprite == null) sprite = UiKit.MakeIcon(name, size, pixel);
            string path = AssetDatabase.GetAssetPath(sprite);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return sprite;
            var slices = new Vector4(border, border, border, border);
            if (importer.spriteBorder != slices || importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.spriteBorder = slices;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
                sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }
            return sprite;
        }

        /// <summary>Signed distance in pixels to a rounded box centred in a size x size image (negative inside).</summary>
        static float RoundedBox(float u, float v, float size, float inset, float radius)
        {
            float half = size * 0.5f - inset;
            float qx = Mathf.Abs(u * size - size * 0.5f) - (half - radius);
            float qy = Mathf.Abs(v * size - size * 0.5f) - (half - radius);
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        static Color RoundPixel(float u, float v)
        {
            return new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - RoundedBox(u, v, 64f, 0f, RoundBorder)));
        }

        static Color RingPixel(float u, float v)
        {
            float d = RoundedBox(u, v, 64f, 0f, RoundBorder);
            float outer = Mathf.Clamp01(0.5f - d), hole = Mathf.Clamp01(0.5f - (d + 3.5f));
            return new Color(1f, 1f, 1f, outer - hole);
        }

        static Color ShadowPixel(float u, float v)
        {
            float a = 1f - Mathf.Clamp01((RoundedBox(u, v, 96f, 24f, 20f) + 6f) / 30f);
            return new Color(1f, 1f, 1f, a * a);
        }

        static Color WhitePixel(float u, float v) { return Color.white; }

        static Color DiscPixel(float u, float v) { return new Color(1f, 1f, 1f, UiKit.Disc(u, v, 0.5f, 0.5f, 0.49f)); }

        static Color ShadePixel(float u, float v)
        {
            float a = 1f - u;
            return new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
        }

        static Color CoinPixel(float u, float v)
        {
            float disc = UiKit.Disc(u, v, 0.5f, 0.5f, 0.48f);
            float face = UiKit.Disc(u, v, 0.5f, 0.5f, 0.38f);
            // A little bottle stamped on the face.
            float stamp = Mathf.Max(UiKit.Disc(u, v, 0.5f, 0.43f, 0.16f),
                Mathf.Max(UiKit.Box(u, v, 0.5f, 0.63f, 0.055f, 0.10f), UiKit.Box(u, v, 0.5f, 0.72f, 0.09f, 0.028f)));
            Color c = Color.Lerp(new Color(0.80f, 0.50f, 0.08f), new Color(1f, 0.80f, 0.25f), face);
            c = Color.Lerp(c, new Color(0.84f, 0.55f, 0.10f), stamp);
            float shine = Mathf.Clamp01((v - u) * 1.6f - 0.15f) * 0.35f * face * (1f - stamp);
            c = Color.Lerp(c, Color.white, shine);
            c.a = disc;
            return c;
        }
    }
}
