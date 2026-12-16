using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Editor-side factory for uGUI objects so every screen shares one look. Legacy UI.Text on the built-in font
    /// (TMP Essentials are not imported). Reference resolution 1920x1080; sizes below are in those units.
    /// </summary>
    public static class UiKit
    {
        public static readonly Color Ink = new Color(0.07f, 0.06f, 0.10f, 0.88f);        // panel background
        public static readonly Color InkSolid = new Color(0.09f, 0.08f, 0.13f, 1f);
        public static readonly Color Soft = new Color(1f, 1f, 1f, 0.10f);                // subtle fill
        public static readonly Color TextMain = new Color(0.96f, 0.95f, 0.92f, 1f);
        public static readonly Color TextDim = new Color(0.72f, 0.72f, 0.78f, 1f);
        public static readonly Color Accent = new Color(0.72f, 0.35f, 0.95f, 1f);        // potion purple
        public static readonly Color Gold = new Color(1.00f, 0.80f, 0.25f, 1f);
        public static readonly Color Good = new Color(0.35f, 0.85f, 0.45f, 1f);
        public static readonly Color Bad = new Color(0.95f, 0.30f, 0.28f, 1f);
        public static readonly Color Water = new Color(0.30f, 0.62f, 0.98f, 1f);
        public static readonly Color Cold = new Color(0.72f, 0.90f, 1.00f, 1f);

        static Font font;
        public static Font Font
        {
            get
            {
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        /// <summary>Built-in 9-sliced rounded rectangle.</summary>
        public static Sprite Rounded { get { return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"); } }
        /// <summary>Built-in filled circle.</summary>
        public static Sprite Circle { get { return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"); } }
        public static Sprite Background { get { return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"); } }
        public static Sprite Checkmark { get { return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd"); } }

        // ------------------------------------------------ canvas ------------------------------------------------

        /// <summary>size above 1 makes everything on this canvas that much bigger while the text stays sharp.</summary>
        public static Canvas Canvas(string name, Transform parent, int sortOrder, float size = 1f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortOrder;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f) / size;
            // Always at least the reference size, so nothing overlaps on 4:3 tablets or very wide phones.
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return canvas;
        }

        /// <summary>EventSystem with the Input System UI module (the project uses the new Input System only).</summary>
        public static EventSystem EventSystem(Transform parent)
        {
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            go.transform.SetParent(parent, false);
            var module = go.GetComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
            return go.GetComponent<EventSystem>();
        }

        // ------------------------------------------------ layout ------------------------------------------------

        /// <summary>Empty UI object (RectTransform only) on the UI layer.</summary>
        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        /// <summary>Anchor to a point: anchor (0..1, 0..1) is both anchorMin and anchorMax.</summary>
        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 anchoredPosition, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPosition;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>Stretch to fill the parent with margins.</summary>
        public static RectTransform Stretch(RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static VerticalLayoutGroup VStack(RectTransform rt, float spacing, int padding = 0, TextAnchor align = TextAnchor.UpperCenter)
        {
            var g = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            g.spacing = spacing;
            g.padding = new RectOffset(padding, padding, padding, padding);
            g.childAlignment = align;
            g.childControlWidth = true;
            g.childControlHeight = false;
            g.childForceExpandWidth = true;
            g.childForceExpandHeight = false;
            return g;
        }

        public static HorizontalLayoutGroup HStack(RectTransform rt, float spacing, int padding = 0, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var g = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            g.spacing = spacing;
            g.padding = new RectOffset(padding, padding, padding, padding);
            g.childAlignment = align;
            g.childControlWidth = false;
            g.childControlHeight = false;
            g.childForceExpandWidth = false;
            g.childForceExpandHeight = false;
            return g;
        }

        /// <summary>Gives a layout-group child a fixed preferred size.</summary>
        public static LayoutElement Size(Component c, float width, float height)
        {
            var le = c.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            if (width >= 0f) { le.preferredWidth = width; le.minWidth = width; }
            if (height >= 0f) { le.preferredHeight = height; le.minHeight = height; }
            var rt = c.GetComponent<RectTransform>();
            Vector2 s = rt.sizeDelta;
            if (width >= 0f) s.x = width;
            if (height >= 0f) s.y = height;
            rt.sizeDelta = s;
            return le;
        }

        public static CanvasGroup Group(GameObject go)
        {
            var g = go.GetComponent<CanvasGroup>();
            return g != null ? g : go.AddComponent<CanvasGroup>();
        }

        // ------------------------------------------------ widgets ------------------------------------------------

        /// <summary>Rounded panel. raycast=false lets clicks pass through (HUD).</summary>
        public static Image Panel(string name, Transform parent, Color color, bool raycast = true)
        {
            RectTransform rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Rounded;
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        /// <summary>Plain image (sprite may be null for a solid rectangle).</summary>
        public static Image Image(string name, Transform parent, Sprite sprite, Color color, bool raycast = false)
        {
            RectTransform rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        public static Text Label(string name, Transform parent, string text, int size, TextAnchor align = TextAnchor.MiddleLeft,
            Color? color = null, FontStyle style = FontStyle.Normal, bool outline = false)
        {
            RectTransform rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.alignment = align;
            t.color = color ?? TextMain;
            t.fontStyle = style;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            if (outline)
            {
                var o = rt.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0f, 0f, 0f, 0.85f);
                o.effectDistance = new Vector2(1.5f, -1.5f);
            }
            return t;
        }

        /// <summary>Rounded button with a centred label (child "Label"). Default size 360 x 64.</summary>
        public static Button Button(string name, Transform parent, string label, Vector2? size = null, Color? color = null, int fontSize = 28)
        {
            Image img = Panel(name, parent, color ?? new Color(0.20f, 0.17f, 0.28f, 0.96f));
            img.raycastTarget = true;
            var rt = img.rectTransform;
            rt.sizeDelta = size ?? new Vector2(360f, 64f);
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            ColorBlock cb = b.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.35f, 1.25f, 1.6f, 1f);
            cb.selectedColor = new Color(1.35f, 1.25f, 1.6f, 1f);
            cb.pressedColor = new Color(0.75f, 0.7f, 0.9f, 1f);
            cb.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;
            b.colors = cb;
            Text t = Label("Label", rt, label, fontSize, TextAnchor.MiddleCenter, TextMain, FontStyle.Bold);
            Stretch(t.rectTransform, 12f, 4f, 12f, 4f);
            Size(b, rt.sizeDelta.x, rt.sizeDelta.y);
            return b;
        }

        /// <summary>Horizontal fill bar. Returns the background; fill is the Image to drive with fillAmount (0..1).</summary>
        public static Image Bar(string name, Transform parent, Vector2 size, Color back, Color fillColor, out Image fill)
        {
            Image bg = Panel(name, parent, back, false);
            bg.rectTransform.sizeDelta = size;
            fill = Image("Fill", bg.transform, Background, fillColor);
            fill.type = UnityEngine.UI.Image.Type.Filled;
            fill.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
            fill.fillOrigin = 0;
            fill.fillAmount = 1f;
            Stretch(fill.rectTransform, 3f, 3f, 3f, 3f);
            return bg;
        }

        /// <summary>Circular countdown ring / radial meter. Drive with fillAmount.</summary>
        public static Image Radial(string name, Transform parent, float diameter, Color color)
        {
            Image img = Image(name, parent, Circle, color);
            img.type = UnityEngine.UI.Image.Type.Filled;
            img.fillMethod = UnityEngine.UI.Image.FillMethod.Radial360;
            img.fillOrigin = (int)UnityEngine.UI.Image.Origin360.Top;
            img.fillClockwise = true;
            img.fillAmount = 1f;
            img.rectTransform.sizeDelta = new Vector2(diameter, diameter);
            return img;
        }

        /// <summary>Slider 420 x 36 by default.</summary>
        public static Slider Slider(string name, Transform parent, float min, float max, float value, Vector2? size = null)
        {
            RectTransform root = Rect(name, parent);
            root.sizeDelta = size ?? new Vector2(420f, 36f);
            var s = root.gameObject.AddComponent<Slider>();
            Image bg = Panel("Background", root, Soft, true);
            Stretch(bg.rectTransform, 0f, 12f, 0f, 12f);
            RectTransform fillArea = Rect("Fill Area", root);
            Stretch(fillArea, 4f, 12f, 14f, 12f);
            Image fill = Panel("Fill", fillArea, Accent, false);
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.sizeDelta = new Vector2(10f, 0f);
            RectTransform handleArea = Rect("Handle Slide Area", root);
            Stretch(handleArea, 14f, 0f, 14f, 0f);
            Image handle = Image("Handle", handleArea, Circle, TextMain, true);
            handle.rectTransform.sizeDelta = new Vector2(32f, 0f);
            s.fillRect = fill.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            s.minValue = min;
            s.maxValue = max;
            s.value = value;
            Size(s, root.sizeDelta.x, root.sizeDelta.y);
            return s;
        }

        /// <summary>Checkbox with a label to its right. 420 x 40.</summary>
        public static Toggle Toggle(string name, Transform parent, string label, bool value)
        {
            RectTransform root = Rect(name, parent);
            root.sizeDelta = new Vector2(420f, 40f);
            var t = root.gameObject.AddComponent<Toggle>();
            Image box = Panel("Box", root, Soft, true);
            Place(box.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(36f, 36f));
            Image check = Image("Check", box.transform, Checkmark, Accent);
            Stretch(check.rectTransform, 4f, 4f, 4f, 4f);
            Text l = Label("Label", root, label, 24, TextAnchor.MiddleLeft, TextMain);
            Stretch(l.rectTransform, 48f, 0f, 0f, 0f);
            t.targetGraphic = box;
            t.graphic = check;
            t.isOn = value;
            Size(t, 420f, 40f);
            return t;
        }

        // ------------------------------------------------ generated icons ------------------------------------------------

        /// <summary>
        /// Draws a square icon procedurally and saves it as Assets/Game/Textures/Icons/{name}.png (Sprite import).
        /// pixel(u, v) gets coordinates in 0..1 with v up and returns the colour (use alpha for the shape).
        /// Regenerated on every call so builder re-runs stay in sync. Returns the Sprite asset.
        /// </summary>
        public static Sprite MakeIcon(string name, int size, Func<float, float, Color> pixel)
        {
            string dir = SceneContext.TexturesDir + "/Icons";
            SceneContext.EnsureFolder(dir);
            string path = dir + "/" + name + ".png";
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    px[y * size + x] = pixel((x + 0.5f) / size, (y + 0.5f) / size);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.textureType != TextureImporterType.Sprite || importer.mipmapEnabled)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Loads an icon made earlier by MakeIcon (null if it does not exist).</summary>
        public static Sprite Icon(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>(SceneContext.TexturesDir + "/Icons/" + name + ".png");
        }

        /// <summary>Anti-aliased coverage helper for MakeIcon: 1 inside the circle, 0 outside, soft edge.</summary>
        public static float Disc(float u, float v, float cx, float cy, float radius, float soft = 0.02f)
        {
            float d = Mathf.Sqrt((u - cx) * (u - cx) + (v - cy) * (v - cy));
            return Mathf.Clamp01((radius - d) / soft);
        }

        /// <summary>Soft-edged axis-aligned box coverage for MakeIcon.</summary>
        public static float Box(float u, float v, float cx, float cy, float halfW, float halfH, float soft = 0.02f)
        {
            float dx = halfW - Mathf.Abs(u - cx), dy = halfH - Mathf.Abs(v - cy);
            return Mathf.Clamp01(Mathf.Min(dx, dy) / soft);
        }
    }
}
