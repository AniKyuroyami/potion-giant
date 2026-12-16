using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// The tuned look and rules of the six weather states. The scene builder writes these into the WeatherState assets
    /// (Assets/Game/ScriptableObjects/Weather); the WeatherSystem falls back to them if an asset is missing.
    /// The camera clears to a flat sky colour, so each state keeps its fog a slightly lighter shade of its sky:
    /// distant things fade into haze without a hard band at the horizon.
    /// </summary>
    public static class WeatherDefaults
    {
        static readonly string[] names = { "Clear", "Overcast", "Rain", "Fog", "Storm", "Snow" };
        // Storm and Snow arrive late (after the eight potions and combos). Progression is the authority at runtime.
        static readonly int[] unlockLevels = { 1, 1, 1, 3, 9, 10 };

        public static string Name(WeatherKind kind) { return names[(int)kind]; }
        public static int UnlockLevel(WeatherKind kind) { return unlockLevels[(int)kind]; }

        public static WeatherSnapshot Snapshot(WeatherKind kind)
        {
            WeatherSnapshot s = new WeatherSnapshot();
            s.mods = WeatherModifiers.Neutral;
            switch (kind)
            {
                case WeatherKind.Overcast:
                    s.skyColor = new Color(0.62f, 0.68f, 0.76f);
                    s.fogColor = new Color(0.70f, 0.75f, 0.81f);
                    s.lightColor = new Color(0.86f, 0.89f, 0.94f);
                    s.lightIntensity = 0.90f;
                    s.ambientColor = new Color(0.52f, 0.56f, 0.62f);
                    s.mods.visibility = 250f;
                    break;

                case WeatherKind.Rain:
                    s.skyColor = new Color(0.43f, 0.50f, 0.59f);
                    s.fogColor = new Color(0.48f, 0.55f, 0.63f);
                    s.lightColor = new Color(0.72f, 0.79f, 0.90f);
                    s.lightIntensity = 0.65f;
                    s.ambientColor = new Color(0.42f, 0.47f, 0.55f);
                    s.rain = 0.6f;
                    s.mods.visibility = 150f;
                    s.mods.fireSpreadIntervalMul = 2f;     // fire spreads half as often
                    s.mods.fireBurnTimeMul = 0.7f;         // and burns 30% shorter
                    s.mods.floodRiseSpeedMul = 1.25f;
                    break;

                case WeatherKind.Fog:
                    s.skyColor = new Color(0.77f, 0.80f, 0.80f);
                    s.fogColor = new Color(0.80f, 0.83f, 0.83f);
                    s.lightColor = new Color(0.92f, 0.92f, 0.88f);
                    s.lightIntensity = 0.75f;
                    s.ambientColor = new Color(0.58f, 0.61f, 0.61f);
                    s.mods.visibility = 40f;
                    s.mods.colourReadRange = 60f;          // bottle colour unreadable beyond 60 m
                    break;

                case WeatherKind.Storm:
                    s.skyColor = new Color(0.21f, 0.23f, 0.31f);
                    s.fogColor = new Color(0.25f, 0.28f, 0.36f);
                    s.lightColor = new Color(0.62f, 0.68f, 0.88f);
                    s.lightIntensity = 0.45f;
                    s.ambientColor = new Color(0.31f, 0.34f, 0.44f);
                    s.rain = 1f;
                    s.mods.visibility = 120f;
                    s.mods.windSpeed = 1.5f;               // doubled on the cliffs by WeatherSystem.WindAt
                    s.mods.lightningRateMul = 1.5f;
                    s.mods.strayLightning = true;
                    // A storm is heavy rain, so it keeps rain's effect on fire and floods.
                    s.mods.fireSpreadIntervalMul = 2f;
                    s.mods.fireBurnTimeMul = 0.7f;
                    s.mods.floodRiseSpeedMul = 1.25f;
                    break;

                case WeatherKind.Snow:
                    s.skyColor = new Color(0.80f, 0.86f, 0.93f);
                    s.fogColor = new Color(0.86f, 0.90f, 0.95f);
                    s.lightColor = new Color(0.93f, 0.96f, 1.00f);
                    s.lightIntensity = 0.95f;
                    s.ambientColor = new Color(0.63f, 0.68f, 0.77f);
                    s.snow = 1f;
                    s.mods.visibility = 100f;
                    s.mods.coldFillMul = 1.5f;
                    s.mods.pondsFrozen = true;
                    s.mods.fireBurnTimeMul = 0.8f;
                    break;

                default: // Clear
                    s.skyColor = new Color(0.44f, 0.70f, 0.96f);
                    s.fogColor = new Color(0.60f, 0.79f, 0.96f);
                    s.lightColor = new Color(1.00f, 0.96f, 0.86f);
                    s.lightIntensity = 1.25f;
                    s.ambientColor = new Color(0.56f, 0.62f, 0.72f);
                    s.mods.visibility = 400f;
                    break;
            }
            return s;
        }

        /// <summary>Writes the defaults of a kind into a WeatherState (asset or runtime instance). Leaves the icon alone.</summary>
        public static void ApplyTo(WeatherState state, WeatherKind kind)
        {
            if (state == null) return;
            WeatherSnapshot s = Snapshot(kind);
            state.kind = kind;
            state.displayName = Name(kind);
            state.unlockLevel = UnlockLevel(kind);
            state.fogColor = s.fogColor;
            state.lightColor = s.lightColor;
            state.lightIntensity = s.lightIntensity;
            state.ambientColor = s.ambientColor;
            state.skyColor = s.skyColor;
            state.rain = s.rain;
            state.snow = s.snow;
            state.modifiers = s.mods;
        }
    }
}
