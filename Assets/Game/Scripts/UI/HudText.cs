namespace PotionGiant
{
    /// <summary>
    /// Cached strings for the numbers the HUD shows, so a counter that changes does not allocate once a value has
    /// been seen. Values outside the cached range fall back to a normal (allocating) conversion.
    /// </summary>
    public static class HudText
    {
        const int Max = 2048;
        const int MaxWave = 256;
        const int MaxMultiplier = 1000;   // hundredths: up to x10.00

        static readonly string[] ints = new string[Max];
        static readonly string[] metres = new string[Max];
        static readonly string[] seconds = new string[Max];
        static readonly string[] waves = new string[MaxWave];
        static readonly string[] multipliers = new string[MaxMultiplier + 1];

        /// <summary>"42"</summary>
        public static string Int(int v)
        {
            if (v < 0 || v >= Max) return v.ToString();
            string s = ints[v];
            if (s == null) { s = v.ToString(); ints[v] = s; }
            return s;
        }

        /// <summary>"42 m"</summary>
        public static string Metres(int v)
        {
            if (v < 0 || v >= Max) return v.ToString() + " m";
            string s = metres[v];
            if (s == null) { s = v.ToString() + " m"; metres[v] = s; }
            return s;
        }

        /// <summary>"12 s"</summary>
        public static string Seconds(int v)
        {
            if (v < 0 || v >= Max) return v.ToString() + " s";
            string s = seconds[v];
            if (s == null) { s = v.ToString() + " s"; seconds[v] = s; }
            return s;
        }

        /// <summary>"WAVE 4"</summary>
        public static string Wave(int v)
        {
            if (v < 0 || v >= MaxWave) return "WAVE " + v.ToString();
            string s = waves[v];
            if (s == null) { s = "WAVE " + v.ToString(); waves[v] = s; }
            return s;
        }

        /// <summary>"x1.75" from the multiplier in hundredths (175).</summary>
        public static string Multiplier(int hundredths)
        {
            if (hundredths < 0) hundredths = 0;
            if (hundredths > MaxMultiplier) return BuildMultiplier(hundredths);
            string s = multipliers[hundredths];
            if (s == null) { s = BuildMultiplier(hundredths); multipliers[hundredths] = s; }
            return s;
        }

        static string BuildMultiplier(int hundredths)
        {
            int whole = hundredths / 100, frac = hundredths % 100;
            return "x" + whole.ToString() + (frac < 10 ? ".0" : ".") + frac.ToString();
        }
    }
}
