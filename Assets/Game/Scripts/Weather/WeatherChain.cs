namespace PotionGiant
{
    /// <summary>
    /// The weighted weather chain: Clear &lt;-&gt; Overcast; Overcast -&gt; Rain, Fog, Snow or Clear; Rain &lt;-&gt; Storm
    /// (Rain -&gt; Overcast too); Fog, Snow -&gt; Overcast. Pure functions, so the order of a Daily Run depends only on
    /// the rolls it is given.
    /// </summary>
    public static class WeatherChain
    {
        public const int KindCount = 6;
        public const int AllMask = (1 << KindCount) - 1;
        /// <summary>Chance that a run starts Clear (otherwise Overcast).</summary>
        public const double StartClearChance = 0.6;

        // Clear and Overcast can never be locked: they are the chain's way home.
        const int AlwaysMask = (1 << (int)WeatherKind.Clear) | (1 << (int)WeatherKind.Overcast);

        // weights[from * KindCount + to]
        static readonly float[] weights =
        {
            //             Clear  Overc  Rain   Fog    Storm  Snow
            /* Clear    */ 0.00f, 1.00f, 0.00f, 0.00f, 0.00f, 0.00f,
            /* Overcast */ 0.25f, 0.00f, 0.35f, 0.20f, 0.00f, 0.20f,
            /* Rain     */ 0.00f, 0.55f, 0.00f, 0.00f, 0.45f, 0.00f,
            /* Fog      */ 0.00f, 1.00f, 0.00f, 0.00f, 0.00f, 0.00f,
            /* Storm    */ 0.00f, 0.00f, 1.00f, 0.00f, 0.00f, 0.00f,
            /* Snow     */ 0.00f, 1.00f, 0.00f, 0.00f, 0.00f, 0.00f,
        };

        public static int Bit(WeatherKind kind) { return 1 << (int)kind; }

        public static float Weight(WeatherKind from, WeatherKind to) { return weights[(int)from * KindCount + (int)to]; }

        /// <summary>True if the chain allows going straight from one state to the other.</summary>
        public static bool CanFollow(WeatherKind from, WeatherKind to) { return Weight(from, to) > 0f; }

        /// <summary>
        /// The state that follows 'from'. allowedMask has one bit per WeatherKind (locked states are skipped);
        /// roll01 is a uniform random number in [0, 1). Never returns 'from'.
        /// </summary>
        public static WeatherKind Pick(WeatherKind from, int allowedMask, double roll01)
        {
            allowedMask |= AlwaysMask;
            int row = (int)from * KindCount;
            float total = 0f;
            for (int i = 0; i < KindCount; i++)
                if ((allowedMask & (1 << i)) != 0) total += weights[row + i];

            // Everything this state leads to is locked (only possible after Force): head home.
            if (total <= 0f) return from == WeatherKind.Overcast ? WeatherKind.Clear : WeatherKind.Overcast;

            if (roll01 < 0.0) roll01 = 0.0;
            float r = (float)roll01 * total;
            WeatherKind last = from;
            for (int i = 0; i < KindCount; i++)
            {
                if ((allowedMask & (1 << i)) == 0) continue;
                float w = weights[row + i];
                if (w <= 0f) continue;
                last = (WeatherKind)i;
                if (r < w) return last;
                r -= w;
            }
            return last;
        }

        /// <summary>Every run starts Clear or Overcast.</summary>
        public static WeatherKind PickStart(double roll01)
        {
            return roll01 < StartClearChance ? WeatherKind.Clear : WeatherKind.Overcast;
        }
    }
}
