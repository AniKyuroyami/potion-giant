using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Pure wave-scaling maths for the run loop: how many potions, how fast, how long the breathers are, which waves are
    /// rage waves. No state, no scene access: everything here is covered by WaveMathTests. Where a potion lands and
    /// whether it may be thrown at all is decided by ThrowPlanner, which can only make a tell longer, never shorter.
    /// </summary>
    public static class WaveMath
    {
        /// <summary>Seconds a potion spends in the air.</summary>
        public const float FlightDuration = 2.5f;
        /// <summary>Seconds between spawning and the first wave.</summary>
        public const float CountdownDuration = 5f;
        /// <summary>Seconds the "Bank N coins and leave" prompt stays up at the start of a calm phase.</summary>
        public const float CashOutPromptSeconds = 5f;
        /// <summary>The most potions a single wave ever throws (late rage waves).</summary>
        public const int MaxPotionsPerWave = 5;
        /// <summary>The most potions that are in the giant's hand, in the air or running as a disaster at the same time.</summary>
        public const int MaxPotionsAtOnce = 4;
        /// <summary>The shortest tell of any wave.</summary>
        public const float MinTell = 1.4f;
        /// <summary>Every Nth wave is a rage wave: the giant roars, throws more and faster, coins count double.</summary>
        public const int RageEvery = 5;
        /// <summary>From this wave on it is sudden death: shortest breathers, no let-up in the music.</summary>
        public const int SuddenDeathWave = 10;
        public const int RageCoinMultiplier = 2;
        /// <summary>Height of the projectile's arc above the straight line from the bottle to the target.</summary>
        public const float ArcApex = 35f;

        public static bool IsRage(int wave) { return wave > 0 && wave % RageEvery == 0; }
        public static bool IsSuddenDeath(int wave) { return wave >= SuddenDeathWave; }

        /// <summary>1 potion in wave 1, 2 in waves 2-3, 3 in waves 4-7, then 4. A rage wave throws one more.</summary>
        public static int PotionsInWave(int wave)
        {
            int n = wave <= 1 ? 1 : wave <= 3 ? 2 : wave <= 7 ? 3 : 4;
            if (IsRage(wave)) n++;
            return Mathf.Min(n, MaxPotionsPerWave);
        }

        /// <summary>How many potions may overlap: 2 from wave 2, 3 from wave 4, 4 from wave 8 and in every rage wave.</summary>
        public static int PotionsAtOnce(int wave)
        {
            if (wave <= 1) return 1;
            if (wave >= 8 || IsRage(wave)) return MaxPotionsAtOnce;
            return wave <= 3 ? 2 : 3;
        }

        /// <summary>
        /// How long the giant holds the bottle up at least: 3.0 s in wave 1, 0.18 s less every wave, 20% less again in a
        /// rage wave, never below MinTell. ThrowPlanner makes it longer when the way to safety is longer.
        /// </summary>
        public static float TellDuration(int wave)
        {
            float tell = 3f - 0.18f * (Mathf.Max(1, wave) - 1);
            if (IsRage(wave)) tell *= 0.8f;
            return Mathf.Max(MinTell, tell);
        }

        /// <summary>
        /// Seconds from one tell to the next inside a wave: 6.5 s in wave 2 down to 3 s; a rage wave is a third faster.
        /// The giant has one throwing arm, so GameManager also waits until the previous bottle has left his hand.
        /// </summary>
        public static float PotionGap(int wave)
        {
            float gap = 7f - 0.5f * (Mathf.Max(1, wave) - 1);
            if (IsRage(wave)) gap *= 0.67f;
            return Mathf.Max(3f, gap);
        }

        /// <summary>Damage and spawn-rate multiplier: 1 + 0.12 per wave after the first. Never applied to durations.</summary>
        public static float Intensity(int wave)
        {
            return 1f + 0.12f * (Mathf.Max(1, wave) - 1);
        }

        /// <summary>
        /// Breather after a wave: 6 s, down to 5 s; one second more while the cash-out offer is up, so the decision to
        /// bank always gets its full prompt. Sudden death keeps the 5 s minimum.
        /// </summary>
        public static float CalmDuration(int wave, bool cashOutOffered)
        {
            float calm = IsSuddenDeath(wave) ? 5f : Mathf.Max(5f, 6f - 0.2f * (Mathf.Max(1, wave) - 1));
            return cashOutOffered ? Mathf.Max(calm + 1f, CashOutPromptSeconds) : calm;
        }

        /// <summary>Coins for a lethal hit that missed the player by under two metres.</summary>
        public static int CloseCallBonus(int wave)
        {
            int coins = 4 + Mathf.Max(1, wave);
            return IsRage(wave) ? coins * RageCoinMultiplier : coins;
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
