using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PotionGiant
{
    /// <summary>
    /// Turns the flat ambient colour of the weather into light from a world: cool from the sky, softer from the sides, warm
    /// and dark from the ground. The WeatherSystem stays in charge: it keeps writing RenderSettings.ambientLight, and this
    /// component spreads whatever it wrote last over the three directions, right before the frame is drawn. Reflections get
    /// darker and lighter with it.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class AmbientRig : MonoBehaviour
    {
        [Tooltip("Multiplied with the weather's ambient colour.")] public Color sky = new Color(1f, 1f, 1f);
        public Color side = new Color(0.8f, 0.8f, 0.8f);
        public Color ground = new Color(0.5f, 0.5f, 0.5f);
        [Tooltip("Reflection strength in clear weather.")] public float reflections = 0.6f;
        [Tooltip("Brightness of the ambient colour in clear weather.")] public float clearBrightness = 0.62f;

        Color source = new Color(-1f, -1f, -1f), written = new Color(-2f, -2f, -2f);

        void OnEnable() { written = new Color(-2f, -2f, -2f); }

        void LateUpdate()
        {
            // ambientLight and ambientSkyColor are one and the same value. Anything but our own colour came from the weather.
            Color now = RenderSettings.ambientLight;
            bool ours = RenderSettings.ambientMode == AmbientMode.Trilight && Same(now, written);
            if (ours) return;
            if (!Same(now, written)) source = now;
            if (source.r < 0f) return;
            Spread(source, sky, side, ground);
            written = RenderSettings.ambientSkyColor;
            RenderSettings.reflectionIntensity = reflections * Mathf.Clamp(source.grayscale / Mathf.Max(0.05f, clearBrightness), 0.25f, 1.15f);
        }

        public static void Spread(Color ambient, Color sky, Color side, Color ground)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambient * sky;
            RenderSettings.ambientEquatorColor = ambient * side;
            RenderSettings.ambientGroundColor = ambient * ground;
        }

        static bool Same(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.0005f;
        }
    }
}
