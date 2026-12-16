using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 500, Game scene. Builds the whole in-run HUD under HUD Canvas/HUD as saved scene objects (1920 x 1080
    /// reference), draws its icons into Assets/Game/Textures/Icons and wires the HUD components.
    ///
    /// Layout: compass and toasts top centre; wave, coins and the potion cards down the left side; weather and objective top right;
    /// health and stamina bottom left; subtitle, meters, phase banner and cash-out card stacked bottom centre.
    /// The middle of the screen stays clear. In the editor every part is visible with sample text; at runtime the parts
    /// hide themselves in Awake.
    /// </summary>
    public class HudPart : IScenePart
    {
        public int Order { get { return 500; } }
        public bool AppliesTo(SceneKind kind) { return kind == SceneKind.Game; }

        static readonly Vector2 TopLeft = new Vector2(0f, 1f), Top = new Vector2(0.5f, 1f), TopRight = new Vector2(1f, 1f);
        static readonly Vector2 Left = new Vector2(0f, 0.5f), Mid = new Vector2(0.5f, 0.5f), Right = new Vector2(1f, 0.5f);
        static readonly Vector2 BottomLeft = new Vector2(0f, 0f), Bottom = new Vector2(0.5f, 0f);

        static readonly Color Plate = new Color(0.07f, 0.06f, 0.10f, 0.78f);
        static readonly Color PlateSoft = new Color(0.07f, 0.06f, 0.10f, 0.60f);
        static readonly Color BarBack = new Color(0f, 0f, 0f, 0.60f);

        Icons art;
        readonly List<Canvas> layers = new List<Canvas>();

        public void Build(SceneContext ctx)
        {
            art = new Icons();
            art.Make(ctx);
            layers.Clear();

            // Its own canvas, below the menus: bigger than the menu scale because it is read in a hurry.
            Canvas canvas = UiKit.Canvas("HUD Canvas", ctx.ui, -10, 1.14f);
            RectTransform hud = UiKit.Stretch(UiKit.Rect("HUD", canvas.transform));
            CanvasGroup group = UiKit.Group(hud.gameObject);
            group.interactable = false;
            group.blocksRaycasts = false;
            var controller = hud.gameObject.AddComponent<HudController>();
            controller.group = group;

            BuildScreenFx(hud);
            BuildDamageDirection(hud);
            RefugeGuide guide = BuildRefugeGuide(hud, ctx.mainCamera);
            BuildRunPanel(hud);
            BuildWeatherPanel(hud);
            BuildCompass(hud, guide);
            BuildPotionCards(hud);
            BuildToasts(hud);
            BuildVitals(hud);
            BuildPhaseBanner(hud);
            BuildCashOut(hud);
            BuildSubtitle(hud);

            controller.layers = layers.ToArray();
        }

        // ------------------------------------------------ helpers ------------------------------------------------

        /// <summary>Nested canvas: what moves inside it does not rebuild the rest of the HUD.</summary>
        void Layer(RectTransform rt)
        {
            layers.Add(rt.gameObject.AddComponent<Canvas>());
        }

        static RectTransform Box(string name, Transform parent, Vector2 anchor, Vector2 pivot, float x, float y, float w, float h)
        {
            return UiKit.Place(UiKit.Rect(name, parent), anchor, pivot, new Vector2(x, y), new Vector2(w, h));
        }

        static Image PanelBox(string name, Transform parent, Color color, Vector2 anchor, Vector2 pivot, float x, float y, float w, float h)
        {
            Image img = UiKit.Panel(name, parent, color, false);
            UiKit.Place(img.rectTransform, anchor, pivot, new Vector2(x, y), new Vector2(w, h));
            return img;
        }

        static Image ImageBox(string name, Transform parent, Sprite sprite, Color color, Vector2 anchor, Vector2 pivot, float x, float y, float w, float h)
        {
            Image img = UiKit.Image(name, parent, sprite, color);
            UiKit.Place(img.rectTransform, anchor, pivot, new Vector2(x, y), new Vector2(w, h));
            return img;
        }

        /// <summary>Single-line label with a fixed box; text may overflow sideways instead of wrapping.</summary>
        static Text Line(string name, Transform parent, string text, int size, TextAnchor align, Color color, FontStyle style,
            Vector2 anchor, Vector2 pivot, float x, float y, float w, float h, bool outline = true)
        {
            Text t = UiKit.Label(name, parent, text, size, align, color, style, outline);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Place(t.rectTransform, anchor, pivot, new Vector2(x, y), new Vector2(w, h));
            return t;
        }

        /// <summary>Flat horizontal fill stretched into a parent with a margin.</summary>
        Image Fill(string name, Transform parent, Color color, float margin, float amount)
        {
            Image img = UiKit.Image(name, parent, art.bar, color);
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = 0;
            img.fillAmount = amount;
            UiKit.Stretch(img.rectTransform, margin, margin, margin, margin);
            return img;
        }

        // ------------------------------------------------ screen effects ------------------------------------------------

        void BuildScreenFx(Transform hud)
        {
            RectTransform root = UiKit.Stretch(UiKit.Rect("ScreenFx", hud));
            Layer(root);
            var fx = root.gameObject.AddComponent<ScreenFx>();
            fx.waterTint = FullScreen("Water Tint", root, null, new Color(0.04f, 0.30f, 0.58f));
            fx.waterEdge = FullScreen("Water Edge", root, art.vignette, new Color(0.01f, 0.10f, 0.30f));
            fx.acidTint = FullScreen("Acid Tint", root, null, new Color(0.38f, 0.85f, 0.16f));
            fx.acidEdge = FullScreen("Acid Edge", root, art.vignette, new Color(0.12f, 0.38f, 0.05f));
            fx.frost = FullScreen("Frost Edges", root, art.frost, Color.white);
            fx.lowHealthVignette = FullScreen("Low Health Heartbeat", root, art.vignette, new Color(0.62f, 0f, 0.03f));
            fx.damageVignette = FullScreen("Damage Vignette", root, art.vignette, new Color(0.95f, 0.06f, 0.06f));
        }

        static Image FullScreen(string name, Transform parent, Sprite sprite, Color color)
        {
            color.a = 0f;
            Image img = UiKit.Image(name, parent, sprite, color);
            UiKit.Stretch(img.rectTransform);
            img.enabled = false;   // ScreenFx switches it on while it is needed
            return img;
        }

        void BuildDamageDirection(Transform hud)
        {
            const int count = 4;
            RectTransform root = Box("Damage Direction", hud, Mid, Mid, 0f, 0f, 0f, 0f);
            Layer(root);
            var dir = root.gameObject.AddComponent<HudDamageDirection>();
            dir.pivots = new RectTransform[count];
            dir.arcs = new Image[count];
            for (int i = 0; i < count; i++)
            {
                RectTransform pivot = Box("Arc " + (i + 1), root, Mid, Mid, 0f, 0f, 0f, 0f);
                Image arc = ImageBox("Graphic", pivot, art.arc, new Color(1f, 0.16f, 0.12f, 0.9f), Mid, Mid,
                    0f, Icons.ArcBottom + Icons.ArcHeight * 0.5f, Icons.ArcWidth, Icons.ArcHeight);
                dir.pivots[i] = pivot;
                dir.arcs[i] = arc;
                pivot.gameObject.SetActive(false);
            }
        }

        // ------------------------------------------------ refuge guide ------------------------------------------------

        RefugeGuide BuildRefugeGuide(Transform hud, Camera camera)
        {
            RectTransform root = UiKit.Stretch(UiKit.Rect("Refuge Guide", hud));
            Layer(root);
            var guide = root.gameObject.AddComponent<RefugeGuide>();
            guide.worldCamera = camera;
            guide.area = root;

            RectTransform marker = Box("Marker", root, Mid, Mid, 420f, 60f, 64f, 64f);
            guide.marker = marker;
            guide.markerGroup = UiKit.Group(marker.gameObject);
            guide.arrowPivot = Box("Arrow Pivot", marker, Mid, Mid, 0f, 0f, 0f, 0f);
            ImageBox("Arrow", guide.arrowPivot, art.arrow, UiKit.Good, Mid, Mid, 0f, -45f, 28f, 28f);
            ImageBox("Disc", marker, art.disc, new Color(0.05f, 0.16f, 0.08f, 0.90f), Mid, Mid, 0f, 0f, 64f, 64f);
            ImageBox("Ring", marker, art.ring, UiKit.Good, Mid, Mid, 0f, 0f, 66f, 66f);
            guide.icon = ImageBox("Icon", marker, art.lookout, Color.white, Mid, Mid, 0f, 0f, 44f, 44f);
            guide.distance = Line("Distance", marker, "42 m", 24, TextAnchor.MiddleCenter, UiKit.TextMain, FontStyle.Bold, Mid, Mid, 0f, 68f, 140f, 28f);
            guide.label = Line("Label", marker, "LOOKOUT TOWER", 16, TextAnchor.MiddleCenter, UiKit.Good, FontStyle.Bold, Mid, Mid, 0f, 92f, 240f, 22f);
            guide.kindIcons = new[] { art.lookout, art.shelter, art.clearing, art.lookout };
            guide.marginTop = 230f;   // clear of the compass, the toasts and the marker's own text
            guide.marginLeft = 440f;  // clear of the potion cards

            Image safe = PanelBox("Safe Here", root, new Color(0.08f, 0.32f, 0.15f, 0.90f), Bottom, Mid, 0f, 300f, 320f, 48f);
            guide.safeGroup = UiKit.Group(safe.gameObject);
            guide.safePop = safe.rectTransform;
            ImageBox("Icon", safe.transform, art.shield, Color.white, Left, Left, 14f, 0f, 34f, 34f);
            Line("Label", safe.transform, "You are safe here", 24, TextAnchor.MiddleLeft, new Color(0.75f, 1f, 0.80f), FontStyle.Bold, Left, Left, 58f, 0f, 250f, 40f);
            return guide;
        }

        // ------------------------------------------------ top left: wave and coins ------------------------------------------------

        void BuildRunPanel(Transform hud)
        {
            Image panel = PanelBox("Run Panel", hud, Plate, TopLeft, TopLeft, 24f, -20f, 312f, 134f);
            Transform root = panel.transform;
            var run = panel.gameObject.AddComponent<HudRunPanel>();

            run.waveText = Line("Wave", root, "WAVE 1", 34, TextAnchor.MiddleLeft, UiKit.TextMain, FontStyle.Bold, TopLeft, Left, 18f, -28f, 270f, 40f);
            run.wavePop = run.waveText.rectTransform;

            RectTransform coins = Box("Coins", root, TopLeft, Left, 16f, -72f, 180f, 40f);
            run.coinsPop = coins;
            ImageBox("Icon", coins, art.coin, Color.white, Left, Left, 0f, 0f, 34f, 34f);
            run.coinsText = Line("Amount", coins, "120", 32, TextAnchor.MiddleLeft, UiKit.Gold, FontStyle.Bold, Left, Left, 42f, 0f, 120f, 40f);

            Image pill = PanelBox("Multiplier", root, new Color(0.42f, 0.18f, 0.62f, 0.95f), TopRight, Mid, -56f, -72f, 88f, 36f);
            run.multiplierPop = pill.rectTransform;
            run.multiplierText = Line("Value", pill.transform, "x1.75", 24, TextAnchor.MiddleCenter, UiKit.TextMain, FontStyle.Bold, Mid, Mid, 0f, 0f, 88f, 36f);

            run.bankedText = Line("Banked", root, "banked  340", 17, TextAnchor.MiddleLeft, UiKit.TextDim, FontStyle.Normal, TopLeft, Left, 20f, -113f, 270f, 22f);

            run.gainRect = Box("Gain", root, TopLeft, Left, 150f, -54f, 80f, 30f);
            run.gainGroup = UiKit.Group(run.gainRect.gameObject);
            run.gainText = Line("Amount", run.gainRect, "+30", 24, TextAnchor.MiddleLeft, UiKit.Good, FontStyle.Bold, Left, Left, 0f, 0f, 80f, 30f);
        }

        // ------------------------------------------------ top right: weather and objective ------------------------------------------------

        void BuildWeatherPanel(Transform hud)
        {
            RectTransform root = Box("Weather Panel", hud, TopRight, TopRight, -24f, -20f, 312f, 200f);
            var weather = root.gameObject.AddComponent<HudWeatherPanel>();

            Image now = PanelBox("Now", root, Plate, TopRight, TopRight, 0f, 0f, 312f, 60f);
            weather.weatherIcon = ImageBox("Icon", now.transform, art.weather[0], Color.white, Left, Mid, 38f, 0f, 50f, 50f);
            weather.weatherPop = weather.weatherIcon.rectTransform;
            Line("Caption", now.transform, "WEATHER", 14, TextAnchor.MiddleLeft, UiKit.TextDim, FontStyle.Bold, TopLeft, Left, 74f, -15f, 200f, 16f, false);
            weather.weatherName = Line("Name", now.transform, "Clear", 25, TextAnchor.MiddleLeft, UiKit.TextMain, FontStyle.Bold, TopLeft, Left, 74f, -38f, 220f, 30f);
            weather.weatherIcons = art.weather;

            Image next = PanelBox("Forecast", root, PlateSoft, TopRight, TopRight, 0f, -64f, 312f, 34f);
            weather.forecastGroup = UiKit.Group(next.gameObject);
            weather.forecastIcon = ImageBox("Icon", next.transform, art.weather[4], Color.white, Left, Mid, 38f, 0f, 28f, 28f);
            weather.forecastText = Line("Text", next.transform, "next: Storm in 12 s", 18, TextAnchor.MiddleLeft, UiKit.Gold, FontStyle.Normal, Left, Left, 74f, 0f, 230f, 26f);

            Image goal = PanelBox("Objective", root, Plate, TopRight, TopRight, 0f, -104f, 312f, 82f);
            weather.objectiveGroup = UiKit.Group(goal.gameObject);
            weather.objectiveIcon = ImageBox("State", goal.transform, art.star, weather.activeColor, Left, Mid, 34f, 2f, 38f, 38f);
            weather.objectivePop = weather.objectiveIcon.rectTransform;
            Line("Caption", goal.transform, "BONUS  +50% COINS", 14, TextAnchor.MiddleLeft, UiKit.Gold, FontStyle.Bold, TopLeft, Left, 64f, -14f, 230f, 16f, false);
            weather.objectiveText = UiKit.Label("Text", goal.transform, "Finish the wave above 50 HP", 17, TextAnchor.MiddleLeft, UiKit.TextMain, FontStyle.Normal, true);
            UiKit.Place(weather.objectiveText.rectTransform, TopLeft, TopLeft, new Vector2(64f, -23f), new Vector2(238f, 44f));
            Image progress = PanelBox("Progress", goal.transform, BarBack, BottomLeft, BottomLeft, 64f, 7f, 234f, 8f);
            weather.objectiveProgressRoot = progress.gameObject;
            weather.objectiveProgressFill = Fill("Fill", progress.transform, UiKit.Gold, 1f, 0.6f);
            weather.activeSprite = art.star;
            weather.completedSprite = art.tick;
            weather.failedSprite = art.cross;
        }

        // ------------------------------------------------ top centre: compass ------------------------------------------------

        void BuildCompass(Transform hud, RefugeGuide guide)
        {
            const float tapeW = 600f, tapeH = 40f, tapeTop = -34f;
            RectTransform root = Box("Compass", hud, Top, Top, 0f, -6f, 1040f, 108f);
            Layer(root);
            var compass = root.gameObject.AddComponent<CompassStrip>();
            compass.tapeHalfWidth = tapeW * 0.5f;
            compass.guide = guide;

            PanelBox("Backplate", root, Plate, Top, Top, 0f, tapeTop, tapeW + 12f, tapeH);
            RectTransform tape = Box("Tape", root, Top, Top, 0f, tapeTop, tapeW, tapeH);
            var mask = tape.gameObject.AddComponent<RectMask2D>();
            mask.softness = new Vector2Int(48, 0);

            int tickCount = Mathf.CeilToInt(tapeW / compass.pixelsPerDegree / compass.tickStepDeg) + 2;
            compass.ticks = new RectTransform[tickCount];
            for (int i = 0; i < tickCount; i++)
            {
                float a = -90f + i * compass.tickStepDeg;
                bool major = Mathf.RoundToInt(a) % 45 == 0;
                Image tick = ImageBox("Tick " + (i + 1), tape, null, new Color(1f, 1f, 1f, 0.55f), Bottom, Bottom,
                    a * compass.pixelsPerDegree, 2f, 2f, major ? compass.majorTickHeight : compass.minorTickHeight);
                compass.ticks[i] = tick.rectTransform;
            }

            // Preview positions as seen from the spawn point on the village side, facing the giant.
            var spawn = new Vector3(0f, 0f, -RegionMap.SpawnRadius);
            compass.regionMarkers = new RectTransform[RegionMap.RegionCount];
            compass.regionGroups = new CanvasGroup[RegionMap.RegionCount];
            for (int r = 0; r < RegionMap.RegionCount; r++)
            {
                var region = (Region)r;
                float x = HudUtil.Bearing(spawn, RegionMap.Direction(region) * compass.regionAnchorRadius) * compass.pixelsPerDegree;
                RectTransform rt = Box(RegionMap.DisplayName(region), tape, Mid, Mid, x, 4f, 120f, 28f);
                compass.regionMarkers[r] = rt;
                compass.regionGroups[r] = UiKit.Group(rt.gameObject);
                Line("Name", rt, RegionMap.DisplayName(region).ToUpperInvariant(), 18, TextAnchor.MiddleCenter,
                    Color.Lerp(RegionMap.Tint(region), Color.white, 0.25f), FontStyle.Bold, Mid, Mid, 0f, 0f, 120f, 28f);
            }

            ImageBox("Heading Needle", root, art.arrow, UiKit.Gold, Top, Mid, 0f, tapeTop + 3f, 18f, 18f);

            compass.giantMarker = Box("Giant", root, Top, Mid, 0f, tapeTop - tapeH * 0.5f, 34f, 34f);
            compass.giantGroup = UiKit.Group(compass.giantMarker.gameObject);
            ImageBox("Icon", compass.giantMarker, art.giant, Color.white, Mid, Mid, 0f, 0f, 36f, 36f);

            const int pins = 4;
            compass.potionMarkers = new RectTransform[pins];
            compass.potionGroups = new CanvasGroup[pins];
            compass.potionIcons = new Image[pins];
            compass.potionDistances = new Text[pins];
            for (int i = 0; i < pins; i++)
            {
                RectTransform pin = Box("Potion " + (i + 1), root, Top, Mid, 120f + i * 80f, tapeTop - tapeH - 15f, 26f, 28f);
                compass.potionMarkers[i] = pin;
                compass.potionGroups[i] = UiKit.Group(pin.gameObject);
                compass.potionIcons[i] = ImageBox("Icon", pin, art.flask, PotionCatalog.Color((PotionType)i), Mid, Mid, 0f, 0f, 28f, 28f);
                compass.potionDistances[i] = Line("Distance", pin, "60 m", 15, TextAnchor.MiddleLeft, UiKit.TextMain, FontStyle.Bold, Right, Left, 4f, 0f, 60f, 20f);
            }

            compass.refugeMarker = Box("Refuge", root, Top, Mid, -150f, tapeTop + 17f, 28f, 28f);
            compass.refugeGroup = UiKit.Group(compass.refugeMarker.gameObject);
            ImageBox("Icon", compass.refugeMarker, art.shield, Color.white, Mid, Mid, 0f, 0f, 30f, 30f);
            compass.refugeDistance = Line("Distance", compass.refugeMarker, "42 m", 16, TextAnchor.MiddleLeft, UiKit.Good, FontStyle.Bold, Right, Left, 4f, 0f, 70f, 20f);

            Image here = PanelBox("Region Here", root, Plate, Top, TopRight, -(tapeW * 0.5f + 12f), tapeTop, 138f, tapeH);
            compass.regionName = Line("Name", here.transform, "RING ROAD", 18, TextAnchor.MiddleCenter, UiKit.TextMain, FontStyle.Bold, Mid, Mid, 0f, 0f, 134f, 30f);

            Image height = PanelBox("Height", root, Plate, Top, TopLeft, tapeW * 0.5f + 12f, tapeTop, 138f, tapeH);
            Line("Caption", height.transform, "HEIGHT", 14, TextAnchor.MiddleLeft, UiKit.TextDim, FontStyle.Bold, Left, Left, 12f, 0f, 56f, 20f, false);
            compass.heightText = Line("Value", height.transform, "5 m", 20, TextAnchor.MiddleRight, UiKit.TextMain, FontStyle.Bold, Right, Right, -12f, 0f, 64f, 30f);
        }

        // ------------------------------------------------ left: potion cards, top centre: toasts ------------------------------------------------

        void BuildPotionCards(Transform hud)
        {
            const float w = 372f, h = 108f, gap = 10f;
            const int count = 4;
            RectTransform root = Box("Potion Cards", hud, TopLeft, TopLeft, 24f, -166f, w, (h + gap) * count);
            Layer(root);
            var row = root.gameObject.AddComponent<HudPotionCards>();
            row.cardHeight = h;
            row.gap = gap;
            row.unknownIcon = art.unknownPotion;
            row.fallbackIcon = art.flask;
            row.cards = new HudPotionCard[count];

            for (int i = 0; i < row.cards.Length; i++)
            {
                var sample = (PotionType)i;
                Color colour = PotionCatalog.Color(sample);
                Image plate = PanelBox("Potion Card " + (i + 1), root, UiKit.Ink, TopLeft, TopLeft, 0f, -i * (h + gap), w, h);
                var card = plate.gameObject.AddComponent<HudPotionCard>();
                row.cards[i] = card;
                card.root = plate.rectTransform;
                card.group = UiKit.Group(plate.gameObject);
                card.accent = PanelBox("Accent", plate.transform, colour, Left, Left, 3f, 0f, 7f, h - 8f);

                ImageBox("Ring Back", plate.transform, art.ring, new Color(1f, 1f, 1f, 0.14f), Left, Mid, 56f, 0f, 84f, 84f);
                card.ring = UiKit.Radial("Countdown Ring", plate.transform, 84f, colour);
                card.ring.sprite = art.ring;
                card.ring.fillClockwise = false;
                card.ring.fillAmount = 0.7f;
                UiKit.Place(card.ring.rectTransform, Left, Mid, new Vector2(56f, 0f), new Vector2(84f, 84f));
                card.icon = ImageBox("Icon", plate.transform, art.flask, colour, Left, Mid, 56f, 0f, 54f, 54f);

                card.title = Line("Disaster", plate.transform, PotionCatalog.DisasterName(sample).ToUpperInvariant(), 22, TextAnchor.MiddleLeft,
                    Color.Lerp(colour, Color.white, 0.35f), FontStyle.Bold, TopLeft, Left, 108f, -20f, 176f, 28f);
                card.title.horizontalOverflow = HorizontalWrapMode.Wrap;
                card.title.resizeTextForBestFit = true;
                card.title.resizeTextMinSize = 14;
                card.title.resizeTextMaxSize = 22;
                card.title.verticalOverflow = VerticalWrapMode.Truncate;
                card.target = Line("Target", plate.transform, "Target: Village", 16, TextAnchor.MiddleLeft, UiKit.TextDim, FontStyle.Bold, TopLeft, Left, 108f, -44f, 190f, 20f);
                card.phase = Line("Phase", plate.transform, "IMPACT IN", 14, TextAnchor.MiddleRight, UiKit.TextDim, FontStyle.Bold, TopRight, Right, -14f, -14f, 80f, 14f, false);
                card.timer = Line("Timer", plate.transform, "5 s", 26, TextAnchor.MiddleRight, UiKit.TextMain, FontStyle.Bold, TopRight, Right, -14f, -36f, 80f, 30f);
                card.advice = UiKit.Label("Advice", plate.transform, Refuge.Advice(sample), 17, TextAnchor.UpperLeft, UiKit.TextMain, FontStyle.Normal, true);
                UiKit.Place(card.advice.rectTransform, TopLeft, TopLeft, new Vector2(108f, -58f), new Vector2(w - 108f - 12f, 44f));
            }
        }

        void BuildToasts(Transform hud)
        {
            RectTransform root = Box("Toasts", hud, Top, Top, 0f, -124f, 760f, 124f);
            Layer(root);
            var toasts = root.gameObject.AddComponent<HudToasts>();
            toasts.entries = new HudToasts.Entry[3];
            for (int i = 0; i < toasts.entries.Length; i++)
            {
                Image pill = PanelBox("Toast " + (i + 1), root, Plate, Top, Top, 0f, -i * toasts.rowHeight, 360f, 35f);
                Text text = UiKit.Label("Text", pill.transform, "Water rising - climb!", 19, TextAnchor.MiddleCenter, UiKit.Gold, FontStyle.Bold, true);
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.Stretch(text.rectTransform, 8f, 0f, 8f, 0f);
                toasts.entries[i] = new HudToasts.Entry { rect = pill.rectTransform, group = UiKit.Group(pill.gameObject), text = text };
                if (i > 0) pill.gameObject.SetActive(false);   // one sample is enough in the editor
            }
        }

        // ------------------------------------------------ bottom: vitals and meters ------------------------------------------------

        void BuildVitals(Transform hud)
        {
            RectTransform root = UiKit.Stretch(UiKit.Rect("Vitals", hud));
            Layer(root);
            var vitals = root.gameObject.AddComponent<HudVitals>();

            Image health = PanelBox("Health", root, Plate, BottomLeft, BottomLeft, 24f, 50f, 392f, 50f);
            vitals.healthRoot = health.rectTransform;
            Image heart = ImageBox("Heart", health.transform, art.heart, Color.white, Left, Mid, 29f, 0f, 38f, 38f);
            vitals.heartIcon = heart.rectTransform;
            Image healthBar = PanelBox("Bar", health.transform, BarBack, Left, Left, 56f, 0f, 262f, 28f);
            vitals.healthGhost = Fill("Lost", healthBar.transform, new Color(1f, 0.92f, 0.80f, 0.75f), 3f, 1f);
            vitals.healthFill = Fill("Fill", healthBar.transform, UiKit.Good, 3f, 1f);
            vitals.healthFlash = UiKit.Image("Flash", healthBar.transform, null, new Color(1f, 1f, 1f, 0f));
            UiKit.Stretch(vitals.healthFlash.rectTransform, 3f, 3f, 3f, 3f);
            vitals.healthText = Line("Number", health.transform, "100", 28, TextAnchor.MiddleCenter, UiKit.TextMain, FontStyle.Bold, Right, Mid, -37f, 0f, 70f, 36f);

            RectTransform stamina = Box("Stamina", root, BottomLeft, BottomLeft, 24f, 22f, 392f, 24f);
            vitals.staminaGroup = UiKit.Group(stamina.gameObject);
            ImageBox("Bolt", stamina, art.bolt, Color.white, Left, Mid, 29f, 0f, 24f, 24f);
            Image staminaBar = PanelBox("Bar", stamina, new Color(0f, 0f, 0f, 0.70f), Left, Left, 56f, 0f, 262f, 14f);
            vitals.staminaFill = Fill("Fill", staminaBar.transform, vitals.staminaColor, 3f, 0.8f);

            Image breath = Meter("Breath", root, art.lungs, "BREATH", UiKit.Water, -vitals.meterSpacing, out vitals.breathLabel, out vitals.breathFill);
            vitals.breathRoot = breath.rectTransform;
            vitals.breathGroup = UiKit.Group(breath.gameObject);
            vitals.breathColor = UiKit.Water;
            Image cold = Meter("Cold", root, art.snowflake, "COLD", UiKit.Cold, vitals.meterSpacing, out vitals.coldLabel, out vitals.coldFill);
            vitals.coldRoot = cold.rectTransform;
            vitals.coldGroup = UiKit.Group(cold.gameObject);
            vitals.coldColor = UiKit.Cold;
        }

        Image Meter(string name, Transform parent, Sprite icon, string label, Color color, float x, out Text text, out Image fill)
        {
            Image plate = PanelBox(name, parent, Plate, Bottom, Mid, x, 126f, 296f, 44f);
            ImageBox("Icon", plate.transform, icon, Color.white, Left, Mid, 24f, 0f, 34f, 34f);
            text = Line("Label", plate.transform, label, 15, TextAnchor.MiddleLeft, color, FontStyle.Bold, TopLeft, Left, 50f, -13f, 200f, 18f);
            Image bar = PanelBox("Bar", plate.transform, BarBack, BottomLeft, BottomLeft, 50f, 7f, 232f, 14f);
            fill = Fill("Fill", bar.transform, color, 2f, 0.6f);
            return plate;
        }

        // ------------------------------------------------ bottom centre: banner, cash-out, subtitle ------------------------------------------------

        void BuildPhaseBanner(Transform hud)
        {
            Image plate = PanelBox("Phase Banner", hud, PlateSoft, Bottom, Mid, 0f, 206f, 540f, 88f);
            var banner = plate.gameObject.AddComponent<HudPhaseBanner>();
            banner.group = UiKit.Group(plate.gameObject);
            banner.title = Line("Title", plate.transform, "GET READY", 42, TextAnchor.MiddleCenter, banner.countdownColor, FontStyle.Bold, Mid, Mid, -24f, 12f, 320f, 50f);
            banner.number = Line("Number", plate.transform, "5", 46, TextAnchor.MiddleCenter, UiKit.TextMain, FontStyle.Bold, Mid, Mid, 130f, 12f, 120f, 50f);
            banner.subtitle = Line("Subtitle", plate.transform, "The giant is choosing a potion...", 19, TextAnchor.MiddleCenter, UiKit.TextMain, FontStyle.Normal, Mid, Mid, 0f, -26f, 520f, 24f);
        }

        void BuildCashOut(Transform hud)
        {
            RectTransform root = Box("Cash Out", hud, Bottom, Bottom, 0f, 262f, 660f, 132f);
            Layer(root);
            var cash = root.gameObject.AddComponent<CashOutPrompt>();
            cash.group = UiKit.Group(root.gameObject);

            Image card = PanelBox("Card", root, new Color(0.09f, 0.07f, 0.13f, 0.94f), Mid, Mid, 0f, 0f, 660f, 132f);
            cash.card = card.rectTransform;
            PanelBox("Accent", card.transform, UiKit.Gold, Top, Top, 0f, -3f, 648f, 4f);

            Image key = PanelBox("Key", card.transform, UiKit.Gold, Left, Mid, 62f, 8f, 80f, 80f);
            cash.keyCap = key.rectTransform;
            cash.keyText = UiKit.Label("Text", key.transform, "B", 46, TextAnchor.MiddleCenter, new Color(0.16f, 0.10f, 0.04f), FontStyle.Bold);
            cash.keyText.resizeTextForBestFit = true;
            cash.keyText.resizeTextMinSize = 18;
            cash.keyText.resizeTextMaxSize = 46;
            cash.keyText.verticalOverflow = VerticalWrapMode.Truncate;
            UiKit.Stretch(cash.keyText.rectTransform, 6f, 6f, 6f, 6f);

            cash.bankText = Line("Bank", card.transform, "BANK <color=#FFCC40>340 COINS</color> AND LEAVE", 30, TextAnchor.MiddleLeft, UiKit.TextMain, FontStyle.Bold, TopLeft, Left, 124f, -30f, 520f, 36f);
            cash.keepText = Line("Keep Going", card.transform, "or keep going: the next wave pays <color=#FFCC40>x2.00</color>", 21, TextAnchor.MiddleLeft, UiKit.TextMain, FontStyle.Normal, TopLeft, Left, 124f, -63f, 520f, 28f);
            cash.riskText = Line("Risk", card.transform, "Dying loses half of them (170)", 17, TextAnchor.MiddleLeft, new Color(1f, 0.62f, 0.55f), FontStyle.Normal, TopLeft, Left, 124f, -90f, 520f, 22f);

            Image bar = PanelBox("Time Left", card.transform, BarBack, Bottom, Bottom, 0f, 9f, 636f, 12f);
            cash.drainFill = Fill("Fill", bar.transform, cash.drainColor, 2f, 0.75f);
        }

        void BuildSubtitle(Transform hud)
        {
            RectTransform root = Box("Subtitles", hud, Bottom, Bottom, 0f, 40f, 1100f, 50f);
            Layer(root);
            var subtitle = root.gameObject.AddComponent<SubtitleBar>();
            Image plate = PanelBox("Plate", root, Plate, Bottom, Bottom, 0f, 0f, 470f, 46f);
            subtitle.plate = plate.rectTransform;
            subtitle.group = UiKit.Group(plate.gameObject);
            subtitle.speaker = Line("Speaker", plate.transform, "GIANT:", 23, TextAnchor.MiddleLeft, Color.Lerp(UiKit.Accent, Color.white, 0.25f), FontStyle.Bold, Left, Left, 26f, 0f, 84f, 40f);
            subtitle.line = UiKit.Label("Line", plate.transform, "Still standing? Try THIS.", 23, TextAnchor.MiddleLeft, UiKit.TextMain, FontStyle.Italic, true);
            UiKit.Place(subtitle.line.rectTransform, Left, Left, new Vector2(122f, 0f), new Vector2(320f, 40f));
        }

        // =====================================================================================================
        //  Icons: flat toon shapes with a dark outline, drawn from signed distances (negative = inside).
        // =====================================================================================================

        class Icons
        {
            // The damage arc's texture covers this rectangle above the pivot (canvas units).
            public const float ArcWidth = 290f, ArcHeight = 92f, ArcBottom = 170f;
            const float ArcRadius = 232f;

            public Sprite heart, bolt, coin, lungs, snowflake, shield, arrow;
            public Sprite lookout, shelter, clearing, giant, flask, unknownPotion;
            public Sprite star, tick, cross;
            public Sprite bar, disc, ring, vignette, frost, arc;
            public readonly Sprite[] weather = new Sprite[6];

            const float Outline = 0.045f;
            static readonly Color Dark = new Color(0.08f, 0.06f, 0.12f, 1f);
            static readonly Color Clear = new Color(0f, 0f, 0f, 0f);
            static readonly Color Stone = new Color(0.74f, 0.76f, 0.82f);
            static readonly Color StoneDark = new Color(0.50f, 0.52f, 0.60f);
            static readonly Color Wood = new Color(0.76f, 0.52f, 0.30f);
            static readonly Color Leaf = new Color(0.35f, 0.85f, 0.45f);

            static float px;   // one texel in uv units, for anti-aliasing

            static Sprite Make(string name, int size, System.Func<float, float, Color> pixel)
            {
                px = 1f / size;
                return UiKit.MakeIcon(name, size, pixel);
            }

            public void Make(SceneContext ctx)
            {
                heart = Make("heart", 64, Heart);
                bolt = Make("bolt", 64, Bolt);
                coin = Make("coin", 64, Coin);
                lungs = Make("lungs", 64, Lungs);
                snowflake = Make("snowflake", 64, Snowflake);
                shield = Make("shield", 64, Shield);
                arrow = Make("arrow", 64, Arrow);

                lookout = Make("hud_lookout", 64, Lookout);
                shelter = Make("hud_shelter", 64, Shelter);
                clearing = Make("hud_clearing", 64, Clearing);
                giant = Make("hud_giant", 64, Giant);
                flask = Make("hud_flask", 64, Flask);
                star = Make("hud_star", 64, Star);
                tick = Make("hud_tick", 64, Tick);
                cross = Make("hud_cross", 64, Cross);

                bar = Make("hud_bar", 16, Bar);
                disc = Make("hud_disc", 128, Disc);
                ring = Make("hud_ring", 128, Ring);
                vignette = Make("hud_vignette", 256, Vignette);
                frost = Make("hud_frost", 512, Frost);
                arc = Make("hud_damage_arc", 256, Arc);

                // Made by the progression and weather parts when they ran before this one; drawn here only if missing.
                unknownPotion = UiKit.Icon("potion_unknown");
                if (unknownPotion == null) unknownPotion = Make("potion_unknown", 128, UnknownPotion);
                for (int i = 0; i < weather.Length; i++)
                {
                    var kind = (WeatherKind)i;
                    string name = "weather_" + kind.ToString().ToLowerInvariant();
                    weather[i] = UiKit.Icon(name);
                    if (weather[i] == null)
                    {
                        WeatherState state = ctx.database != null ? ctx.database.Weather(kind) : null;
                        if (state != null) weather[i] = state.icon;
                    }
                    if (weather[i] == null) weather[i] = Make(name, 128, (u, v) => Weather(kind, u, v));
                }
            }

            // ---------------- compositing ----------------

            static float Cover(float d) { return Mathf.Clamp01(0.5f - d / (1.5f * px)); }

            static Color Over(Color under, Color c, float a)
            {
                a *= c.a;
                if (a <= 0f) return under;
                float keep = under.a * (1f - a);
                float outA = a + keep;
                return new Color((c.r * a + under.r * keep) / outA, (c.g * a + under.g * keep) / outA, (c.b * a + under.b * keep) / outA, outA);
            }

            /// <summary>Paints a shape with a dark outline around it.</summary>
            static Color Shape(Color under, Color fill, float d, float outline = Outline)
            {
                if (outline > 0f) under = Over(under, Dark, Cover(d - outline));
                return Over(under, fill, Cover(d));
            }

            // ---------------- distances ----------------

            static float Circle(float u, float v, float cx, float cy, float r)
            {
                return Mathf.Sqrt((u - cx) * (u - cx) + (v - cy) * (v - cy)) - r;
            }

            static float Rect(float u, float v, float cx, float cy, float hw, float hh, float round = 0f)
            {
                float dx = Mathf.Abs(u - cx) - hw + round, dy = Mathf.Abs(v - cy) - hh + round;
                float ox = Mathf.Max(dx, 0f), oy = Mathf.Max(dy, 0f);
                return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(dx, dy), 0f) - round;
            }

            static float Seg(float u, float v, float ax, float ay, float bx, float by, float r)
            {
                float pax = u - ax, pay = v - ay, bax = bx - ax, bay = by - ay;
                float h = Mathf.Clamp01((pax * bax + pay * bay) / (bax * bax + bay * bay));
                float dx = pax - bax * h, dy = pay - bay * h;
                return Mathf.Sqrt(dx * dx + dy * dy) - r;
            }

            /// <summary>Signed distance to a simple polygon given as x0, y0, x1, y1, ...</summary>
            static float Poly(float u, float v, float[] p)
            {
                int n = p.Length / 2;
                float d = float.MaxValue;
                bool inside = false;
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    float ax = p[i * 2], ay = p[i * 2 + 1], bx = p[j * 2], by = p[j * 2 + 1];
                    d = Mathf.Min(d, Seg(u, v, ax, ay, bx, by, 0f));
                    if ((ay > v) != (by > v) && u < (bx - ax) * (v - ay) / (by - ay) + ax) inside = !inside;
                }
                return inside ? -d : d;
            }

            static float Smooth(float a, float b, float x)
            {
                float t = Mathf.Clamp01((x - a) / (b - a));
                return t * t * (3f - 2f * t);
            }

            // ---------------- vitals ----------------

            static readonly float[] heartTip = { 0.187f, 0.53f, 0.50f, 0.15f, 0.813f, 0.53f, 0.50f, 0.64f };
            static Color Heart(float u, float v)
            {
                float d = Mathf.Min(Circle(u, v, 0.335f, 0.62f, 0.175f), Circle(u, v, 0.665f, 0.62f, 0.175f));
                d = Mathf.Min(d, Poly(u, v, heartTip));
                Color c = Shape(Clear, new Color(0.95f, 0.26f, 0.30f), d);
                return Over(c, new Color(1f, 0.75f, 0.76f), Cover(Circle(u, v, 0.30f, 0.67f, 0.055f)));
            }

            static readonly float[] boltShape = { 0.60f, 0.92f, 0.24f, 0.44f, 0.46f, 0.44f, 0.38f, 0.08f, 0.77f, 0.57f, 0.54f, 0.57f };
            static Color Bolt(float u, float v) { return Shape(Clear, new Color(1f, 0.84f, 0.28f), Poly(u, v, boltShape)); }

            static Color Coin(float u, float v)
            {
                Color c = Shape(Clear, new Color(0.96f, 0.68f, 0.14f), Circle(u, v, 0.5f, 0.5f, 0.39f));
                c = Over(c, new Color(1f, 0.86f, 0.36f), Cover(Circle(u, v, 0.5f, 0.5f, 0.30f)));
                c = Over(c, new Color(0.90f, 0.58f, 0.10f), Cover(Rect(u, v, 0.5f, 0.5f, 0.065f, 0.17f, 0.04f)));
                return Over(c, new Color(1f, 0.97f, 0.80f), Cover(Seg(u, v, 0.27f, 0.60f, 0.38f, 0.73f, 0.025f)));
            }

            static Color Lungs(float u, float v)
            {
                float pipe = Seg(u, v, 0.5f, 0.88f, 0.5f, 0.62f, 0.035f);
                pipe = Mathf.Min(pipe, Seg(u, v, 0.5f, 0.64f, 0.36f, 0.50f, 0.03f));
                pipe = Mathf.Min(pipe, Seg(u, v, 0.5f, 0.64f, 0.64f, 0.50f, 0.03f));
                float m = 0.5f + Mathf.Abs(u - 0.5f);   // both lobes by symmetry
                float lobe = Mathf.Min(Seg(m, v, 0.66f, 0.60f, 0.74f, 0.28f, 0.115f), Seg(m, v, 0.66f, 0.40f, 0.72f, 0.28f, 0.125f));
                Color c = Over(Clear, Dark, Cover(Mathf.Min(pipe, lobe) - Outline));
                c = Over(c, new Color(0.45f, 0.74f, 1f), Cover(lobe));
                return Over(c, new Color(0.88f, 0.95f, 1f), Cover(pipe));
            }

            static Color Snowflake(float u, float v)
            {
                float x = u - 0.5f, y = v - 0.5f;
                float r = Mathf.Sqrt(x * x + y * y);
                float a = Mathf.Repeat(Mathf.Atan2(x, y) * Mathf.Rad2Deg + 30f, 60f) - 30f;   // six-fold symmetry
                float ex = Mathf.Abs(r * Mathf.Sin(a * Mathf.Deg2Rad)), ey = r * Mathf.Cos(a * Mathf.Deg2Rad);
                float d = Seg(ex, ey, 0f, 0f, 0f, 0.40f, 0.032f);
                d = Mathf.Min(d, Seg(ex, ey, 0f, 0.22f, 0.10f, 0.32f, 0.026f));
                return Shape(Clear, new Color(0.80f, 0.94f, 1f), d, 0.035f);
            }

            static readonly float[] shieldShape = { 0.50f, 0.92f, 0.84f, 0.80f, 0.83f, 0.48f, 0.70f, 0.25f, 0.50f, 0.09f, 0.30f, 0.25f, 0.17f, 0.48f, 0.16f, 0.80f };
            static Color Shield(float u, float v)
            {
                float d = Poly(u, v, shieldShape);
                Color c = Shape(Clear, new Color(0.24f, 0.72f, 0.36f), d);
                if (u > 0.5f) c = Over(c, new Color(0.18f, 0.60f, 0.30f), Cover(d));
                float t = Mathf.Min(Seg(u, v, 0.34f, 0.52f, 0.46f, 0.39f, 0.05f), Seg(u, v, 0.46f, 0.39f, 0.68f, 0.66f, 0.05f));
                return Over(c, Color.white, Cover(t));
            }

            static readonly float[] arrowShape = { 0.12f, 0.74f, 0.50f, 0.60f, 0.88f, 0.74f, 0.50f, 0.12f };
            static Color Arrow(float u, float v) { return Shape(Clear, Color.white, Poly(u, v, arrowShape) - 0.02f); }

            // ---------------- refuges and world markers ----------------

            static Color Lookout(float u, float v)
            {
                float legs = Mathf.Min(Seg(u, v, 0.24f, 0.10f, 0.34f, 0.58f, 0.032f), Seg(u, v, 0.76f, 0.10f, 0.66f, 0.58f, 0.032f));
                legs = Mathf.Min(legs, Mathf.Min(Seg(u, v, 0.27f, 0.20f, 0.68f, 0.46f, 0.022f), Seg(u, v, 0.73f, 0.20f, 0.32f, 0.46f, 0.022f)));
                float deck = Rect(u, v, 0.5f, 0.60f, 0.32f, 0.045f, 0.02f);
                float rail = Mathf.Min(Rect(u, v, 0.5f, 0.76f, 0.30f, 0.022f), Mathf.Min(Rect(u, v, 0.215f, 0.69f, 0.022f, 0.09f), Rect(u, v, 0.785f, 0.69f, 0.022f, 0.09f)));
                float pole = Rect(u, v, 0.5f, 0.78f, 0.018f, 0.16f);
                float flag = Rect(u, v, 0.60f, 0.885f, 0.10f, 0.05f);
                Color c = Over(Clear, Dark, Cover(Mathf.Min(Mathf.Min(legs, deck), Mathf.Min(rail, Mathf.Min(pole, flag))) - 0.035f));
                c = Over(c, Wood, Cover(Mathf.Min(legs, rail)));
                c = Over(c, Stone, Cover(Mathf.Min(deck, pole)));
                return Over(c, new Color(0.35f, 0.75f, 1f), Cover(flag));
            }

            static Color Shelter(float u, float v)
            {
                float dome = Mathf.Max(Circle(u, v, 0.5f, 0.28f, 0.40f), 0.18f - v);
                float slab = Rect(u, v, 0.5f, 0.165f, 0.44f, 0.04f, 0.02f);
                Color c = Over(Clear, Dark, Cover(Mathf.Min(dome, slab) - Outline));
                c = Over(c, Stone, Cover(dome));
                c = Over(c, StoneDark, Cover(Mathf.Max(dome, Mathf.Abs(v - 0.47f) - 0.012f)));
                c = Over(c, StoneDark, Cover(slab));
                float door = Mathf.Min(Circle(u, v, 0.5f, 0.32f, 0.12f), Rect(u, v, 0.5f, 0.25f, 0.12f, 0.08f));
                return Over(c, new Color(1f, 0.84f, 0.40f), Cover(door));
            }

            static readonly float[] flameOuter = { 0.32f, 0.42f, 0.40f, 0.62f, 0.44f, 0.58f, 0.52f, 0.92f, 0.62f, 0.66f, 0.68f, 0.42f };
            static readonly float[] flameInner = { 0.42f, 0.36f, 0.50f, 0.64f, 0.58f, 0.36f };
            static Color Clearing(float u, float v)
            {
                float flame = Mathf.Min(Circle(u, v, 0.5f, 0.40f, 0.18f), Poly(u, v, flameOuter));
                float stones = Mathf.Min(Circle(u, v, 0.16f, 0.26f, 0.085f), Circle(u, v, 0.84f, 0.26f, 0.085f));
                stones = Mathf.Min(stones, Mathf.Min(Circle(u, v, 0.35f, 0.16f, 0.095f), Circle(u, v, 0.65f, 0.16f, 0.095f)));
                Color c = Shape(Clear, new Color(1f, 0.50f, 0.14f), flame);
                c = Over(c, new Color(1f, 0.86f, 0.35f), Cover(Mathf.Min(Circle(u, v, 0.5f, 0.36f, 0.09f), Poly(u, v, flameInner))));
                return Shape(c, Stone, stones, 0.035f);
            }

            static readonly float[] hat = { 0.27f, 0.44f, 0.44f, 0.80f, 0.62f, 0.94f, 0.60f, 0.80f, 0.73f, 0.44f };
            static Color Giant(float u, float v)
            {
                float head = Circle(u, v, 0.5f, 0.27f, 0.19f);
                float cone = Poly(u, v, hat);
                float brim = Seg(u, v, 0.15f, 0.42f, 0.85f, 0.42f, 0.055f);
                Color c = Shape(Clear, new Color(0.60f, 0.82f, 0.42f), head);
                c = Over(c, Dark, Cover(Mathf.Min(Circle(u, v, 0.43f, 0.29f, 0.032f), Circle(u, v, 0.57f, 0.29f, 0.032f))));
                c = Over(c, Dark, Cover(Seg(u, v, 0.42f, 0.18f, 0.58f, 0.18f, 0.018f)));
                c = Shape(c, new Color(0.62f, 0.30f, 0.86f), Mathf.Min(cone, brim));
                return Over(c, UiKit.Gold, Cover(Mathf.Max(cone, Mathf.Abs(v - 0.53f) - 0.035f)));
            }

            static float FlaskShape(float u, float v)
            {
                float d = Mathf.Min(Circle(u, v, 0.5f, 0.36f, 0.27f), Rect(u, v, 0.5f, 0.66f, 0.10f, 0.18f, 0.02f));
                return Mathf.Min(d, Rect(u, v, 0.5f, 0.86f, 0.15f, 0.045f, 0.03f));
            }

            /// <summary>White so the Image colour can tint it; the dark outline stays dark.</summary>
            static Color Flask(float u, float v)
            {
                Color c = Shape(Clear, new Color(0.90f, 0.90f, 0.90f), FlaskShape(u, v));
                return Over(c, Color.white, Cover(Seg(u, v, 0.33f, 0.34f, 0.39f, 0.48f, 0.035f)));
            }

            static Color UnknownPotion(float u, float v)
            {
                Color c = Shape(Clear, new Color(0.62f, 0.62f, 0.72f), FlaskShape(u, v), 0.035f);
                float q = Seg(u, v, 0.405f, 0.43f, 0.43f, 0.49f, 0.03f);
                q = Mathf.Min(q, Seg(u, v, 0.43f, 0.49f, 0.50f, 0.52f, 0.03f));
                q = Mathf.Min(q, Seg(u, v, 0.50f, 0.52f, 0.57f, 0.49f, 0.03f));
                q = Mathf.Min(q, Seg(u, v, 0.57f, 0.49f, 0.58f, 0.42f, 0.03f));
                q = Mathf.Min(q, Seg(u, v, 0.58f, 0.42f, 0.50f, 0.35f, 0.03f));
                q = Mathf.Min(q, Seg(u, v, 0.50f, 0.35f, 0.50f, 0.29f, 0.03f));
                q = Mathf.Min(q, Circle(u, v, 0.50f, 0.195f, 0.036f));
                return Over(c, Color.white, Cover(q));
            }

            // ---------------- objective states (white, tinted by the panel) ----------------

            static readonly float[] starShape = MakeStar();
            static float[] MakeStar()
            {
                var p = new float[20];
                for (int i = 0; i < 10; i++)
                {
                    float r = i % 2 == 0 ? 0.40f : 0.18f, a = i * Mathf.PI / 5f;
                    p[i * 2] = 0.5f + Mathf.Sin(a) * r;
                    p[i * 2 + 1] = 0.48f + Mathf.Cos(a) * r;
                }
                return p;
            }

            static Color Star(float u, float v) { return Shape(Clear, Color.white, Poly(u, v, starShape) - 0.02f); }

            static Color Tick(float u, float v)
            {
                return Shape(Clear, Color.white, Mathf.Min(Seg(u, v, 0.20f, 0.48f, 0.41f, 0.26f, 0.075f), Seg(u, v, 0.41f, 0.26f, 0.80f, 0.74f, 0.075f)));
            }

            static Color Cross(float u, float v)
            {
                return Shape(Clear, Color.white, Mathf.Min(Seg(u, v, 0.25f, 0.25f, 0.75f, 0.75f, 0.075f), Seg(u, v, 0.25f, 0.75f, 0.75f, 0.25f, 0.075f)));
            }

            // ---------------- plain shapes and screen textures ----------------

            /// <summary>Solid bar with a lighter top band: a flat toon highlight for every fill.</summary>
            static Color Bar(float u, float v)
            {
                float s = v > 0.55f ? 1f : 0.84f;
                return new Color(s, s, s, 1f);
            }

            static Color Disc(float u, float v) { return new Color(1f, 1f, 1f, Cover(Circle(u, v, 0.5f, 0.5f, 0.47f))); }

            static Color Ring(float u, float v)
            {
                return new Color(1f, 1f, 1f, Cover(Mathf.Abs(Circle(u, v, 0.5f, 0.5f, 0.435f)) - 0.05f));
            }

            /// <summary>0 in the middle, 1 at the border of the texture, following a rounded rectangle.</summary>
            static float EdgeDistance(float u, float v)
            {
                float x = Mathf.Abs(u - 0.5f) * 2f, y = Mathf.Abs(v - 0.5f) * 2f;
                return Mathf.Pow(x * x * x + y * y * y, 1f / 3f);
            }

            static Color Vignette(float u, float v)
            {
                return new Color(1f, 1f, 1f, Smooth(0.50f, 1.12f, EdgeDistance(u, v)));
            }

            static Color Frost(float u, float v)
            {
                float x = u * 1.78f;   // the texture is stretched to 16:9
                float ridge = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(x * 9f + 3.1f, v * 9f + 7.7f) - 1f);
                float fine = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(x * 24f + 11.3f, v * 24f + 1.9f) - 1f);
                float broad = Mathf.PerlinNoise(x * 3f + 5.5f, v * 3f + 9.2f);
                float reach = 0.10f + 0.16f * broad + 0.13f * ridge * ridge + 0.05f * fine;
                float inner = reach - (1f - EdgeDistance(u, v));   // > 0 inside the ice
                float a = 0.50f * Smooth(0f, 0.035f, inner) + 0.42f * Smooth(0.10f, 0.15f, inner);
                float veins = Smooth(0.86f, 0.97f, ridge) * Smooth(0f, 0.05f, inner);
                Color ice = Color.Lerp(new Color(0.74f, 0.90f, 1f), Color.white, Mathf.Clamp01(inner * 4f + veins));
                ice.a = Mathf.Clamp01(a + 0.25f * veins);
                return ice;
            }

            /// <summary>A curved wedge with tapering ends and a small point outwards.</summary>
            static Color Arc(float u, float v)
            {
                float x = (u - 0.5f) * ArcWidth, y = ArcBottom + v * ArcHeight;
                float r = Mathf.Sqrt(x * x + y * y);
                float ang = Mathf.Abs(Mathf.Atan2(x, y) * Mathf.Rad2Deg);
                float taper = 1f - Mathf.Clamp01(ang / 34f);
                float half = 12f * Mathf.Sqrt(taper);
                float body = Mathf.Clamp01((half - Mathf.Abs(r - ArcRadius)) / 2.5f);
                float tip = Mathf.Clamp01((24f - (r - ArcRadius) - Mathf.Abs(x) * 1.1f) / 2.5f) * (r >= ArcRadius ? 1f : 0f);
                float glow = 0.35f * taper * Mathf.Clamp01(1f - Mathf.Abs(r - ArcRadius + 6f) / 38f);
                return new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Max(Mathf.Max(body, tip), glow)));
            }

            /// <summary>Simple stand-in, only used when the weather part has not drawn its icons.</summary>
            static Color Weather(WeatherKind kind, float u, float v)
            {
                if (kind == WeatherKind.Clear) return Shape(Clear, new Color(1f, 0.80f, 0.30f), Circle(u, v, 0.5f, 0.5f, 0.28f), 0.03f);
                float cloud = Mathf.Min(Circle(u, v, 0.36f, 0.56f, 0.15f), Mathf.Min(Circle(u, v, 0.54f, 0.64f, 0.19f), Circle(u, v, 0.70f, 0.55f, 0.13f)));
                cloud = Mathf.Min(cloud, Seg(u, v, 0.30f, 0.48f, 0.74f, 0.48f, 0.08f));
                Color body = kind == WeatherKind.Storm ? new Color(0.44f, 0.47f, 0.60f) : kind == WeatherKind.Fog ? new Color(0.80f, 0.83f, 0.86f) : new Color(0.94f, 0.96f, 1f);
                Color c = Shape(Clear, body, cloud, 0.03f);
                if (kind == WeatherKind.Overcast || kind == WeatherKind.Fog) return c;
                Color drop = kind == WeatherKind.Rain ? new Color(0.36f, 0.66f, 1f) : kind == WeatherKind.Storm ? new Color(1f, 0.84f, 0.28f) : Color.white;
                for (int i = 0; i < 3; i++)
                {
                    float x = 0.36f + 0.15f * i;
                    float d = kind == WeatherKind.Snow ? Circle(u, v, x, i == 1 ? 0.18f : 0.28f, 0.04f) : Seg(u, v, x, 0.32f, x - 0.05f, 0.16f, 0.028f);
                    c = Shape(c, drop, d, 0.015f);
                }
                return c;
            }
        }
    }
}
