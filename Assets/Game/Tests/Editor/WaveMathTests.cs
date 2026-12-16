using NUnit.Framework;
using UnityEngine;

namespace PotionGiant.Tests
{
    public class WaveMathTests
    {
        const float Eps = 1e-4f;

        [Test]
        public void PotionsInWave_GrowWithTheWaveAndRageWavesThrowOneMore()
        {
            int[] expected = { 1, 2, 2, 3, 4, 3, 3, 4, 4, 5, 4, 4, 4, 4, 5 };
            for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], WaveMath.PotionsInWave(i + 1), "wave " + (i + 1));
        }

        [Test]
        public void PotionsInWave_NeverExceedsTheMaximum()
        {
            for (int wave = 0; wave <= 200; wave++)
            {
                int n = WaveMath.PotionsInWave(wave);
                Assert.GreaterOrEqual(n, 1, "wave " + wave);
                Assert.LessOrEqual(n, WaveMath.MaxPotionsPerWave, "wave " + wave);
                Assert.LessOrEqual(n, PotionCatalog.Count, "every potion of a wave can be another one");
            }
        }

        [Test]
        public void PotionsOverlapFromWaveTwoAndReachFourAtOnce()
        {
            Assert.AreEqual(1, WaveMath.PotionsAtOnce(1));
            Assert.AreEqual(2, WaveMath.PotionsAtOnce(2));
            Assert.AreEqual(3, WaveMath.PotionsAtOnce(4));
            Assert.AreEqual(4, WaveMath.PotionsAtOnce(5), "rage");
            Assert.AreEqual(3, WaveMath.PotionsAtOnce(6));
            for (int wave = 8; wave <= 60; wave++) Assert.AreEqual(WaveMath.MaxPotionsAtOnce, WaveMath.PotionsAtOnce(wave), "wave " + wave);
        }

        [Test]
        public void RageIsEveryFifthWaveAndSuddenDeathStartsAtTen()
        {
            for (int wave = -5; wave <= 40; wave++)
            {
                Assert.AreEqual(wave > 0 && wave % 5 == 0, WaveMath.IsRage(wave), "wave " + wave);
                Assert.AreEqual(wave >= 10, WaveMath.IsSuddenDeath(wave), "wave " + wave);
            }
        }

        [Test]
        public void TellDuration_ShrinksToItsFloor()
        {
            Assert.AreEqual(3.0f, WaveMath.TellDuration(1), Eps);
            Assert.AreEqual(2.82f, WaveMath.TellDuration(2), Eps);
            Assert.AreEqual((3f - 0.18f * 4f) * 0.8f, WaveMath.TellDuration(5), Eps, "rage wave");
            Assert.AreEqual(WaveMath.MinTell, WaveMath.TellDuration(11), Eps);
            Assert.AreEqual(WaveMath.MinTell, WaveMath.TellDuration(100), Eps);
        }

        [Test]
        public void TellDuration_NeverGrowsOutsideRageWaves()
        {
            float previous = WaveMath.TellDuration(1);
            for (int wave = 2; wave <= 40; wave++)
            {
                float now = WaveMath.TellDuration(wave);
                Assert.GreaterOrEqual(now, WaveMath.MinTell - Eps, "wave " + wave);
                Assert.LessOrEqual(now, previous + Eps, "wave " + wave);
                if (!WaveMath.IsRage(wave)) previous = now;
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
        public void CalmDuration_StaysBetweenFiveAndSevenSeconds()
        {
            Assert.AreEqual(6f, WaveMath.CalmDuration(1, false), Eps);
            Assert.AreEqual(7f, WaveMath.CalmDuration(1, true), Eps);
            for (int wave = 0; wave <= 60; wave++)
            {
                float plain = WaveMath.CalmDuration(wave, false), offer = WaveMath.CalmDuration(wave, true);
                Assert.GreaterOrEqual(plain, 5f - Eps, "wave " + wave);
                Assert.LessOrEqual(plain, 7f + Eps, "wave " + wave);
                Assert.GreaterOrEqual(offer, plain, "wave " + wave);
                Assert.LessOrEqual(offer, 7f + Eps, "wave " + wave);
                Assert.GreaterOrEqual(offer, WaveMath.CashOutPromptSeconds, "the offer must fit into the calm, wave " + wave);
            }
        }

        [Test]
        public void WaveZeroAndBelowBehaveLikeWaveOne()
        {
            // Wave is 0 during the countdown: G.Flow.Intensity and debug throws must still get sane values.
            Assert.AreEqual(1.0f, WaveMath.Intensity(0), Eps);
            Assert.AreEqual(1.0f, WaveMath.Intensity(-3), Eps);
            Assert.AreEqual(3.0f, WaveMath.TellDuration(0), Eps);
            Assert.AreEqual(6.0f, WaveMath.CalmDuration(0, false), Eps);
            Assert.AreEqual(1, WaveMath.PotionsInWave(0));
            Assert.AreEqual(1, WaveMath.PotionsAtOnce(0));
        }

        [Test]
        public void Constants_MatchTheDesign()
        {
            Assert.AreEqual(2.5f, WaveMath.FlightDuration, Eps);
            Assert.AreEqual(5f, WaveMath.CountdownDuration, Eps);
            Assert.AreEqual(5f, WaveMath.CashOutPromptSeconds, Eps);
            Assert.AreEqual(4, WaveMath.MaxPotionsAtOnce);
            Assert.LessOrEqual(WaveScheduler.FirstTellDelay, 2f, "first throw within two seconds of the wave start");
            Assert.AreEqual(2, WaveMath.RageCoinMultiplier);
        }

        [Test]
        public void PotionGap_LeavesRoomForTheTellAndNeverDropsBelowThree()
        {
            for (int wave = 1; wave <= 40; wave++)
            {
                Assert.GreaterOrEqual(WaveMath.PotionGap(wave), 3f, "wave " + wave);
                Assert.LessOrEqual(WaveMath.PotionGap(wave), 7f, "wave " + wave);
                Assert.Less(WaveMath.TellDuration(wave), WaveMath.PotionGap(wave), "one throwing arm, wave " + wave);
            }
        }

        [Test]
        public void CloseCallBonus_GrowsAndDoublesInRage()
        {
            Assert.AreEqual(5, WaveMath.CloseCallBonus(1));
            Assert.AreEqual(5, WaveMath.CloseCallBonus(0));
            Assert.AreEqual(18, WaveMath.CloseCallBonus(5));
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

    /// <summary>Aim and fairness of the giant's throws, swept over the whole island and played through as whole runs.</summary>
    public class ThrowPlannerTests
    {
        const float Eps = 1e-3f;

        // ------------------------------------------------ the island's refuges ------------------------------------------------

        static void Add(System.Collections.Generic.List<RefugeSpot> list, RefugeKind kind, Region region, float radius, float offset)
        {
            Vector3 p = RegionMap.Point(region, radius, offset);
            if (kind == RefugeKind.Lookout) p.y = Mathf.Max(0f, p.y) + RegionMap.LookoutDeckAboveBase - 0.3f;
            else if (p.y < 0.4f) p.y = 0.4f;        // bunkers and circles in the swamp stand on a footing above the water
            list.Add(new RefugeSpot(kind, p));
        }

        /// <summary>The same 26 refuges Tools/blender/make_map.py places.</summary>
        static RefugeSpot[] Refuges()
        {
            var l = new System.Collections.Generic.List<RefugeSpot>();
            foreach (Region r in new[] { Region.Village, Region.Forest, Region.Swamp, Region.Ruins })
            {
                Add(l, RefugeKind.Lookout, r, 72f, -13f);
                Add(l, RefugeKind.Lookout, r, 122f, 12f);
            }
            Add(l, RefugeKind.Shelter, Region.Forest, 60f, 10f);
            Add(l, RefugeKind.Shelter, Region.Forest, 115f, -12f);
            Add(l, RefugeKind.Shelter, Region.Swamp, 62f, 14f);
            Add(l, RefugeKind.Shelter, Region.Swamp, 112f, -12f);
            Add(l, RefugeKind.Shelter, Region.Cliffs, 60f, -10f);
            Add(l, RefugeKind.Shelter, Region.Cliffs, 112f, 8f);
            Add(l, RefugeKind.Shelter, Region.Cliffs, 132f, -14f);
            Add(l, RefugeKind.Shelter, Region.Village, 106f, 17f);
            Add(l, RefugeKind.Shelter, Region.Ruins, 100f, 15f);
            Add(l, RefugeKind.Clearing, Region.Forest, 93f, 2f);
            Add(l, RefugeKind.Clearing, Region.Forest, 50f, -22f);
            Add(l, RefugeKind.Clearing, Region.Forest, 138f, 24f);
            Add(l, RefugeKind.Clearing, Region.Village, 62f, 0f);
            Add(l, RefugeKind.Clearing, Region.Village, 128f, -20f);
            Add(l, RefugeKind.Clearing, Region.Ruins, 64f, -14f);
            Add(l, RefugeKind.Clearing, Region.Ruins, 126f, -2f);
            Add(l, RefugeKind.Clearing, Region.Swamp, 90f, 0f);
            Add(l, RefugeKind.Clearing, Region.Cliffs, 50f, 22f);
            Assert.AreEqual(26, l.Count);
            return l.ToArray();
        }

        static ThrowSituation Situation(Vector3 player, Vector3 velocity = default(Vector3), float intensity = 1f)
        {
            RefugeSpot[] refuges = Refuges();
            return new ThrowSituation { player = player, velocity = velocity, intensity = intensity, refuges = refuges, refugeCount = refuges.Length };
        }

        static Vector3 Ground(float radius, float blenderDeg)
        {
            float a = blenderDeg * Mathf.Deg2Rad;
            float x = -Mathf.Cos(a) * radius, z = -Mathf.Sin(a) * radius;
            return new Vector3(x, RegionMap.GroundHeight(x, z), z);
        }

        static float Flat(Vector3 a, Vector3 b) { return Mathf.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z)); }

        static bool[] Unlocked(params PotionType[] on)
        {
            var flags = new bool[PotionCatalog.Count];
            for (int i = 0; i < flags.Length; i++) flags[i] = on.Length == 0;
            foreach (PotionType t in on) flags[(int)t] = true;
            return flags;
        }

        // ------------------------------------------------ aim ------------------------------------------------

        [Test]
        public void TheMainPotionLandsFiveToTwelveMetresFromThePlayerEverywhere()
        {
            int tested = 0;
            for (float radius = 25f; radius <= 148f; radius += 3f)
                for (float deg = 0f; deg < 360f; deg += 7.5f)
                {
                    Vector3 p = Ground(radius, deg);
                    if (p.y < -0.5f) continue;
                    for (int v = 0; v < 5; v++)
                    {
                        Vector3 velocity = Vector3.zero;
                        if (v > 0)
                        {
                            float h = (v * 90f + deg) * Mathf.Deg2Rad, speed = v < 3 ? 4.2f : 7f;
                            velocity = new Vector3(Mathf.Sin(h) * speed, 0f, Mathf.Cos(h) * speed);
                        }
                        ThrowSituation s = Situation(p, velocity);
                        s.yawDeg = deg;
                        Vector3 t = ThrowPlanner.LandingPoint(s, ThrowRole.AtPlayer, -30f + 15f * v, 0.25f * v);
                        string at = "r " + radius + " deg " + deg + " v " + v + " -> " + t;
                        float d = Flat(p, t);
                        Assert.GreaterOrEqual(d, 4f, "too close, " + at);
                        Assert.LessOrEqual(d, ThrowPlanner.MaxDistance + 0.6f, "not at the player, " + at);
                        float r = RegionMap.Radius(t);
                        Assert.Greater(r, RegionMap.RoadOuter, "in the pit or on the road, " + at);
                        Assert.Less(r, RegionMap.RegionOuter, "off the island, " + at);
                        Assert.GreaterOrEqual(t.y, RegionMap.SeaLevel - ThrowPlanner.WadingDepth, "deep water, " + at);
                        Assert.AreEqual(RegionMap.RegionAt(p), RegionMap.RegionAt(t), "another region, " + at);
                        tested++;
                    }
                }
            Assert.Greater(tested, 5000);
        }

        [Test]
        public void ARunningPlayerIsLed()
        {
            Vector3 p = RegionMap.Point(Region.Village, 80f);
            Vector3 v = new Vector3(5f, 0f, 0f);
            Vector3 t = ThrowPlanner.LandingPoint(Situation(p, v), ThrowRole.AtPlayer, 0f, 0f);
            Assert.Greater(t.x, p.x + 8f, "ahead of him");
            Vector3 further = ThrowPlanner.LandingPoint(Situation(p, v), ThrowRole.Ahead, 0f, 0f);
            Assert.Greater(Flat(p, further), Flat(p, t) + 2f, "the second one waits further on");
        }

        [Test]
        public void EveryRoleLandsOnUsableGroundNearThePlayer()
        {
            foreach (ThrowRole role in System.Enum.GetValues(typeof(ThrowRole)))
                for (float radius = 25f; radius <= 148f; radius += 6f)
                    for (float deg = 0f; deg < 360f; deg += 10f)
                    {
                        Vector3 p = Ground(radius, deg);
                        Vector3 t = ThrowPlanner.LandingPoint(Situation(p, new Vector3(4f, 0f, 2f)), role, 20f, 0.5f);
                        string at = role + " r " + radius + " deg " + deg + " -> " + t;
                        Assert.IsTrue(ThrowPlanner.Landable(t.x, t.z), at);
                        Assert.LessOrEqual(Flat(p, t), 41f, at);
                        Assert.GreaterOrEqual(Flat(p, t), 4f, at);
                    }
        }

        [Test]
        public void ANeighbourPotionLandsAcrossTheBorder()
        {
            // 8 m from the border between the village and the region next to it.
            Vector3 p = RegionMap.Point(Region.Village, 80f, 30f);
            Vector3 t = ThrowPlanner.LandingPoint(Situation(p), ThrowRole.Neighbour, 0f, 0f);
            Assert.AreNotEqual(Region.Village, RegionMap.RegionAt(t));
        }

        [Test]
        public void BorderBearingPointsAcrossTheNearestBorder()
        {
            for (float deg = 1f; deg < 360f; deg += 5f)
            {
                Vector3 p = Ground(90f, deg);
                float metres;
                float b = ThrowPlanner.BorderBearing(p, out metres) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Sin(b), 0f, Mathf.Cos(b));
                Assert.AreNotEqual(RegionMap.RegionAt(p), RegionMap.RegionAt(p + dir * (metres + 1.5f)), "deg " + deg);
                Assert.AreEqual(RegionMap.RegionAt(p), RegionMap.RegionAt(p + dir * Mathf.Max(0f, metres - 1.5f)), "deg " + deg);
            }
        }

        // ------------------------------------------------ the numbers fairness is built on ------------------------------------------------

        [Test]
        public void FloodSecondsIsTheInverseOfTheFlood()
        {
            foreach (float mul in new[] { 1f, 1.25f, 2f, 2.5f })
                for (float level = 0.5f; level < 11.9f; level += 0.5f)
                    Assert.AreEqual(level, FloodDisaster.LevelAt(ThrowPlanner.FloodSeconds(level, mul), mul), 0.02f, "level " + level + " x" + mul);
        }

        [Test]
        public void TheAdvisedRefugeAlwaysSurvives()
        {
            foreach (RefugeSpot r in Refuges())
                for (int t = 0; t < PotionCatalog.Count; t++)
                    if (Refuge.Protects(r.kind, (PotionType)t)) Assert.IsTrue(ThrowPlanner.Survives(r, (PotionType)t), r.kind + " " + (PotionType)t);
            var low = new RefugeSpot(RefugeKind.Clearing, new Vector3(0f, 5.3f, -62f));
            Assert.IsFalse(ThrowPlanner.Survives(low, PotionType.Blue), "a stone circle floods");
            Assert.IsFalse(ThrowPlanner.Survives(low, PotionType.Orange), "nothing keeps the meteors out");
            var deck = new RefugeSpot(RefugeKind.Lookout, new Vector3(0f, 19f, -72f));
            Assert.IsFalse(ThrowPlanner.Survives(deck, PotionType.Yellow), "the highest point of the region");
            Assert.IsFalse(ThrowPlanner.Survives(deck, PotionType.White));
        }

        // ------------------------------------------------ fairness ------------------------------------------------

        [Test]
        public void AloneThereIsAlwaysAFairPotionEverywhereInEveryWave()
        {
            // Also for a new profile, which only has the fire and the flood potion.
            PotionType[] starter = { PotionType.Red, PotionType.Blue };
            var all = new PotionType[PotionCatalog.Count];
            for (int i = 0; i < all.Length; i++) all[i] = (PotionType)(all.Length - 1 - i);
            for (int wave = 1; wave <= 20; wave++)
                for (float radius = 24f; radius <= 148f; radius += 6f)
                    for (float deg = 0f; deg < 360f; deg += 10f)
                    {
                        ThrowSituation s = Situation(Ground(radius, deg), Vector3.zero, WaveMath.Intensity(wave));
                        ThrowPlan plan;
                        string at = "wave " + wave + " r " + radius + " deg " + deg;
                        Assert.IsTrue(ThrowPlanner.Choose(starter, 2, null, ThrowRole.AtPlayer, 0f, 0.5f, WaveMath.TellDuration(wave), s, out plan), at);
                        CheckAlone(plan, s, at);
                        Assert.IsTrue(ThrowPlanner.Choose(all, all.Length, null, ThrowRole.AtPlayer, 0f, 0.5f, WaveMath.TellDuration(wave), s, out plan), at);
                        CheckAlone(plan, s, at);
                    }
        }

        /// <summary>Recomputes the time budget without the planner's own bookkeeping.</summary>
        static void CheckAlone(ThrowPlan plan, ThrowSituation s, string at)
        {
            Assert.IsTrue(plan.fair, at);
            Assert.LessOrEqual(plan.tell, ThrowPlanner.MaxTellAlone + Eps, at);
            if (plan.refuge == ThrowPlanner.StayPut)
            {
                Assert.IsTrue(ThrowPlanner.SafeWhereHeStands(plan.type, s.player), at);
                return;
            }
            RefugeSpot r = s.refuges[plan.refuge];
            Assert.IsTrue(Refuge.Protects(r.kind, plan.type), at + ": " + r.kind + " against " + plan.type);
            float way = Flat(s.player, r.point);
            float run = way <= 3f ? 0f : way * 1.25f / 5f;
            float budget = plan.tell + WaveMath.FlightDuration + ThrowPlanner.Grace(plan.type, s, plan.target, r);
            Assert.LessOrEqual(run + 1.5f, budget + Eps, at + ": " + plan.type + " needs " + (run + 1.5f) + " s, has " + budget + " s");
        }

        [Test]
        public void EveryPotionIsThrownSomewhereAndMostPlacesOfferAtLeastThree()
        {
            var seen = new int[PotionCatalog.Count];
            int places = 0, poor = 0;
            for (float radius = 27f; radius <= 145f; radius += 5f)
                for (float deg = 0f; deg < 360f; deg += 9f)
                {
                    ThrowSituation s = Situation(Ground(radius, deg));
                    int fair = 0;
                    for (int t = 0; t < PotionCatalog.Count; t++)
                    {
                        var type = (PotionType)t;
                        if (!ThrowPlanner.Matters(type, s.player)) continue;
                        Vector3 target = ThrowPlanner.LandingPoint(s, ThrowRole.AtPlayer, 0f, 0.5f);
                        if (!ThrowPlanner.Evaluate(type, target, 3f, ThrowPlanner.MaxTell, s).fair) continue;
                        fair++;
                        seen[t]++;
                    }
                    places++;
                    if (fair < 3) poor++;
                }
            string text = "fair alone, of " + places + " places:";
            for (int t = 0; t < seen.Length; t++) text += " " + (PotionType)t + " " + seen[t];
            System.Console.WriteLine(text + " | fewer than three: " + poor);
            for (int t = 0; t < seen.Length; t++) Assert.Greater(seen[t], places / 20, (PotionType)t + " is hardly ever fair. " + text);
            Assert.Less(poor, places / 10, poor + " of " + places + " places offer fewer than three potions");
        }

        [Test]
        public void ATellIsMadeLongerNeverShorter()
        {
            for (float deg = 0f; deg < 360f; deg += 15f)
            {
                ThrowSituation s = Situation(Ground(80f, deg));
                for (int t = 0; t < PotionCatalog.Count; t++)
                {
                    ThrowPlan plan = ThrowPlanner.Evaluate((PotionType)t, Ground(88f, deg), 2f, ThrowPlanner.MaxTell, s);
                    Assert.GreaterOrEqual(plan.tell, 2f, (PotionType)t + " deg " + deg);
                    if (plan.fair) Assert.GreaterOrEqual(plan.tell, plan.tellNeeded - Eps, (PotionType)t + " deg " + deg);
                }
            }
        }

        [Test]
        public void AFloodIsNotThrownWhileTheBlizzardKeepsThePlayerIndoors()
        {
            foreach (RefugeSpot r in Refuges())
            {
                if (r.kind != RefugeKind.Shelter || r.point.y > 10f) continue;      // the cliff bunkers stand above the water
                ThrowSituation s = Situation(r.point);
                s.threats[0] = new PotionThreat { type = PotionType.White, landsIn = -3f, endsIn = 27f, target = r.point };
                s.threatCount = 1;
                Vector3 impact = r.point + new Vector3(8f, 0f, 0f);
                Assert.IsFalse(ThrowPlanner.Evaluate(PotionType.Blue, impact, 1.4f, ThrowPlanner.MaxTell, s).fair, "from the bunker at " + r.point);
                // The lightning potion is fine: he is already in the right place.
                ThrowPlan plan = ThrowPlanner.Evaluate(PotionType.Yellow, impact, 1.4f, ThrowPlanner.MaxTell, s);
                Assert.IsTrue(plan.fair, "from the bunker at " + r.point);
                Assert.IsTrue(plan.official);
                Assert.AreEqual(1.4f, plan.tell, Eps);
            }
        }

        [Test]
        public void OneDisasterOfEachKindAtATime()
        {
            ThrowSituation s = Situation(RegionMap.Point(Region.Village, 70f));
            s.threats[0] = new PotionThreat { type = PotionType.Red, landsIn = -3f, endsIn = 20f, target = s.player };
            s.threatCount = 1;
            ThrowPlan plan;
            Assert.IsFalse(ThrowPlanner.Choose(new[] { PotionType.Red }, 1, null, ThrowRole.AtPlayer, 0f, 0f, 3f, s, out plan));
        }

        // ------------------------------------------------ whole runs ------------------------------------------------

        sealed class RunStats
        {
            public int thrown, dropped, longTells, official, maxAtOnce, quiet;
            public float seconds, longestWave;
            public readonly int[] types = new int[PotionCatalog.Count];

            public string Describe(string name)
            {
                string text = name + ": " + thrown + " potions, " + dropped + " dropped, " + longTells + " longer tells, " + official + " official, "
                              + maxAtOnce + " at once, " + (int)seconds + " s, longest wave " + (int)longestWave + " s |";
                for (int i = 0; i < types.Length; i++) text += " " + (PotionType)i + " " + types[i];
                return text;
            }
        }

        /// <summary>
        /// Plays waves with a runner who reacts after 1.2 s and covers 4 m of map per second (5 m/s on a way 1.25 times as
        /// long) to the refuge the planner had in mind. He must be in a place that survives every disaster before its grace
        /// time is over, for the whole run.
        /// </summary>
        static RunStats Play(int seed, bool[] unlocked, int waves, float coldMul, float floodMul)
        {
            const float dt = 0.1f;
            var stats = new RunStats();
            var rng = new System.Random(seed);
            var scheduler = new WaveScheduler();
            var last = new bool[PotionCatalog.Count];
            ThrowSituation s = Situation(RegionMap.Point(Region.Village, 34f));
            s.coldFillMul = coldMul;
            s.floodRiseMul = floodMul;
            var outside = new float[PotionCatalog.Count];   // seconds he has been out in this disaster without a break
            for (int wave = 1; wave <= waves; wave++)
            {
                s.intensity = WaveMath.Intensity(wave);
                s.combos = wave >= ComboRules.FirstWave;
                scheduler.Begin(wave, seed, unlocked, last);
                int planned = scheduler.Planned;
                float clock = 0f, telling = 0f, react = 0f;
                int goal = ThrowPlanner.StayPut;
                Vector3 stroll = RegionMap.RandomPoint((Region)rng.Next(5), rng, 34f, 140f, 34f);
                for (int i = 0; i < outside.Length; i++) outside[i] = 0f;
                while (!scheduler.Done || s.threatCount > 0)
                {
                    clock += dt;
                    Assert.Less(clock, 400f, "wave " + wave + " never ends, seed " + seed);
                    for (int i = s.threatCount - 1; i >= 0; i--)
                    {
                        s.threats[i].landsIn -= dt;
                        s.threats[i].endsIn -= dt;
                        if (s.threats[i].endsIn > 0f) continue;
                        outside[(int)s.threats[i].type] = 0f;
                        s.threatCount--;
                        for (int k = i; k < s.threatCount; k++) s.threats[k] = s.threats[k + 1];
                    }
                    telling -= dt;
                    s.telling = telling > 0f;
                    if (s.threatCount == 0) scheduler.Hurry(0.5f);
                    ThrowPlan plan;
                    if (scheduler.Tick(dt, s, out plan))
                    {
                        string at = "seed " + seed + " wave " + wave + " " + plan.type + " at " + s.player;
                        Assert.IsTrue(plan.fair, at);
                        Assert.IsFalse(s.IsActive(plan.type), "still running: " + at);
                        Assert.LessOrEqual(s.threatCount + 1, WaveMath.PotionsAtOnce(wave), at);
                        Assert.GreaterOrEqual(plan.tell, WaveMath.TellDuration(wave) - Eps, at);
                        s.threats[s.threatCount++] = new PotionThreat
                        {
                            type = plan.type, target = plan.target, landsIn = plan.tell + WaveMath.FlightDuration,
                            endsIn = plan.tell + WaveMath.FlightDuration + ThrowPlanner.Duration(plan.type),
                        };
                        telling = plan.tell;
                        goal = plan.refuge;
                        react = 1.2f;
                        stats.thrown++;
                        stats.types[(int)plan.type]++;
                        if (plan.official) stats.official++;
                        if (plan.tell > WaveMath.TellDuration(wave) + 0.01f) stats.longTells++;
                        stats.maxAtOnce = Mathf.Max(stats.maxAtOnce, s.threatCount);
                    }

                    // ---- he runs ----
                    react -= dt;
                    Vector3 to = goal >= 0 ? s.refuges[goal].point : s.player;
                    if (s.threatCount == 0) to = stroll;                        // nothing to fear: he looks around
                    bool hold = false;                                          // another disaster he must sit out first
                    if (goal >= 0)
                        for (int i = 0; i < s.threatCount - 1; i++)
                            if (!ThrowPlanner.Survives(s.refuges[goal], s.threats[i].type)) hold = true;
                    Vector3 from = s.player;
                    if (react <= 0f && !hold)
                    {
                        float dx = to.x - s.player.x, dz = to.z - s.player.z;
                        float m = Mathf.Sqrt(dx * dx + dz * dz), step = 4f * dt;
                        if (m > step)
                        {
                            float x = s.player.x + dx / m * step, z = s.player.z + dz / m * step;
                            s.player = new Vector3(x, RegionMap.GroundHeight(x, z), z);
                        }
                        else s.player = to;
                    }
                    s.velocity = new Vector3((s.player.x - from.x) / dt, 0f, (s.player.z - from.z) / dt);

                    // ---- is he safe? ----
                    int inside = -1;
                    for (int i = 0; i < s.refugeCount; i++)
                        if (Flat(s.player, s.refuges[i].point) <= 4f && (inside < 0 || i == goal)) inside = i;
                    for (int i = 0; i < s.threatCount; i++)
                    {
                        PotionThreat t = s.threats[i];
                        int k = (int)t.type;
                        if (t.landsIn > 0f || t.endsIn < 0.6f) continue;
                        if ((inside >= 0 && ThrowPlanner.Survives(s.refuges[inside], t.type)) || ThrowPlanner.SafeWhereHeStands(t.type, s.player))
                        {
                            outside[k] = 0f;
                            continue;
                        }
                        // Outside: fine while the grace time runs, or on a quick dash from one safe place to the next.
                        outside[k] += dt;
                        RefugeSpot r = goal >= 0 ? s.refuges[goal] : new RefugeSpot(RefugeKind.Clearing, s.player);
                        float grace = ThrowPlanner.Grace(t.type, s, t.target, r);
                        float dash = t.type == PotionType.Blue ? 0f : ThrowPlanner.Exposure(t.type, s, s.player, r);
                        Assert.IsTrue(-t.landsIn <= grace + 0.5f || outside[k] <= dash + 0.5f, "caught by " + t.type + " " + (-t.landsIn)
                            + " s after it landed (grace " + grace + "), seed " + seed + " wave " + wave + " at " + s.player + " running to "
                            + (goal >= 0 ? r.kind + " " + r.point : "nothing"));
                    }
                }
                for (int i = 0; i < last.Length; i++) last[i] = scheduler.WasUsed((PotionType)i);
                stats.dropped += planned - scheduler.Planned;
                stats.seconds += clock;
                stats.longestWave = Mathf.Max(stats.longestWave, clock);
            }
            return stats;
        }

        [Test]
        public void ARunnerWhoGoesWhereHeIsToldSurvivesTwentyWaves()
        {
            int thrown = 0, atOnce = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                RunStats s = Play(seed, Unlocked(), 20, 1f, 1f);
                thrown += s.thrown;
                atOnce = Mathf.Max(atOnce, s.maxAtOnce);
                if (seed <= 4) System.Console.WriteLine(s.Describe("all potions, seed " + seed));
            }
            Assert.GreaterOrEqual(thrown / 40, 50, "twenty waves should throw plenty");
            Assert.AreEqual(WaveMath.MaxPotionsAtOnce, atOnce, "late waves reach four potions at once");
        }

        [Test]
        public void ANewPlayerWithTwoPotionsSurvivesTenWaves()
        {
            for (int seed = 1; seed <= 40; seed++)
            {
                RunStats s = Play(seed, Unlocked(PotionType.Red, PotionType.Blue), 10, 1f, 1f);
                if (seed <= 2) System.Console.WriteLine(s.Describe("new profile, seed " + seed));
            }
        }

        [Test]
        public void SnowAndRainDoNotBreakFairness()
        {
            for (int seed = 100; seed < 120; seed++)
            {
                Play(seed, Unlocked(), 15, 1.5f, 1f);       // snow: the cold bites faster
                Play(seed, Unlocked(), 15, 1f, 1.25f);      // rain: the flood rises faster
            }
        }

        [Test]
        public void TheSameSeedPrefersTheSamePotions()
        {
            var a = new WaveScheduler();
            var b = new WaveScheduler();
            ThrowSituation s = Situation(RegionMap.Point(Region.Forest, 80f));
            for (int wave = 1; wave <= 12; wave++)
            {
                a.Begin(wave, 20261215, Unlocked(), null);
                b.Begin(wave, 20261215, Unlocked(), null);
                ThrowPlan pa, pb;
                Assert.IsTrue(a.Tick(1f, s, out pa));
                Assert.IsTrue(b.Tick(1f, s, out pb));
                Assert.AreEqual(pa.type, pb.type);
                Assert.AreEqual(pa.target, pb.target);
            }
        }
    }
}
