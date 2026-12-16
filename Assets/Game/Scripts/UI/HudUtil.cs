using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>Small allocation-free helpers shared by the HUD components.</summary>
    public static class HudUtil
    {
        /// <summary>Moves a CanvasGroup's alpha toward a target; touches the group only when the value changes.</summary>
        public static void Fade(CanvasGroup g, float target, float speed, float dt)
        {
            float a = g.alpha;
            if (a == target) return;
            g.alpha = Mathf.MoveTowards(a, target, speed * dt);
        }

        public static void SetAlpha(CanvasGroup g, float a)
        {
            if (g.alpha != a) g.alpha = a;
        }

        /// <summary>Sets a graphic's alpha and switches the graphic off entirely while it is invisible (no overdraw).</summary>
        public static void SetGraphicAlpha(Graphic g, float a)
        {
            bool on = a > 0.004f;
            if (g.enabled != on) g.enabled = on;
            if (!on) return;
            Color c = g.color;
            if (Mathf.Abs(c.a - a) < 0.002f) return;
            c.a = a;
            g.color = c;
        }

        public static void SetActive(GameObject go, bool active)
        {
            if (go.activeSelf != active) go.SetActive(active);
        }

        /// <summary>Uniform scale, applied only when it changed.</summary>
        public static void SetScale(RectTransform rt, ref float applied, float scale)
        {
            if (Mathf.Abs(scale - applied) < 0.001f) return;
            applied = scale;
            rt.localScale = new Vector3(scale, scale, 1f);
        }

        /// <summary>1 -> 0 ease-out used for pop animations. t = seconds since the pop started, duration in seconds.</summary>
        public static float Pop(float t, float duration)
        {
            if (t < 0f || t >= duration) return 0f;
            float k = 1f - t / duration;
            return k * k;
        }

        /// <summary>Frame-rate independent exponential approach.</summary>
        public static float Smooth(float current, float target, float sharpness, float dt)
        {
            return Mathf.Lerp(current, target, 1f - Mathf.Exp(-sharpness * dt));
        }

        /// <summary>Compass bearing in degrees (0 = +Z, clockwise, same convention as IPlayer.YawDeg) from one point to another.</summary>
        public static float Bearing(Vector3 from, Vector3 to)
        {
            return Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
        }

        public static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>True while a throw's potion colour can be shown (not hidden by fog, or already landed).</summary>
        public static bool ColourKnown(PotionThrow t)
        {
            return !t.colourHidden || t.landed;
        }
    }
}
