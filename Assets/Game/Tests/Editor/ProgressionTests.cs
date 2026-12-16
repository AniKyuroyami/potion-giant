using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace PotionGiant.Tests
{
    /// <summary>Levels, unlocks, coins, perks, the Daily Run, the end of a run and the bonus objectives. No scene, no save file.</summary>
    public class ProgressionTests
    {
        static readonly DateTime Today = new DateTime(2026, 3, 7);

        // ------------------------------------------------ levels ------------------------------------------------

        [TestCase(0, 1)]
        [TestCase(1, 1)]
        [TestCase(2, 2)]
        [TestCase(5, 2)]
        [TestCase(6, 3)]
        [TestCase(11, 3)]
        [TestCase(12, 4)]
        [TestCase(20, 5)]
        [TestCase(30, 6)]
        [TestCase(42, 7)]
        [TestCase(56, 8)]
        [TestCase(71, 8)]
        [TestCase(72, 9)]
        [TestCase(89, 9)]
        [TestCase(90, 10)]
        [TestCase(5000, 10)]
        [TestCase(-5, 1)]
        public void LevelForXp_FollowsTheTable(int xp, int level)
        {
            Assert.AreEqual(level, ProgressionRules.LevelForXp(xp));
        }

        [Test]
        public void XpToNextLevel_CountsDownAndIsZeroAtTheTop()
        {
            Assert.AreEqual(2, ProgressionRules.XpToNextLevel(0));
            Assert.AreEqual(1, ProgressionRules.XpToNextLevel(1));
            Assert.AreEqual(4, ProgressionRules.XpToNextLevel(2));
            Assert.AreEqual(1, ProgressionRules.XpToNextLevel(89));
            Assert.AreEqual(0, ProgressionRules.XpToNextLevel(90));
            Assert.AreEqual(0, ProgressionRules.XpToNextLevel(400));
        }

        [Test]
        public void LevelProgress_RunsFromZeroToOneWithinALevel()
        {
            Assert.AreEqual(0f, ProgressionRules.LevelProgress01(0), 1e-4f);
            Assert.AreEqual(0.5f, ProgressionRules.LevelProgress01(1), 1e-4f);
            Assert.AreEqual(0f, ProgressionRules.LevelProgress01(2), 1e-4f);
            Assert.AreEqual(0.5f, ProgressionRules.LevelProgress01(4), 1e-4f);
            Assert.AreEqual(1f, ProgressionRules.LevelProgress01(90), 1e-4f);
        }

        // ------------------------------------------------ unlocks ------------------------------------------------

        [Test]
        public void Potions_UnlockOneLevelAtATime()
        {
            int[] expected = { 1, 1, 2, 3, 4, 5, 6, 7 };
            for (int i = 0; i < PotionCatalog.Count; i++)
            {
                var t = (PotionType)i;
                Assert.IsTrue(ProgressionRules.IsUnlocked(t, expected[i], false), t + " at level " + expected[i]);
                Assert.IsFalse(ProgressionRules.IsUnlocked(t, expected[i] - 1, false), t + " below level " + expected[i]);
            }
        }

        [Test]
        public void CombosAndLateWeather_ComeLast()
        {
            Assert.IsFalse(ProgressionRules.CombosUnlocked(7, false));
            Assert.IsTrue(ProgressionRules.CombosUnlocked(8, false));
            Assert.IsFalse(ProgressionRules.IsUnlocked(WeatherKind.Storm, 8, false));
            Assert.IsTrue(ProgressionRules.IsUnlocked(WeatherKind.Storm, 9, false));
            Assert.IsFalse(ProgressionRules.IsUnlocked(WeatherKind.Snow, 9, false));
            Assert.IsTrue(ProgressionRules.IsUnlocked(WeatherKind.Snow, 10, false));
            foreach (WeatherKind w in new[] { WeatherKind.Clear, WeatherKind.Overcast, WeatherKind.Rain, WeatherKind.Fog })
                Assert.IsTrue(ProgressionRules.IsUnlocked(w, 1, false), w.ToString());
        }

        [Test]
        public void UnlockEverything_OpensAllOfItAtLevelOne()
        {
            for (int i = 0; i < PotionCatalog.Count; i++) Assert.IsTrue(ProgressionRules.IsUnlocked((PotionType)i, 1, true));
            for (int i = 0; i < 6; i++) Assert.IsTrue(ProgressionRules.IsUnlocked((WeatherKind)i, 1, true));
            Assert.IsTrue(ProgressionRules.CombosUnlocked(1, true));
        }

        [Test]
        public void EveryLevelHasSomethingToLookForwardTo()
        {
            for (int level = 1; level <= ProgressionRules.MaxLevel; level++)
                Assert.IsNotEmpty(ProgressionRules.NextUnlockName(level), "level " + level);
            StringAssert.Contains("Yellow", ProgressionRules.NextUnlockName(1));
            StringAssert.Contains("Tornado", ProgressionRules.NextUnlockName(6));

            var lines = new List<string>();
            for (int level = 2; level <= ProgressionRules.MaxLevel; level++)
            {
                lines.Clear();
                ProgressionRules.AddUnlockMessages(level, lines);
                Assert.AreEqual(1, lines.Count, "level " + level + " gives exactly one thing");
            }
            lines.Clear();
            ProgressionRules.AddUnlockMessages(2, lines);
            Assert.AreEqual("New potion: Yellow - Lightning", lines[0]);
        }

        // ------------------------------------------------ coins ------------------------------------------------

        [Test]
        public void Multiplier_GrowsAQuarterPerWaveAndStopsAtFive()
        {
            Assert.AreEqual(1f, ProgressionRules.Multiplier(0), 1e-5f);
            Assert.AreEqual(1.25f, ProgressionRules.Multiplier(1), 1e-5f);
            Assert.AreEqual(2f, ProgressionRules.Multiplier(4), 1e-5f);
            Assert.AreEqual(4.75f, ProgressionRules.Multiplier(15), 1e-5f);
            Assert.AreEqual(5f, ProgressionRules.Multiplier(16), 1e-5f);
            Assert.AreEqual(5f, ProgressionRules.Multiplier(17), 1e-5f);
            Assert.AreEqual(5f, ProgressionRules.Multiplier(100000), 1e-5f);
        }

        [Test]
        public void PotionPay_IsTenTimesWaveTimesMultiplier()
        {
            Assert.AreEqual(10, ProgressionRules.PotionPay(1, 0, false));
            Assert.AreEqual(25, ProgressionRules.PotionPay(2, 1, false));
            Assert.AreEqual(45, ProgressionRules.PotionPay(3, 2, false));
            Assert.AreEqual(1000, ProgressionRules.PotionPay(20, 19, false));
            Assert.AreEqual(12, ProgressionRules.PotionPay(1, 0, true));
            Assert.AreEqual(30, ProgressionRules.PotionPay(2, 1, true));
            Assert.AreEqual(1200, ProgressionRules.PotionPay(20, 19, true));
        }

        [Test]
        public void Ledger_PaysPotionsRaisesTheMultiplierAndAddsTheBonus()
        {
            var run = new RunLedger();
            run.Begin(false);
            run.BeginWave(1);
            Assert.AreEqual(10, run.PayPotion(PotionType.Red, 1, false));
            Assert.AreEqual(0, run.EndWave(1, false));
            Assert.AreEqual(1.25f, run.Multiplier, 1e-5f);
            Assert.AreEqual(10, run.unbanked);

            run.BeginWave(2);
            Assert.AreEqual(25, run.PayPotion(PotionType.Blue, 2, false));
            Assert.AreEqual(13, run.EndWave(2, true), "half of 25, rounded up");
            Assert.AreEqual(10 + 25 + 13, run.unbanked);
            Assert.AreEqual(1.5f, run.Multiplier, 1e-5f);
            Assert.AreEqual(0, run.EndWave(2, true), "a wave ends once");
            Assert.AreEqual(1.5f, run.Multiplier, 1e-5f);
        }

        [Test]
        public void Ledger_PaysNothingOutsideARun()
        {
            var run = new RunLedger();
            Assert.AreEqual(0, run.PayPotion(PotionType.Red, 1, false));
            Assert.AreEqual(0, run.EndWave(1, true));
            Assert.AreEqual(0, run.unbanked);
        }

        [Test]
        public void CoinsKept_AllWhenBankedHalfWhenDeadNoneWhenQuitting()
        {
            Assert.AreEqual(101, ProgressionRules.CoinsKept(101, false, true));
            Assert.AreEqual(50, ProgressionRules.CoinsKept(101, true, false));
            Assert.AreEqual(0, ProgressionRules.CoinsKept(101, false, false));
            Assert.AreEqual(50, ProgressionRules.CoinsKept(101, true, true), "death wins over banking");
            Assert.AreEqual(0, ProgressionRules.CoinsKept(1, true, false));
            Assert.AreEqual(0, ProgressionRules.CoinsKept(0, false, true));
        }

        // ------------------------------------------------ perks ------------------------------------------------

        [Test]
        public void Prices_MatchTheShop()
        {
            Assert.AreEqual(300, ProgressionRules.Price(PerkId.DoubleJump));
            Assert.AreEqual(250, ProgressionRules.Price(PerkId.GasMask));
            Assert.AreEqual(250, ProgressionRules.Price(PerkId.WarmCoat));
            Assert.AreEqual(200, ProgressionRules.Price(PerkId.RubberBoots));
            Assert.AreEqual(400, ProgressionRules.Price(PerkId.LuckyCharm));
            Assert.AreEqual(500, ProgressionRules.Price(PerkId.SecondWind));
            for (int i = 0; i < ProgressionRules.PerkCount; i++)
            {
                Assert.IsNotEmpty(ProgressionRules.PerkName((PerkId)i));
                Assert.IsNotEmpty(ProgressionRules.PerkDescription((PerkId)i));
            }
        }

        [Test]
        public void Buy_TakesTheCoinsOnceAndOnlyWhenAffordable()
        {
            var d = new SaveData { coins = 299 };
            Assert.IsFalse(ProgressionRules.Buy(d, PerkId.DoubleJump));
            Assert.AreEqual(299, d.coins);
            Assert.IsFalse(ProgressionRules.Owns(d, PerkId.DoubleJump));

            d.coins = 650;
            Assert.IsTrue(ProgressionRules.Buy(d, PerkId.DoubleJump));
            Assert.AreEqual(350, d.coins);
            Assert.IsTrue(ProgressionRules.Owns(d, PerkId.DoubleJump));
            Assert.IsFalse(ProgressionRules.IsEquipped(d, PerkId.DoubleJump), "buying does not equip");
            Assert.IsFalse(ProgressionRules.Buy(d, PerkId.DoubleJump), "already owned");
            Assert.AreEqual(350, d.coins);
        }

        [Test]
        public void Equip_OnlyOwnedPerksAndNeverMoreThanTwo()
        {
            var d = new SaveData { coins = 5000 };
            Assert.IsFalse(ProgressionRules.SetEquipped(d, PerkId.GasMask, true), "not owned");
            ProgressionRules.Buy(d, PerkId.GasMask);
            ProgressionRules.Buy(d, PerkId.WarmCoat);
            ProgressionRules.Buy(d, PerkId.LuckyCharm);

            Assert.IsTrue(ProgressionRules.SetEquipped(d, PerkId.GasMask, true));
            Assert.IsTrue(ProgressionRules.SetEquipped(d, PerkId.GasMask, true), "equipping twice changes nothing");
            Assert.AreEqual(1, ProgressionRules.EquippedCount(d));
            Assert.IsTrue(ProgressionRules.SetEquipped(d, PerkId.WarmCoat, true));
            Assert.IsFalse(ProgressionRules.SetEquipped(d, PerkId.LuckyCharm, true), "a third perk is refused");
            Assert.IsFalse(ProgressionRules.IsEquipped(d, PerkId.LuckyCharm));
            Assert.AreEqual(2, ProgressionRules.EquippedCount(d));

            Assert.IsTrue(ProgressionRules.SetEquipped(d, PerkId.GasMask, false));
            Assert.IsTrue(ProgressionRules.SetEquipped(d, PerkId.LuckyCharm, true));
            Assert.IsTrue(ProgressionRules.IsEquipped(d, PerkId.LuckyCharm));
            Assert.IsFalse(ProgressionRules.IsEquipped(d, PerkId.GasMask));
        }

        // ------------------------------------------------ daily run ------------------------------------------------

        [Test]
        public void Daily_SeedAndDateKey()
        {
            Assert.AreEqual(20260307, ProgressionRules.DailySeed(Today));
            Assert.AreEqual("2026-03-07", ProgressionRules.DateKey(Today));
        }

        [Test]
        public void Daily_BestBelongsToOneDay()
        {
            var d = new SaveData();
            Finish(d, true, 4, 5, Today);
            Assert.AreEqual(4, d.dailyBest);
            Assert.AreEqual("2026-03-07", d.dailyDate);
            Finish(d, true, 3, 3, Today);
            Assert.AreEqual(4, d.dailyBest, "a worse run does not lower it");

            DateTime tomorrow = Today.AddDays(1);
            Assert.AreEqual(0, ProgressionRules.DailyBest(d, tomorrow));
            Assert.AreEqual(2, Finish(d, true, 2, 2, tomorrow).dailyBest, "a new day starts over");
            Assert.AreEqual("2026-03-08", d.dailyDate);

            Assert.IsFalse(ProgressionRules.RefreshDaily(d, tomorrow));
            Assert.IsTrue(ProgressionRules.RefreshDaily(d, tomorrow.AddDays(1)));
            Assert.AreEqual(0, d.dailyBest);
        }

        [Test]
        public void NormalRun_DoesNotTouchTheDailyBest()
        {
            var d = new SaveData();
            Finish(d, false, 9, 12, Today);
            Assert.AreEqual(0, d.dailyBest);
            Assert.AreEqual(9, d.bestWave);
        }

        static RunSummary Finish(SaveData d, bool daily, int wave, int potions, DateTime day)
        {
            var run = new RunLedger();
            run.Begin(daily);
            return ProgressionRules.FinishRun(d, run, true, false, new DamageInfo(10f, DamageKind.Fire), wave, potions, 60f, day);
        }

        // ------------------------------------------------ end of a run ------------------------------------------------

        static RunLedger Run(int coins, PotionType survived, int count)
        {
            var run = new RunLedger();
            run.Begin(false);
            run.unbanked = coins;
            run.survivedPerPotion[(int)survived] = count;
            return run;
        }

        [Test]
        public void Death_KeepsHalfTheCoinsAndAllTheXp()
        {
            var d = new SaveData { coins = 100 };
            RunLedger run = Run(75, PotionType.Red, 3);
            RunSummary s = ProgressionRules.FinishRun(d, run, true, false, new DamageInfo(20f, DamageKind.Lightning), 4, 7, 93.5f, Today);

            Assert.IsTrue(s.died);
            Assert.IsFalse(s.banked);
            Assert.AreEqual(4, s.waveReached);
            Assert.AreEqual(7, s.potionsSurvived);
            Assert.AreEqual(93.5f, s.secondsSurvived, 1e-4f);
            Assert.AreEqual(75, s.coinsEarned);
            Assert.AreEqual(37, s.coinsKept);
            Assert.AreEqual(38, s.coinsLost);
            Assert.AreEqual(137, d.coins);
            Assert.AreEqual(37, d.totalCoinsBanked);

            Assert.AreEqual(7, s.xpGained);
            Assert.AreEqual(7, d.xp);
            Assert.AreEqual(1, s.levelBefore);
            Assert.AreEqual(3, s.levelAfter);
            Assert.AreEqual(3, d.level);
            Assert.AreEqual(5, s.xpToNextLevel);
            Assert.AreEqual(2, s.newUnlocks.Count, "one line for level 2, one for level 3");
            StringAssert.Contains("White", s.nextUnlock);

            Assert.IsTrue(s.hasKiller);
            Assert.AreEqual(PotionType.Yellow, s.killerPotion);
            Assert.AreEqual(PotionCatalog.DeathTip(PotionType.Yellow), s.tip);
            Assert.IsNotEmpty(s.killerText);
            Assert.AreEqual(1, d.totalRuns);
            Assert.AreEqual(1, d.totalDeaths);
            Assert.AreEqual(1, d.deathsPerPotion[(int)PotionType.Yellow]);
            Assert.AreEqual(3, d.survivedPerPotion[(int)PotionType.Red]);
            Assert.IsTrue(s.newBestWave);
            Assert.AreEqual(4, s.bestWave);
            Assert.IsFalse(run.active);
            Assert.AreEqual(0, run.unbanked);
        }

        [Test]
        public void Banking_KeepsEverything()
        {
            var d = new SaveData { bestWave = 9 };
            RunSummary s = ProgressionRules.FinishRun(d, Run(75, PotionType.Blue, 1), false, true, default(DamageInfo), 3, 3, 10f, Today);
            Assert.IsTrue(s.banked);
            Assert.AreEqual(75, s.coinsKept);
            Assert.AreEqual(0, s.coinsLost);
            Assert.AreEqual(75, d.coins);
            Assert.AreEqual(0, d.totalDeaths);
            Assert.IsFalse(s.hasKiller);
            Assert.IsFalse(s.newBestWave);
            Assert.AreEqual(9, s.bestWave);
        }

        [Test]
        public void Quitting_LosesTheCoinsButKeepsTheXp()
        {
            var d = new SaveData { coins = 5 };
            RunSummary s = ProgressionRules.FinishRun(d, Run(75, PotionType.Blue, 1), false, false, default(DamageInfo), 3, 3, 10f, Today);
            Assert.IsFalse(s.died);
            Assert.IsFalse(s.banked);
            Assert.AreEqual(75, s.coinsLost);
            Assert.AreEqual(5, d.coins);
            Assert.AreEqual(3, d.xp);
        }

        [Test]
        public void FinishingWithoutARun_ChangesNothing()
        {
            var d = new SaveData { coins = 12, xp = 6, level = 3, bestWave = 4 };
            RunSummary s = ProgressionRules.FinishRun(d, new RunLedger(), true, false, new DamageInfo(1f, DamageKind.Cold), 8, 20, 99f, Today);
            Assert.IsNotNull(s);
            Assert.AreEqual(0, s.coinsKept);
            Assert.AreEqual(0, s.xpGained);
            Assert.AreEqual(0, s.newUnlocks.Count);
            Assert.AreEqual(12, d.coins);
            Assert.AreEqual(6, d.xp);
            Assert.AreEqual(0, d.totalRuns);
            Assert.AreEqual(0, d.totalDeaths);
            Assert.AreEqual(4, d.bestWave);
        }

        [Test]
        public void EveryDamageKind_HasAKillerTextAndATip()
        {
            foreach (DamageKind kind in Enum.GetValues(typeof(DamageKind)))
            {
                Assert.IsNotEmpty(ProgressionRules.KillerText(kind), kind.ToString());
                Assert.IsNotEmpty(ProgressionRules.DeathTip(kind), kind.ToString());
            }
        }

        // ------------------------------------------------ bonus objectives ------------------------------------------------

        static ObjectiveSample Healthy(Vector3 position)
        {
            return new ObjectiveSample { position = position, region = RegionMap.RegionAt(position), health = 100f, stamina01 = 1f };
        }

        static Vector3 In(Region r, float radius = 70f)
        {
            Vector3 p = RegionMap.Direction(r) * radius;
            p.y = r == Region.Cliffs && radius >= RegionMap.PlateauRadius ? RegionMap.PlateauHeight : RegionMap.RoadHeight;
            return p;
        }

        static PotionThrow Potion(PotionType type, bool hidden = false)
        {
            return new PotionThrow { type = type, target = In(Region.Forest), region = Region.Forest, wave = 1, tellDuration = 3f, colourHidden = hidden };
        }

        static ObjectiveTracker Start(ObjectiveKind kind, PotionThrow t, int wave, ObjectiveSample s)
        {
            var tracker = new ObjectiveTracker();
            BonusObjective o = tracker.Begin(kind, t, wave, new System.Random(1), s);
            Assert.AreSame(o, tracker.Current);
            Assert.AreEqual(ObjectiveState.Active, o.state);
            Assert.IsNotEmpty(o.text);
            return tracker;
        }

        static void Run(ObjectiveTracker tracker, ObjectiveSample s, float seconds)
        {
            for (float t = 0f; t < seconds; t += 0.25f) tracker.Tick(s, 0.25f);
        }

        [Test]
        public void Objectives_AtLeastEightDifferentOnesComeUp()
        {
            var seen = new HashSet<ObjectiveKind>();
            var rng = new System.Random(5);
            ObjectiveSample s = Healthy(In(Region.Village));
            int last = -1;
            for (int i = 0; i < 2000; i++)
            {
                PotionThrow t = Potion((PotionType)(i % PotionCatalog.Count));
                ObjectiveKind kind = ObjectiveTracker.Pick(rng, t, s, last);
                Assert.AreNotEqual(last, (int)kind, "never the same twice in a row");
                Assert.IsTrue(ObjectiveTracker.Suits(kind, true, t.type, s), kind + " for " + t.type);
                last = (int)kind;
                seen.Add(kind);
            }
            Assert.AreEqual(ObjectiveTracker.KindCount, seen.Count, "every kind is reachable");
            Assert.GreaterOrEqual(seen.Count, 8);
        }

        [Test]
        public void Objectives_SameSeedSameChoice()
        {
            ObjectiveSample s = Healthy(In(Region.Ruins));
            for (int seed = 0; seed < 20; seed++)
                Assert.AreEqual(ObjectiveTracker.Pick(new System.Random(seed), Potion(PotionType.Blue), s, -1),
                    ObjectiveTracker.Pick(new System.Random(seed), Potion(PotionType.Blue), s, -1));
        }

        [Test]
        public void Objectives_DoNotGiveAwayAHiddenPotion()
        {
            ObjectiveSample s = Healthy(In(Region.Village));
            for (int seed = 0; seed < 50; seed++)
            {
                PotionType type = (PotionType)(seed % PotionCatalog.Count);
                ObjectiveKind hidden = ObjectiveTracker.Pick(new System.Random(seed), Potion(type, true), s, -1);
                ObjectiveKind unknown = ObjectiveTracker.Pick(new System.Random(seed), null, s, -1);
                Assert.AreEqual(unknown, hidden, "the colour must not influence the choice");
            }
        }

        [Test]
        public void Objectives_NeverSendThePlayerUpATowerInAStorm()
        {
            ObjectiveSample s = Healthy(In(Region.Village));
            foreach (PotionType t in new[] { PotionType.Yellow, PotionType.Orange, PotionType.Teal, PotionType.White })
            {
                Assert.IsFalse(ObjectiveTracker.Suits(ObjectiveKind.LookoutAtEnd, true, t, s), t.ToString());
                Assert.IsFalse(ObjectiveTracker.Suits(ObjectiveKind.ReachPlateau, true, t, s), t.ToString());
            }
            Assert.IsFalse(ObjectiveTracker.Suits(ObjectiveKind.NoRoof, true, PotionType.Yellow, s));
            s.sheltered = true;
            Assert.IsFalse(ObjectiveTracker.Suits(ObjectiveKind.NoRoof, true, PotionType.Red, s), "already under a roof");
        }

        [Test]
        public void NoDamage_FailsOnTheFirstHitElseCompletesAtTheEnd()
        {
            ObjectiveSample s = Healthy(In(Region.Village));
            ObjectiveTracker t = Start(ObjectiveKind.NoDamage, Potion(PotionType.Red), 1, s);
            Assert.IsFalse(t.OnDamaged(0f));
            Assert.IsTrue(t.OnDamaged(3f));
            Assert.AreEqual(ObjectiveState.Failed, t.Current.state);
            Assert.IsFalse(t.OnWaveSurvived(s));

            t = Start(ObjectiveKind.NoDamage, Potion(PotionType.Red), 1, s);
            Assert.IsTrue(t.OnWaveSurvived(s));
            Assert.AreEqual(ObjectiveState.Completed, t.Current.state);
        }

        [Test]
        public void HealthAbove_IsJudgedWhenTheWaveEnds()
        {
            ObjectiveSample s = Healthy(In(Region.Village));
            ObjectiveTracker t = Start(ObjectiveKind.HealthAbove, Potion(PotionType.Red), 1, s);
            s.health = 50f;
            Assert.IsFalse(t.OnWaveSurvived(s));
            t = Start(ObjectiveKind.HealthAbove, Potion(PotionType.Red), 1, s);
            s.health = 51f;
            Assert.IsTrue(t.OnWaveSurvived(s));
        }

        [Test]
        public void VisitRegions_TheRingRoadDoesNotCount()
        {
            ObjectiveTracker t = Start(ObjectiveKind.VisitRegions, Potion(PotionType.Red), 1, Healthy(In(Region.Village)));
            t.Tick(Healthy(In(Region.Village)), 0.25f);
            t.Tick(Healthy(In(Region.Cliffs, 27f)), 0.25f);
            Assert.AreEqual(ObjectiveState.Active, t.Current.state);
            Assert.AreEqual(0.5f, t.Current.progress01, 1e-4f);
            Assert.IsTrue(t.Tick(Healthy(In(Region.Cliffs)), 0.25f));
            Assert.AreEqual(ObjectiveState.Completed, t.Current.state);

            t = Start(ObjectiveKind.VisitRegions, Potion(PotionType.Red), ObjectiveTracker.ManyRegionsFromWave, Healthy(In(Region.Village)));
            t.Tick(Healthy(In(Region.Village)), 0.25f);
            t.Tick(Healthy(In(Region.Cliffs)), 0.25f);
            Assert.AreEqual(ObjectiveState.Active, t.Current.state, "late waves ask for three");
            t.Tick(Healthy(In(Region.Swamp)), 0.25f);
            Assert.AreEqual(ObjectiveState.Completed, t.Current.state);
        }

        [Test]
        public void NoSprint_ForgivesATapButNotARun()
        {
            ObjectiveSample s = Healthy(In(Region.Village));
            ObjectiveTracker t = Start(ObjectiveKind.NoSprint, Potion(PotionType.Red), 1, s);
            Run(t, s, 3f);
            s.stamina01 = 0.95f;
            t.Tick(s, 0.25f);
            s.stamina01 = 1f;
            t.Tick(s, 0.25f);
            Assert.AreEqual(ObjectiveState.Active, t.Current.state);
            for (int i = 0; i < 4; i++) { s.stamina01 -= 0.05f; t.Tick(s, 0.25f); }
            Assert.AreEqual(ObjectiveState.Failed, t.Current.state);
        }

        [Test]
        public void NoRoof_AnArchOverheadIsFineAHouseIsNot()
        {
            ObjectiveSample open = Healthy(In(Region.Ruins)), roof = open;
            roof.sheltered = true;
            ObjectiveTracker t = Start(ObjectiveKind.NoRoof, Potion(PotionType.Red), 1, open);
            Run(t, open, 3f);
            Run(t, roof, 0.5f);
            Run(t, open, 1f);
            Assert.AreEqual(ObjectiveState.Active, t.Current.state);
            Run(t, roof, 1f);
            Assert.AreEqual(ObjectiveState.Failed, t.Current.state);
        }

        [Test]
        public void NearGiant_IsJudgedWhenAPotionLands()
        {
            PotionThrow p = Potion(PotionType.Red);
            ObjectiveTracker t = Start(ObjectiveKind.NearGiant, p, 1, Healthy(In(Region.Village)));
            Assert.IsFalse(t.OnPotionLanded(p, Healthy(In(Region.Village))));
            Assert.AreEqual(ObjectiveState.Active, t.Current.state, "the next potion is another chance");
            Assert.IsTrue(t.OnPotionLanded(Potion(PotionType.Blue), Healthy(In(Region.Village, 27f))));
            Assert.AreEqual(ObjectiveState.Completed, t.Current.state);
        }

        [Test]
        public void NearImpact_KeepsTheTargetSecretUntilTheRingIsOut()
        {
            PotionThrow p = Potion(PotionType.Red);
            ObjectiveSample at = Healthy(p.target);
            ObjectiveTracker t = Start(ObjectiveKind.NearImpact, p, 1, at);
            Run(t, at, 2.5f);
            Assert.AreEqual(0f, t.Current.progress01, 1e-4f);
            Run(t, at, 1f);
            Assert.AreEqual(1f, t.Current.progress01, 1e-4f);
            Assert.IsTrue(t.OnPotionLanded(p, at));
            Assert.AreEqual(ObjectiveState.Completed, t.Current.state);

            t = Start(ObjectiveKind.NearImpact, p, 1, at);
            t.OnPotionLanded(p, Healthy(In(Region.Village)));
            Assert.AreEqual(ObjectiveState.Failed, t.Current.state);
        }

        [Test]
        public void EndPositions_OnlyTheLastMomentCounts()
        {
            ObjectiveSample away = Healthy(In(Region.Village)), tower = away, circle = away;
            tower.onLookout = true;
            circle.inStoneCircle = true;
            ObjectiveTracker t = Start(ObjectiveKind.LookoutAtEnd, Potion(PotionType.Blue), 1, away);
            t.Tick(tower, 0.25f);
            Assert.AreEqual(1f, t.Current.progress01, 1e-4f);
            Assert.AreEqual(ObjectiveState.Active, t.Current.state);
            Assert.IsFalse(t.OnWaveSurvived(away));
            Assert.IsTrue(Start(ObjectiveKind.LookoutAtEnd, Potion(PotionType.Blue), 1, away).OnWaveSurvived(tower));
            Assert.IsTrue(Start(ObjectiveKind.StoneCircleAtEnd, Potion(PotionType.Purple), 1, away).OnWaveSurvived(circle));
            Assert.IsFalse(Start(ObjectiveKind.StoneCircleAtEnd, Potion(PotionType.Purple), 1, away).OnWaveSurvived(tower));
        }

        [Test]
        public void ReachPlateau_CompletesOnTop()
        {
            ObjectiveTracker t = Start(ObjectiveKind.ReachPlateau, Potion(PotionType.Blue), 1, Healthy(In(Region.Village)));
            t.Tick(Healthy(In(Region.Cliffs, 60f)), 0.25f);
            Assert.AreEqual(ObjectiveState.Active, t.Current.state);
            Assert.Greater(t.Current.progress01, 0.2f);
            t.Tick(Healthy(In(Region.Cliffs, 110f)), 0.25f);
            Assert.AreEqual(ObjectiveState.Completed, t.Current.state);
        }

        [Test]
        public void RegionDuring_CountsOnlyWhileTheDisasterRuns()
        {
            PotionThrow p = Potion(PotionType.Red);
            ObjectiveTracker t = Start(ObjectiveKind.RegionDuring, p, 1, Healthy(In(Region.Swamp)));
            Region goal = t.Current.text.Contains("Forest") ? Region.Forest : Region.Village;
            ObjectiveSample there = Healthy(In(goal));
            Run(t, there, 20f);
            Assert.AreEqual(0f, t.Current.progress01, 1e-4f, "the potion has not landed yet");
            p.landed = true;
            Run(t, there, 5f);
            Assert.AreEqual(0.5f, t.Current.progress01, 0.03f);
            Run(t, Healthy(In(Region.Swamp)), 10f);
            Assert.AreEqual(ObjectiveState.Active, t.Current.state);
            Run(t, there, 5.5f);
            Assert.AreEqual(ObjectiveState.Completed, t.Current.state);

            p.ended = true;
            t = Start(ObjectiveKind.RegionDuring, p, 1, there);
            t.Tick(there, 0.25f);
            Assert.AreEqual(ObjectiveState.Failed, t.Current.state, "too late once the disaster is over");
        }

        [Test]
        public void HazardObjectives_FailInTheHazardAndCompleteWhenItIsOver()
        {
            ObjectiveSample ok = Healthy(In(Region.Ruins));
            ObjectiveSample wet = ok, gassed = ok, frozen = ok;
            wet.waterDepth = 1f;
            gassed.inAcidFog = true;
            frozen.cold01 = 1f;
            CheckHazard(ObjectiveKind.StayDry, PotionType.Blue, ok, wet);
            CheckHazard(ObjectiveKind.OutOfAcid, PotionType.Green, ok, gassed);
            CheckHazard(ObjectiveKind.NeverFreeze, PotionType.White, ok, frozen);
        }

        static void CheckHazard(ObjectiveKind kind, PotionType potion, ObjectiveSample ok, ObjectiveSample bad)
        {
            PotionThrow p = Potion(potion);
            ObjectiveTracker t = Start(kind, p, 1, ok);
            Run(t, bad, 5f);
            Assert.AreEqual(ObjectiveState.Active, t.Current.state, kind + ": nothing counts before the potion lands");
            p.landed = true;
            Run(t, ok, 5f);
            Assert.AreEqual(ObjectiveState.Active, t.Current.state, kind.ToString());
            p.ended = true;
            t.Tick(ok, 0.25f);
            Assert.AreEqual(ObjectiveState.Completed, t.Current.state, kind.ToString());

            p = Potion(potion);
            p.landed = true;
            t = Start(kind, p, 1, ok);
            Run(t, bad, 2f);
            Assert.AreEqual(ObjectiveState.Failed, t.Current.state, kind.ToString());
        }

        [Test]
        public void BesideFire_NeedsSixSecondsAltogether()
        {
            ObjectiveSample cold = Healthy(In(Region.Forest)), warm = cold;
            warm.nearFire = true;
            ObjectiveTracker t = Start(ObjectiveKind.BesideFire, Potion(PotionType.White), 1, cold);
            Run(t, warm, 3f);
            Run(t, cold, 3f);
            Assert.AreEqual(ObjectiveState.Active, t.Current.state);
            Assert.AreEqual(0.5f, t.Current.progress01, 1e-3f);
            Run(t, warm, 3f);
            Assert.AreEqual(ObjectiveState.Completed, t.Current.state);
        }

        [Test]
        public void Abandon_FailsAnOpenObjectiveOnly()
        {
            ObjectiveSample s = Healthy(In(Region.Village));
            ObjectiveTracker t = Start(ObjectiveKind.NoDamage, Potion(PotionType.Red), 1, s);
            Assert.IsTrue(t.Abandon());
            Assert.AreEqual(ObjectiveState.Failed, t.Current.state);
            t = Start(ObjectiveKind.NoDamage, Potion(PotionType.Red), 1, s);
            t.OnWaveSurvived(s);
            Assert.IsFalse(t.Abandon());
            Assert.AreEqual(ObjectiveState.Completed, t.Current.state);
            t.Clear();
            Assert.IsNull(t.Current);
            Assert.IsFalse(t.Abandon());
        }
    }
}
