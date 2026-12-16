using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 520. The on-screen controls (Game scene): a canvas between the HUD and the menus with the stick and the
    /// buttons, saved visible so they can be seen in the editor; TouchControls hides them until a touch screen is used.
    /// In both scenes every canvas gets a CanvasFit, which makes the interface larger on phones and keeps it off the notch.
    /// </summary>
    public class TouchPart : IScenePart
    {
        public int Order { get { return 520; } }
        public bool AppliesTo(SceneKind kind) { return true; }

        const float HudSize = 1.14f;        // same scale as the HUD canvas, so the pause button sits right below its panels

        static readonly Vector2 BottomLeft = new Vector2(0f, 0f), BottomRight = new Vector2(1f, 0f), Bottom = new Vector2(0.5f, 0f),
            TopRight = new Vector2(1f, 1f), Mid = new Vector2(0.5f, 0.5f);
        static readonly Color Dark = new Color(0.06f, 0.05f, 0.10f, 0.42f);
        static readonly Color Glyph = new Color(1f, 1f, 1f, 0.92f);

        Sprite disc, ring;

        public void Build(SceneContext ctx)
        {
            if (ctx.IsGame) BuildControls(ctx);
            foreach (CanvasScaler scaler in ctx.ui.GetComponentsInChildren<CanvasScaler>(true)) Fit(scaler);
        }

        // ------------------------------------------------ canvas fit ------------------------------------------------

        static void Fit(CanvasScaler scaler)
        {
            var fit = scaler.gameObject.AddComponent<CanvasFit>();
            float size = 1920f / Mathf.Max(1f, scaler.referenceResolution.x);
            if (size > 1.05f)
            {
                fit.phoneReference = new Vector2(scaler.referenceResolution.x, 830f);      // HUD and touch controls
                fit.keepInSafeArea = CornerPanels(scaler.transform);
            }
            else fit.phoneReference = new Vector2(1700f, 900f);                            // menus: the tallest is 870 high
        }

        /// <summary>Everything one level below the canvas root object that is not a full-screen effect.</summary>
        static RectTransform[] CornerPanels(Transform canvas)
        {
            var list = new List<RectTransform>();
            foreach (Transform layer in canvas)
                foreach (Transform child in layer)
                {
                    if (child.name.Contains("Fx") || child.name.Contains("Damage") || child.name.Contains("Guide")) continue;
                    var rt = child as RectTransform;
                    if (rt != null) list.Add(rt);
                }
            return list.ToArray();
        }

        // ------------------------------------------------ controls ------------------------------------------------

        void BuildControls(SceneContext ctx)
        {
            disc = UiKit.MakeIcon("touch_disc", 256, DiscPixel);
            ring = UiKit.MakeIcon("touch_ring", 256, RingPixel);
            Sprite up = UiKit.MakeIcon("touch_jump", 128, JumpPixel);
            Sprite down = UiKit.MakeIcon("touch_crouch", 128, CrouchPixel);
            Sprite pause = UiKit.MakeIcon("touch_pause", 128, PausePixel);

            Canvas canvas = UiKit.Canvas("Touch Canvas", ctx.ui, -5, HudSize);
            Object.DestroyImmediate(canvas.GetComponent<GraphicRaycaster>());     // TouchControls reads the fingers itself
            RectTransform root = UiKit.Stretch(UiKit.Rect("Touch Controls", canvas.transform));

            var controls = canvas.gameObject.AddComponent<TouchControls>();
            controls.root = root;
            controls.group = UiKit.Group(canvas.gameObject);
            controls.group.interactable = false;
            controls.group.blocksRaycasts = false;

            // Stick.
            float d = controls.stickRadius * 2f;
            RectTransform stick = UiKit.Place(UiKit.Rect("Stick", root), BottomLeft, Mid, new Vector2(400f, 238f), new Vector2(d, d));
            UiKit.Stretch(UiKit.Image("Fill", stick, disc, Dark).rectTransform, -16f, -16f, -16f, -16f);
            Image rim = UiKit.Image("Rim", stick, ring, controls.normalColor);
            UiKit.Stretch(rim.rectTransform, -16f, -16f, -16f, -16f);
            Image knob = UiKit.Image("Knob", stick, disc, new Color(1f, 1f, 1f, 0.78f));
            UiKit.Place(knob.rectTransform, Mid, Mid, Vector2.zero, new Vector2(104f, 104f));
            controls.stickBase = stick;
            controls.stickRim = rim;
            controls.stickKnob = knob.rectTransform;

            // Buttons under the right thumb.
            controls.jumpButton = Round(root, "Jump", up, BottomRight, new Vector2(-150f, 176f), 172f, 84f, out controls.jumpImage);
            controls.crouchButton = Round(root, "Crouch", down, BottomRight, new Vector2(-340f, 112f), 124f, 58f, out controls.crouchImage);
            Image pauseRim;
            controls.pauseButton = Round(root, "Pause", pause, TopRight, new Vector2(-72f, -268f), 88f, 44f, out pauseRim);

            // Bank: above the cash-out card, only while an offer is up.
            Image bank = UiKit.Panel("Bank", root, UiKit.Gold, false);
            UiKit.Place(bank.rectTransform, Bottom, Bottom, new Vector2(0f, 406f), new Vector2(360f, 78f));
            Text label = UiKit.Label("Label", bank.transform, "BANK 340", 34, TextAnchor.MiddleCenter, new Color(0.16f, 0.10f, 0.02f), FontStyle.Bold);
            UiKit.Stretch(label.rectTransform, 10f, 4f, 10f, 4f);
            controls.bankButton = bank.rectTransform;
            controls.bankText = label;
        }

        RectTransform Round(RectTransform root, string name, Sprite icon, Vector2 corner, Vector2 position, float size, float iconSize, out Image rim)
        {
            RectTransform rt = UiKit.Place(UiKit.Rect(name, root), corner, Mid, position, new Vector2(size, size));
            UiKit.Stretch(UiKit.Image("Fill", rt, disc, Dark).rectTransform);
            rim = UiKit.Image("Rim", rt, ring, new Color(1f, 1f, 1f, 0.55f));
            UiKit.Stretch(rim.rectTransform);
            Image glyph = UiKit.Image("Icon", rt, icon, Glyph);
            UiKit.Place(glyph.rectTransform, Mid, Mid, Vector2.zero, new Vector2(iconSize, iconSize));
            return rt;
        }

        // ------------------------------------------------ icons ------------------------------------------------

        static Color White(float alpha) { return new Color(1f, 1f, 1f, Mathf.Clamp01(alpha)); }

        static Color DiscPixel(float u, float v)
        {
            return White(UiKit.Disc(u, v, 0.5f, 0.5f, 0.49f, 0.012f));
        }

        static Color RingPixel(float u, float v)
        {
            return White(UiKit.Disc(u, v, 0.5f, 0.5f, 0.49f, 0.012f) - UiKit.Disc(u, v, 0.5f, 0.5f, 0.452f, 0.012f));
        }

        /// <summary>Distance from a point to a line segment, for strokes with round ends.</summary>
        static float Segment(float u, float v, float ax, float ay, float bx, float by)
        {
            float px = u - ax, py = v - ay, dx = bx - ax, dy = by - ay;
            float t = Mathf.Clamp01((px * dx + py * dy) / (dx * dx + dy * dy));
            px -= dx * t;
            py -= dy * t;
            return Mathf.Sqrt(px * px + py * py);
        }

        static float Stroke(float distance, float halfWidth) { return Mathf.Clamp01((halfWidth - distance) / 0.018f); }

        static float Chevron(float u, float v, float tipY, float direction)
        {
            float y = tipY - 0.26f * direction;
            return Stroke(Mathf.Min(Segment(u, v, 0.5f, tipY, 0.18f, y), Segment(u, v, 0.5f, tipY, 0.82f, y)), 0.075f);
        }

        static Color JumpPixel(float u, float v) { return White(Mathf.Max(Chevron(u, v, 0.86f, 1f), Chevron(u, v, 0.54f, 1f))); }

        static Color CrouchPixel(float u, float v)
        {
            float floor = Stroke(Segment(u, v, 0.2f, 0.12f, 0.8f, 0.12f), 0.07f);
            return White(Mathf.Max(Chevron(u, v, 0.36f, -1f), floor));
        }

        static Color PausePixel(float u, float v)
        {
            return White(Mathf.Max(Stroke(Segment(u, v, 0.32f, 0.2f, 0.32f, 0.8f), 0.1f), Stroke(Segment(u, v, 0.68f, 0.2f, 0.68f, 0.8f), 0.1f)));
        }
    }
}
