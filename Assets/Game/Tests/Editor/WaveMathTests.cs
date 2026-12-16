using NUnit.Framework;
using UnityEngine;

namespace PotionGiant.Tests
{
    public class WaveMathTests
    {
        const float Eps = 1e-4f;

        [Test]
        public void PotionsInWave_OneThenTwoThenThree()
        {
            Assert.AreEqual(1, WaveMath.PotionsInWave(1));
            Assert.AreEqual(1, WaveMath.PotionsInWave(2));
            Assert.AreEqual(1, WaveMath.PotionsInWave(3));
            Assert.AreEqual(2, WaveMath.PotionsInWave(4));
            Assert.AreEqual(2, WaveMath.PotionsInWave(7));
            Assert.AreEqual(3, WaveMath.PotionsInWave(8));
            Assert.AreEqual(3, WaveMath.PotionsInWave(50));
        }

        [Test]
        public void PotionsInWave_NeverExceedsTheMaximumOrTheRegionCount()
        {
            for (int wave = 0; wave <= 200; wave++)
            {
                int n = WaveMath.PotionsInWave(wave);
                Assert.GreaterOrEqual(n, 1, "wave " + wave);
                Assert.LessOrEqual(n, WaveMath.MaxPotionsPerWave, "wave " + wave);
                Assert.LessOrEqual(n, RegionMap.RegionCount, "every potion of a wave needs its own region");
                Assert.LessOrEqual(n, PotionCatalog.Count, "every potion of a wave needs its own type");
            }
        }

        [Test]
        public void TellDuration_ShrinksToItsFloor()
        {
            Assert.AreEqual(3.0f, WaveMath.TellDuration(1), Eps);
            Assert.AreEqual(2.85f, WaveMath.TellDuration(2), Eps);
            Assert.AreEqual(2.25f, WaveMath.TellDuration(6), Eps);
            Assert.AreEqual(1.5f, WaveMath.TellDuration(11), Eps);
            Assert.AreEqual(1.5f, WaveMath.TellDuration(12), Eps);
            Assert.AreEqual(1.5f, WaveMath.TellDuration(100), Eps);
        }

        [Test]
        public void TellDuration_NeverGrowsWithTheWave()
        {
            float previous = WaveMath.TellDuration(1);
            for (int wave = 2; wave <= 40; wave++)
            {
                float now = WaveMath.TellDuration(wave);
                Assert.LessOrEqual(now, previous + Eps, "wave " + wave);
                Assert.GreaterOrEqual(now, 1.5f - Eps, "wave " + wave);
                previous = now;
            }
        }

        [Test]
        public void Intensity_GrowsTwelvePercentPerWave()
        {
            Assert.AreEqual(1.0f, WaveMath.Intensity(1), Eps);
            Assert.AreEqual(1.12f, WaveMath.Intensity(2), Eps);
            Assert.AreEqual(1.6f, WaveMath.Intensity(6), Eps);
            Assert.AreEqual(2.08f, WaveMath.Intensity(10), Eps);
        }

        [Test]
        public void CalmDuration_ShrinksToItsFloor()
        {
            Assert.AreEqual(8.0f, WaveMath.CalmDuration(1), Eps);
            Assert.AreEqual(7.5f, WaveMath.CalmDuration(2), Eps);
            Assert.AreEqual(6.0f, WaveMath.CalmDuration(5), Eps);
            Assert.AreEqual(4.0f, WaveMath.CalmDuration(9), Eps);
            Assert.AreEqual(4.0f, WaveMath.CalmDuration(10), Eps);
            Assert.AreEqual(4.0f, WaveMath.CalmDuration(100), Eps);
        }

        [Test]
        public void WaveZeroAndBelowBehaveLikeWaveOne()
        {
            // Wave is 0 during the countdown: G.Flow.Intensity and debug throws must still get sane values.
            Assert.AreEqual(1.0f, WaveMath.Intensity(0), Eps);
            Assert.AreEqual(1.0f, WaveMath.Intensity(-3), Eps);
            Assert.AreEqual(3.0f, WaveMath.TellDuration(0), Eps);
            Assert.AreEqual(8.0f, WaveMath.CalmDuration(0), Eps);
            Assert.AreEqual(1, WaveMath.PotionsInWave(0));
        }

        [Test]
        public void Constants_MatchTheDesign()
        {
            Assert.AreEqual(2.5f, WaveMath.FlightDuration, Eps);
            Assert.AreEqual(8f, WaveMath.CountdownDuration, Eps);
            Assert.AreEqual(6f, WaveMath.PotionGap, Eps);
            Assert.AreEqual(5f, WaveMath.CashOutPromptSeconds, Eps);
            Assert.AreEqual(3, WaveMath.MaxPotionsPerWave);
        }

        [Test]
        public void TellsOfOneWaveNeverOverlap()
        {
            // The giant has one throwing arm: the next tell must start after the previous bottle has left his hand.
            for (int wave = 1; wave <= 40; wave++)
                Assert.Less(WaveMath.TellDuration(wave), WaveMath.PotionGap, "wave " + wave);
        }

        [Test]
        public void ArcPoint_StartsAndEndsOnTheChordAndPeaksInTheMiddle()
        {
            var from = new Vector3(15f, 46f, 5f);
            var to = new Vector3(-60f, 5f, 80f);
            Vector3 start = WaveMath.ArcPoint(from, to, 35f, 0f);
            Vector3 end = WaveMath.ArcPoint(from, to, 35f, 1f);
            Vector3 mid = WaveMath.ArcPoint(from, to, 35f, 0.5f);
            Assert.Less(Vector3.Distance(from, start), 1e-3f);
            Assert.Less(Vector3.Distance(to, end), 1e-3f);
            Assert.AreEqual((from.x + to.x) * 0.5f, mid.x, 1e-3f);
            Assert.AreEqual((from.z + to.z) * 0.5f, mid.z, 1e-3f);
            Assert.AreEqual((from.y + to.y) * 0.5f + 35f, mid.y, 1e-3f);
        }

        [Test]
        public void ArcPoint_StaysAboveTheChord()
        {
            var from = new Vector3(0f, 46f, 0f);
            var to = new Vector3(120f, 5f, 0f);
            for (int i = 1; i < 20; i++)
            {
                float u = i / 20f;
                Vector3 p = WaveMath.ArcPoint(from, to, WaveMath.ArcApex, u);
                Assert.Greater(p.y, Mathf.Lerp(from.y, to.y, u), "u " + u);
            }
        }

        [Test]
        public void WaveSeed_IsStableAndDiffersPerWave()
        {
            Assert.AreEqual(WaveMath.WaveSeed(20261215, 4), WaveMath.WaveSeed(20261215, 4));
            Assert.AreNotEqual(WaveMath.WaveSeed(20261215, 4), WaveMath.WaveSeed(20261215, 5));
            Assert.AreNotEqual(WaveMath.WaveSeed(20261215, 4), WaveMath.WaveSeed(20261216, 4));
        }

        // ------------------------------------------------ PickPotions ------------------------------------------------

        static bool[] Flags(params PotionType[] on)
        {
            var flags = new bool[PotionCatalog.Count];
            foreach (PotionType t in on) flags[(int)t] = true;
            return flags;
        }

        static bool[] All()
        {
            var flags = new bool[PotionCatalog.Count];
            for (int i = 0; i < flags.Length; i++) flags[i] = true;
            return flags;
        }

        [Test]
        public void PickPotions_AreDistinctAndUnlocked()
        {
            bool[] unlocked = Flags(PotionType.Red, PotionType.Blue, PotionType.Green, PotionType.Teal);
            var result = new PotionType[3];
            for (int seed = 0; seed < 200; seed++)
            {
                int n = WaveMath.PickPotions(new System.Random(seed), unlocked, null, 3, result);
                Assert.AreEqual(3, n);
                for (int i = 0; i < n; i++)
                {
                    Assert.IsTrue(unlocked[(int)result[i]], "seed " + seed + " picked a locked potion: " + result[i]);
                    for (int j = i + 1; j < n; j++) Assert.AreNotEqual(result[i], result[j], "seed " + seed);
                }
            }
        }

        [Test]
        public void PickPotions_NeverMoreThanAreUnlocked()
        {
            var result = new PotionType[3];
            int n = WaveMath.PickPotions(new System.Random(1), Flags(PotionType.Red, PotionType.Blue), null, 3, result);
            Assert.AreEqual(2, n);
            Assert.AreNotEqual(result[0], result[1]);
        }

        [Test]
        public void PickPotions_RedIsAlwaysAvailable()
        {
            var result = new PotionType[3];
            int n = WaveMath.PickPotions(new System.Random(7), new bool[PotionCatalog.Count], null, 2, result);
            Assert.AreEqual(1, n);
            Assert.AreEqual(PotionType.Red, result[0]);
        }

        [Test]
        public void PickPotions_NullUnlockTableMeansEverything()
        {
            var result = new PotionType[3];
            var seen = new bool[PotionCatalog.Count];
            for (int seed = 0; seed < 300; seed++)
            {
                int n = WaveMath.PickPotions(new System.Random(seed), null, null, 3, result);
                Assert.AreEqual(3, n);
                for (int i = 0; i < n; i++) seen[(int)result[i]] = true;
            }
            for (int i = 0; i < seen.Length; i++) Assert.IsTrue(seen[i], (PotionType)i + " was never picked in 300 waves");
        }

        [Test]
        public void PickPotions_AvoidsLastWavesPotionsWhenItCan()
        {
            bool[] avoid = Flags(PotionType.Red, PotionType.Yellow, PotionType.Orange);
            var result = new PotionType[3];
            for (int seed = 0; seed < 200; seed++)
            {
                int n = WaveMath.PickPotions(new System.Random(seed), All(), avoid, 3, result);
                Assert.AreEqual(3, n);
                for (int i = 0; i < n; i++) Assert.IsFalse(avoid[(int)result[i]], "seed " + seed + " repeated " + result[i]);
            }
        }

        [Test]
        public void PickPotions_FallsBackToLastWavesPotionsWhenItMust()
        {
            // Level 1: only Red and Blue. Last wave threw Red, so a one-potion wave throws Blue...
            bool[] unlocked = Flags(PotionType.Red, PotionType.Blue);
            var result = new PotionType[3];
            for (int seed = 0; seed < 50; seed++)
            {
                int n = WaveMath.PickPotions(new System.Random(seed), unlocked, Flags(PotionType.Red), 1, result);
                Assert.AreEqual(1, n);
                Assert.AreEqual(PotionType.Blue, result[0]);
            }
            // ...and a two-potion wave still throws both, fresh one first.
            int two = WaveMath.PickPotions(new System.Random(3), unlocked, Flags(PotionType.Red), 2, result);
            Assert.AreEqual(2, two);
            Assert.AreEqual(PotionType.Blue, result[0]);
            Assert.AreEqual(PotionType.Red, result[1]);
            // With a single potion unlocked it repeats instead of throwing nothing.
            int one = WaveMath.PickPotions(new System.Random(3), Flags(PotionType.Red), Flags(PotionType.Red), 1, result);
            Assert.AreEqual(1, one);
            Assert.AreEqual(PotionType.Red, result[0]);
        }

        [Test]
        public void PickPotions_SameSeedSamePotions()
        {
            // Daily Run: the potion order depends only on the seed and the wave.
            var a = new PotionType[3];
            var b = new PotionType[3];
            for (int wave = 1; wave <= 20; wave++)
            {
                int seed = WaveMath.WaveSeed(20261215, wave);
                int na = WaveMath.PickPotions(new System.Random(seed), All(), null, WaveMath.PotionsInWave(wave), a);
                int nb = WaveMath.PickPotions(new System.Random(seed), All(), null, WaveMath.PotionsInWave(wave), b);
                Assert.AreEqual(na, nb);
                for (int i = 0; i < na; i++) Assert.AreEqual(a[i], b[i], "wave " + wave);
            }
        }

        [Test]
        public void PickPotions_RespectsTheResultBufferAndBadInput()
        {
            var small = new PotionType[1];
            Assert.AreEqual(1, WaveMath.PickPotions(new System.Random(1), All(), null, 3, small));
            Assert.AreEqual(0, WaveMath.PickPotions(new System.Random(1), All(), null, 0, small));
            Assert.AreEqual(0, WaveMath.PickPotions(null, All(), null, 2, small));
            Assert.AreEqual(0, WaveMath.PickPotions(new System.Random(1), All(), null, 2, null));
        }
    }
}
