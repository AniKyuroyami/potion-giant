using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PotionGiant
{
    [Serializable]
    public class GameSettings
    {
        public float mouseSensitivity = 1f;   // 0.2 .. 3
        public float fov = 75f;               // 60 .. 100
        public bool invertY = false;
        public float masterVolume = 0.8f;     // 0 .. 1
        public int quality = 2;               // 0 Low, 1 Medium, 2 High: the tier in use, High also stands for Ultra (set by QualityApplier)
        public bool unlockEverything = true;  // "Unlock everything (testing)" - ON by default for now
        // Added later. A save file without them keeps these defaults.
        public int qualityChoice = QualityAuto;   // what the player picked: -1 Auto, 0 Low, 1 Medium, 2 High, 3 Ultra
        public int autoTier = -1;             // the tier Auto settled on for autoDevice, -1 = not decided yet
        public string autoDevice = "";        // graphics card and processor autoTier belongs to
        public float resolutionScale = 1f;    // 0.5 .. 1 of the screen resolution, the upper limit of the dynamic resolution
        public bool dynamicResolution = true; // lower the resolution for a moment instead of dropping frames
        public float musicVolume = 0.7f;      // 0 .. 1, on top of masterVolume

        public const int QualityAuto = -1, QualityLow = 0, QualityMedium = 1, QualityHigh = 2, QualityUltra = 3;
    }

    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public int coins;
        public int xp;
        public int level = 1;
        public List<int> ownedPerks = new List<int>();      // (int)PerkId
        public List<int> equippedPerks = new List<int>();   // max 2
        // records
        public int bestWave;
        public int totalPotionsSurvived;
        public int totalRuns;
        public int totalDeaths;
        public int totalCoinsBanked;
        public int[] deathsPerPotion = new int[PotionCatalog.Count];     // indexed by (int)PotionType
        public int[] survivedPerPotion = new int[PotionCatalog.Count];
        // daily run
        public string dailyDate = "";                       // yyyy-MM-dd of dailyBest
        public int dailyBest;
        public GameSettings settings = new GameSettings();
    }

    /// <summary>JSON save in Application.persistentDataPath/save.json. Data is loaded lazily on first access.</summary>
    public static class SaveSystem
    {
        const string FileName = "save.json";
        static SaveData data;
        static string overridePath;

        public static string FilePath
        {
            get { return overridePath ?? Path.Combine(Application.persistentDataPath, FileName); }
        }

        /// <summary>Tests point the save at a temp file. Pass null to restore the real path. Drops the cached data.</summary>
        public static void SetPathForTests(string path) { overridePath = path; data = null; }

        public static SaveData Data
        {
            get
            {
                if (data == null) Load();
                return data;
            }
        }

        public static void Load()
        {
            data = null;
            try
            {
                string path = FilePath;
                if (File.Exists(path)) data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PG] Save file unreadable, starting fresh: " + e.Message);
            }
            if (data == null) data = new SaveData();
            Sanitize(data);
        }

        public static void Save()
        {
            if (data == null) return;
            try
            {
                string path = FilePath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PG] Could not write save file: " + e.Message);
            }
        }

        /// <summary>Wipes progress but keeps settings.</summary>
        public static void ResetProgress()
        {
            GameSettings keep = Data.settings;
            data = new SaveData { settings = keep };
            Save();
        }

        static void Sanitize(SaveData d)
        {
            if (d.settings == null) d.settings = new GameSettings();
            if (d.ownedPerks == null) d.ownedPerks = new List<int>();
            if (d.equippedPerks == null) d.equippedPerks = new List<int>();
            if (d.deathsPerPotion == null || d.deathsPerPotion.Length != PotionCatalog.Count) d.deathsPerPotion = Resize(d.deathsPerPotion);
            if (d.survivedPerPotion == null || d.survivedPerPotion.Length != PotionCatalog.Count) d.survivedPerPotion = Resize(d.survivedPerPotion);
            if (d.dailyDate == null) d.dailyDate = "";
            if (d.level < 1) d.level = 1;
            if (d.coins < 0) d.coins = 0;
            if (d.xp < 0) d.xp = 0;
            while (d.equippedPerks.Count > 2) d.equippedPerks.RemoveAt(d.equippedPerks.Count - 1);
            GameSettings s = d.settings;
            s.mouseSensitivity = Mathf.Clamp(s.mouseSensitivity, 0.2f, 3f);
            s.fov = Mathf.Clamp(s.fov, 60f, 100f);
            s.masterVolume = Mathf.Clamp01(s.masterVolume);
            s.quality = Mathf.Clamp(s.quality, 0, 2);
            s.qualityChoice = Mathf.Clamp(s.qualityChoice, GameSettings.QualityAuto, GameSettings.QualityUltra);
            s.autoTier = Mathf.Clamp(s.autoTier, -1, GameSettings.QualityUltra);
            if (s.autoDevice == null) s.autoDevice = "";
            s.resolutionScale = s.resolutionScale > 0f ? Mathf.Clamp(s.resolutionScale, 0.5f, 1f) : 1f;
            s.musicVolume = Mathf.Clamp01(s.musicVolume);
        }

        static int[] Resize(int[] src)
        {
            var dst = new int[PotionCatalog.Count];
            if (src != null) Array.Copy(src, dst, Mathf.Min(src.Length, PotionCatalog.Count));
            return dst;
        }
    }
}
