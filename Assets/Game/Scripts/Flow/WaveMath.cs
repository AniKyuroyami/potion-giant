using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Pure wave-scaling maths for the run loop (HANDOFF section 4, "Run structure"). No state, no scene access:
    /// everything here is covered by WaveMathTests.
    /// </summary>
    public static class WaveMath
    {
        /// <summary>Seconds a potion spends in the air.</summary>
        public const float FlightDuration = 2.5f;
        /// <summary>Seconds between spawning and the first wave.</summary>
        public const float CountdownDuration = 8f;
        /// <summary>Seconds between two potions of the same wave.</summary>
        public const float PotionGap = 6f;
        /// <summary>Seconds the "Bank N coins and leave" prompt stays up at the start of a calm phase.</summary>
        public const float CashOutPromptSeconds = 5f;
        /// <summary>The most potions a single wave ever throws.</summary>
        public const int MaxPotionsPerWave = 3;
        /// <summary>Height of the projectile's arc above the straight line from the bottle to the target.</summary>
        public const float ArcApex = 35f;

        /// <summary>1 potion for waves 1-3, 2 for waves 4-7, 3 from wave 8.</summary>
        public static int PotionsInWave(int wave)
        {
            if (wave <= 3) return 1;
            if (wave <= 7) return 2;
            return MaxPotionsPerWave;
        }

        /// <summary>How long the giant holds the bottle up: 3.0 s, shrinking 0.15 s per wave to a floor of 1.5 s.</summary>
        public static float TellDuration(int wave)
        {
            return Mathf.Max(1.5f, 3f - 0.15f * (Mathf.Max(1, wave) - 1));
        }

        /// <summary>Damage and spawn-rate multiplier: 1 + 0.12 per wave after the first. Never applied to durations.</summary>
        public static float Intensity(int wave)
        {
            return 1f + 0.12f * (Mathf.Max(1, wave) - 1);
        }

        /// <summary>Breather after a wave: 8 s, shrinking 0.5 s per wave to a floor of 4 s.</summary>
        public static float CalmDuration(int wave)
        {
            return Mathf.Max(4f, 8f - 0.5f * (Mathf.Max(1, wave) - 1));
        }

        /// <summary>
        /// Seed for one wave's potion choice. Depends only on the run seed and the wave number, so a Daily Run throws
        /// the same potions in the same order all day no matter what else consumed the shared run Rng.
        /// </summary>
        public static int WaveSeed(int runSeed, int wave)
        {
            unchecked { return runSeed * 486187739 + wave * 7919 + 17; }
        }

        /// <summary>Point on the throw arc at u (0 = bottle, 1 = target): straight line plus a parabola of the given apex.</summary>
        public static Vector3 ArcPoint(Vector3 from, Vector3 to, float apex, float u)
        {
            Vector3 p = Vector3.LerpUnclamped(from, to, u);
            p.y += apex * 4f * u * (1f - u);
            return p;
        }

        static readonly int[] pickScratch = new int[PotionCatalog.Count];

        /// <summary>
        /// Picks up to <paramref name="count"/> DISTINCT potion types into <paramref name="result"/> and returns how many
        /// were written. Only unlocked types are used; types flagged in <paramref name="avoid"/> (last wave's potions) are
        /// only used when there are not enough others. If nothing is unlocked, Red is always available.
        /// Both flag arrays are indexed by (int)PotionType; either may be null. Not thread-safe (main thread only).
        /// </summary>
        public static int PickPotions(System.Random rng, bool[] unlocked, bool[] avoid, int count, PotionType[] result)
        {
            if (rng == null || result == null || count <= 0) return 0;

            int n = 0;
            for (int i = 0; i < PotionCatalog.Count; i++)
                if (Flag(unlocked, i, true) && !Flag(avoid, i, false)) pickScratch[n++] = i;
            int preferred = n;
            for (int i = 0; i < PotionCatalog.Count; i++)
                if (Flag(unlocked, i, true) && Flag(avoid, i, false)) pickScratch[n++] = i;
            if (n == 0)
            {
                pickScratch[0] = (int)PotionType.Red;
                n = 1;
                preferred = 1;
            }

            int want = Mathf.Min(count, Mathf.Min(n, result.Length));
            int avoidedStart = preferred, avoidedEnd = n, written = 0;
            while (written < want)
            {
                if (preferred > 0)
                {
                    int k = rng.Next(preferred);
                    result[written++] = (PotionType)pickScratch[k];
                    pickScratch[k] = pickScratch[preferred - 1];
                    preferred--;
                }
                else
                {
                    int k = avoidedStart + rng.Next(avoidedEnd - avoidedStart);
                    result[written++] = (PotionType)pickScratch[k];
                    pickScratch[k] = pickScratch[avoidedEnd - 1];
                    avoidedEnd--;
                }
            }
            return written;
        }

        static bool Flag(bool[] flags, int index, bool whenMissing)
        {
            return flags != null && index < flags.Length ? flags[index] : whenMissing;
        }
    }
}
