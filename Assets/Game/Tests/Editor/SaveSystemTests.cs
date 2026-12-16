using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PotionGiant.Tests
{
    /// <summary>The save file, always through a temp path: the player's real save is never touched.</summary>
    public class SaveSystemTests
    {
        string path;

        [SetUp]
        public void SetUp()
        {
            path = Path.Combine(Path.GetTempPath(), "potion_giant_test_" + System.Guid.NewGuid().ToString("N") + ".json");
            SaveSystem.SetPathForTests(path);
        }

        [TearDown]
        public void TearDown()
        {
            SaveSystem.SetPathForTests(null);
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
        }

        /// <summary>Drops the cached data, so the next access reads the file again.</summary>
        void Reload() { SaveSystem.SetPathForTests(path); }

        [Test]
        public void MissingFile_GivesAFreshProfile()
        {
            SaveData d = SaveSystem.Data;
            Assert.AreEqual(0, d.coins);
            Assert.AreEqual(0, d.xp);
            Assert.AreEqual(1, d.level);
            Assert.AreEqual(0, d.ownedPerks.Count);
            Assert.AreEqual(PotionCatalog.Count, d.deathsPerPotion.Length);
            Assert.AreEqual(PotionCatalog.Count, d.survivedPerPotion.Length);
            Assert.IsTrue(d.settings.unlockEverything, "testing toggle is on by default");
            Assert.IsFalse(File.Exists(path), "reading alone must not create a file");
        }

        [Test]
        public void RoundTrip_KeepsEveryField()
        {
            SaveData d = SaveSystem.Data;
            d.coins = 1234;
            d.xp = 57;
            d.level = 8;
            d.ownedPerks.Add((int)PerkId.GasMask);
            d.ownedPerks.Add((int)PerkId.SecondWind);
            d.equippedPerks.Add((int)PerkId.SecondWind);
            d.bestWave = 11;
            d.totalPotionsSurvived = 57;
            d.totalRuns = 9;
            d.totalDeaths = 6;
            d.totalCoinsBanked = 4321;
            d.deathsPerPotion[(int)PotionType.Teal] = 4;
            d.survivedPerPotion[(int)PotionType.Red] = 21;
            d.dailyDate = "2026-12-16";
            d.dailyBest = 5;
            d.settings.mouseSensitivity = 1.7f;
            d.settings.fov = 92f;
            d.settings.invertY = true;
            d.settings.masterVolume = 0.35f;
            d.settings.quality = 1;
            d.settings.unlockEverything = false;
            SaveSystem.Save();
            Assert.IsTrue(File.Exists(path));

            Reload();
            SaveData r = SaveSystem.Data;
            Assert.AreNotSame(d, r, "must really have been read back");
            Assert.AreEqual(1234, r.coins);
            Assert.AreEqual(57, r.xp);
            Assert.AreEqual(8, r.level);
            CollectionAssert.AreEqual(new[] { (int)PerkId.GasMask, (int)PerkId.SecondWind }, r.ownedPerks);
            CollectionAssert.AreEqual(new[] { (int)PerkId.SecondWind }, r.equippedPerks);
            Assert.AreEqual(11, r.bestWave);
            Assert.AreEqual(57, r.totalPotionsSurvived);
            Assert.AreEqual(9, r.totalRuns);
            Assert.AreEqual(6, r.totalDeaths);
            Assert.AreEqual(4321, r.totalCoinsBanked);
            Assert.AreEqual(4, r.deathsPerPotion[(int)PotionType.Teal]);
            Assert.AreEqual(21, r.survivedPerPotion[(int)PotionType.Red]);
            Assert.AreEqual("2026-12-16", r.dailyDate);
            Assert.AreEqual(5, r.dailyBest);
            Assert.AreEqual(1.7f, r.settings.mouseSensitivity, 1e-4f);
            Assert.AreEqual(92f, r.settings.fov, 1e-4f);
            Assert.IsTrue(r.settings.invertY);
            Assert.AreEqual(0.35f, r.settings.masterVolume, 1e-4f);
            Assert.AreEqual(1, r.settings.quality);
            Assert.IsFalse(r.settings.unlockEverything);
        }

        [Test]
        public void SavingTwice_ReplacesTheFileAndLeavesNoTempFile()
        {
            SaveSystem.Data.coins = 1;
            SaveSystem.Save();
            SaveSystem.Data.coins = 2;
            SaveSystem.Save();
            Assert.IsFalse(File.Exists(path + ".tmp"));
            Reload();
            Assert.AreEqual(2, SaveSystem.Data.coins);
        }

        [Test]
        public void CorruptFile_StartsFreshInsteadOfThrowing()
        {
            File.WriteAllText(path, "{ this is not json at all ][");
            Reload();
            LogAssert.Expect(LogType.Warning, new Regex("Save file unreadable"));
            SaveData d = SaveSystem.Data;
            Assert.AreEqual(0, d.coins);
            Assert.AreEqual(1, d.level);
            Assert.IsNotNull(d.settings);
            d.coins = 7;
            SaveSystem.Save();
            Reload();
            Assert.AreEqual(7, SaveSystem.Data.coins, "a corrupt file must be replaceable");
        }

        [Test]
        public void EmptyFile_StartsFresh()
        {
            File.WriteAllText(path, "");
            Reload();
            Assert.AreEqual(0, SaveSystem.Data.coins);
            Assert.AreEqual(1, SaveSystem.Data.level);
        }

        [Test]
        public void OutOfRangeValues_AreRepairedOnLoad()
        {
            File.WriteAllText(path, "{\"coins\":-50,\"xp\":-3,\"level\":0,\"ownedPerks\":[0,1,2],\"equippedPerks\":[0,1,2]," +
                "\"deathsPerPotion\":[1,2,3],\"settings\":{\"fov\":300,\"mouseSensitivity\":0,\"masterVolume\":4,\"quality\":9}}");
            Reload();
            SaveData d = SaveSystem.Data;
            Assert.AreEqual(0, d.coins);
            Assert.AreEqual(0, d.xp);
            Assert.AreEqual(1, d.level);
            Assert.AreEqual(2, d.equippedPerks.Count);
            Assert.AreEqual(PotionCatalog.Count, d.deathsPerPotion.Length, "older saves have fewer potions");
            Assert.AreEqual(3, d.deathsPerPotion[2], "existing counts survive the resize");
            Assert.AreEqual(100f, d.settings.fov, 1e-4f);
            Assert.AreEqual(0.2f, d.settings.mouseSensitivity, 1e-4f);
            Assert.AreEqual(1f, d.settings.masterVolume, 1e-4f);
            Assert.AreEqual(2, d.settings.quality);
        }

        [Test]
        public void ResetProgress_WipesProgressButKeepsSettings()
        {
            SaveData d = SaveSystem.Data;
            d.coins = 900;
            d.xp = 40;
            d.level = 6;
            d.bestWave = 12;
            d.ownedPerks.Add((int)PerkId.DoubleJump);
            d.equippedPerks.Add((int)PerkId.DoubleJump);
            d.settings.fov = 88f;
            d.settings.unlockEverything = false;
            SaveSystem.Save();

            SaveSystem.ResetProgress();
            CheckReset(SaveSystem.Data);
            Reload();
            CheckReset(SaveSystem.Data);
        }

        static void CheckReset(SaveData d)
        {
            Assert.AreEqual(0, d.coins);
            Assert.AreEqual(0, d.xp);
            Assert.AreEqual(1, d.level);
            Assert.AreEqual(0, d.bestWave);
            Assert.AreEqual(0, d.ownedPerks.Count);
            Assert.AreEqual(0, d.equippedPerks.Count);
            Assert.AreEqual(88f, d.settings.fov, 1e-4f);
            Assert.IsFalse(d.settings.unlockEverything);
        }
    }
}
