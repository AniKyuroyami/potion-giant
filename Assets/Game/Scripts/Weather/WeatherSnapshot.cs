using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Everything one weather state sets, as plain values, so two states can be blended. The WeatherSystem keeps three:
    /// where the blend started, where it is going, and the current mix (which is what the game sees).
    /// </summary>
    public struct WeatherSnapshot
    {
        public Color fogColor;
        public Color lightColor;
        public Color ambientColor;
        public Color skyColor;
        public float lightIntensity;
        public float rain;      // 0..1 particle emission
        public float snow;      // 0..1
        public WeatherModifiers mods;

        /// <summary>
        /// Colour read ranges at or above this are "unlimited" (the island is about 325 m across). Blending runs on
        /// the capped value so fog closes in gradually instead of the bottle colour vanishing on the last frame.
        /// </summary>
        public const float ReadRangeCap = 400f;

        public static WeatherSnapshot From(WeatherState s)
        {
            WeatherSnapshot r;
            r.fogColor = s.fogColor;
            r.lightColor = s.lightColor;
            r.ambientColor = s.ambientColor;
            r.skyColor = s.skyColor;
            r.lightIntensity = Mathf.Max(0f, s.lightIntensity);
            r.rain = Mathf.Clamp01(s.rain);
            r.snow = Mathf.Clamp01(s.snow);
            r.mods = Sanitize(s.modifiers);
            return r;
        }

        /// <summary>Repairs values a hand-edited asset could leave at zero, so no disaster ever divides by a zero multiplier.</summary>
        public static WeatherModifiers Sanitize(WeatherModifiers m)
        {
            if (!(m.visibility > 1f)) m.visibility = 400f;
            if (!(m.fireSpreadIntervalMul > 0f)) m.fireSpreadIntervalMul = 1f;
            if (!(m.fireBurnTimeMul > 0f)) m.fireBurnTimeMul = 1f;
            if (!(m.floodRiseSpeedMul > 0f)) m.floodRiseSpeedMul = 1f;
            if (!(m.lightningRateMul > 0f)) m.lightningRateMul = 1f;
            if (!(m.coldFillMul > 0f)) m.coldFillMul = 1f;
            if (!(m.colourReadRange > 0f) || m.colourReadRange >= ReadRangeCap) m.colourReadRange = float.MaxValue;
            if (!(m.windSpeed > 0f)) m.windSpeed = 0f;
            return m;
        }

        /// <summary>Linear blend from a to b. Colours and floats lerp; bool modifiers flip at the midpoint.</summary>
        public static void Lerp(ref WeatherSnapshot a, ref WeatherSnapshot b, float t, out WeatherSnapshot r)
        {
            if (t <= 0f) { r = a; return; }
            if (t >= 1f) { r = b; return; }
            r.fogColor = Color.LerpUnclamped(a.fogColor, b.fogColor, t);
            r.lightColor = Color.LerpUnclamped(a.lightColor, b.lightColor, t);
            r.ambientColor = Color.LerpUnclamped(a.ambientColor, b.ambientColor, t);
            r.skyColor = Color.LerpUnclamped(a.skyColor, b.skyColor, t);
            r.lightIntensity = a.lightIntensity + (b.lightIntensity - a.lightIntensity) * t;
            r.rain = a.rain + (b.rain - a.rain) * t;
            r.snow = a.snow + (b.snow - a.snow) * t;
            r.mods = LerpMods(ref a.mods, ref b.mods, t);
        }

        public static WeatherModifiers LerpMods(ref WeatherModifiers a, ref WeatherModifiers b, float t)
        {
            var r = new WeatherModifiers();
            r.visibility = a.visibility + (b.visibility - a.visibility) * t;
            r.fireSpreadIntervalMul = a.fireSpreadIntervalMul + (b.fireSpreadIntervalMul - a.fireSpreadIntervalMul) * t;
            r.fireBurnTimeMul = a.fireBurnTimeMul + (b.fireBurnTimeMul - a.fireBurnTimeMul) * t;
            r.floodRiseSpeedMul = a.floodRiseSpeedMul + (b.floodRiseSpeedMul - a.floodRiseSpeedMul) * t;
            r.lightningRateMul = a.lightningRateMul + (b.lightningRateMul - a.lightningRateMul) * t;
            r.coldFillMul = a.coldFillMul + (b.coldFillMul - a.coldFillMul) * t;
            r.colourReadRange = LerpReadRange(a.colourReadRange, b.colourReadRange, t);
            r.windSpeed = a.windSpeed + (b.windSpeed - a.windSpeed) * t;
            r.pondsFrozen = t < 0.5f ? a.pondsFrozen : b.pondsFrozen;
            r.strayLightning = t < 0.5f ? a.strayLightning : b.strayLightning;
            return r;
        }

        /// <summary>float.MaxValue means "no limit"; blend on the capped range and hand back MaxValue while still unlimited.</summary>
        public static float LerpReadRange(float a, float b, float t)
        {
            float ca = a < ReadRangeCap ? a : ReadRangeCap;
            float cb = b < ReadRangeCap ? b : ReadRangeCap;
            if (ca >= ReadRangeCap && cb >= ReadRangeCap) return float.MaxValue;
            float v = ca + (cb - ca) * t;
            return v >= ReadRangeCap - 0.01f ? float.MaxValue : v;
        }
    }
}
