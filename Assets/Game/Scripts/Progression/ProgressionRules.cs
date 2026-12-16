using System;
using System.Collections.Generic;
using System.Globalization;

namespace PotionGiant
{
    /// <summary>
    /// The money side of one run: the unbanked pot, the streak multiplier and what the current wave has paid.
    /// Plain data and arithmetic (no scene access) so it is unit-testable. The Progression component owns one and
    /// shows it in the Inspector while the game runs.
    /// </summary>
    [Serializable]
    public class RunLedger
    {
        [UnityEngine.Tooltip("A run is in progress (between BeginRun and FinishRun).")]
        public bool active;
        [UnityEngine.Tooltip("This run is the Daily Run.")]
        public bool daily;
        [UnityEngine.Tooltip("Coins earned this run that are not banked yet.")]
        public int unbanked;
        [UnityEngine.Tooltip("Wave currently being played (0 before the first).")]
        public int wave;
        [UnityEngine.Tooltip("Waves survived this run: the multiplier is 1 + 0.25 per wave, capped at x5.")]
        public int wavesSurvived;
        [UnityEngine.Tooltip("Coins paid by the potions of the current wave (the bonus objective adds 50% of this).")]
        public int wavePaid;
        public int lastEndedWave;
        [UnityEngine.Tooltip("Last wave whose bonus objective was completed.")]
        public int bonusWave;
        public int potionsPaid;
        [UnityEngine.Tooltip("Potions survived this run, indexed by PotionType. Added to the records when the run ends.")]
        public int[] survivedPerPotion = new int[PotionCatalog.Count];

        public float Multiplier { get { return ProgressionRules.Multiplier(wavesSurvived); } }

        public void Begin(bool dailyRun)
        {
            Clear();
            active = true;
            daily = dailyRun;
        }

        public void Clear()
        {
            active = false;
            daily = false;
            unbanked = 0;
            wave = 0;
            wavesSurvived = 0;
            wavePaid = 0;
            lastEndedWave = 0;
            bonusWave = 0;
            potionsPaid = 0;
            if (survivedPerPotion == null || survivedPerPotion.Length != PotionCatalog.Count) survivedPerPotion = new int[PotionCatalog.Count];
            else Array.Clear(survivedPerPotion, 0, survivedPerPotion.Length);
        }

        public void BeginWave(int waveNumber)
        {
            wave = waveNumber;
            wavePaid = 0;
        }

        /// <summary>A potion of the given wave was survived. Returns the coins added to the unbanked pot.</summary>
        public int PayPotion(PotionType type, int potionWave, bool luckyCharm)
        {
            if (!active) return 0;
            if (potionWave < 1) potionWave = wave > 0 ? wave : 1;
            // A potion reported after its wave already ended is still paid at that wave's multiplier.
            bool late = potionWave <= lastEndedWave;
            int survived = wavesSurvived;
            if (late && survived > 0) survived--;
            int amount = ProgressionRules.PotionPay(potionWave, survived, luckyCharm);
            if (late)
            {
                if (potionWave == bonusWave) amount += ProgressionRules.ObjectiveBonus(amount);
            }
            else wavePaid += amount;
            unbanked += amount;
            potionsPaid++;
            int i = (int)type;
            if (survivedPerPotion != null && i >= 0 && i < survivedPerPotion.Length) survivedPerPotion[i]++;
            return amount;
        }

        /// <summary>The wave was survived: raises the multiplier and pays the objective bonus. Returns the bonus coins.</summary>
        public int EndWave(int waveNumber, bool objectiveCompleted)
        {
            if (!active || waveNumber <= lastEndedWave) return 0;
            int bonus = objectiveCompleted ? ProgressionRules.ObjectiveBonus(wavePaid) : 0;
            unbanked += bonus;
            if (objectiveCompleted) bonusWave = waveNumber;
            lastEndedWave = waveNumber;
            wavesSurvived++;
            wavePaid = 0;
            return bonus;
        }
    }

    /// <summary>
    /// Every rule of the hook (HANDOFF section 6) as plain functions: levels and unlocks, coin maths, perks, the daily
    /// run and what a finished run does to the save. No MonoBehaviour, no scene access, no file access: the
    /// Progression component delegates to this and the EditMode tests call it directly.
    /// </summary>
    public static class ProgressionRules
    {
        // ------------------------------------------------ levels ------------------------------------------------

        public const int MaxLevel = 10;
        public const int CombosLevel = 8;
        public const int StormLevel = 9;
        public const int SnowLevel = 10;

        /// <summary>Cumulative XP needed to be at a level (index = level - 1). XP = potions survived.</summary>
        static readonly int[] levelXp = { 0, 2, 6, 12, 20, 30, 42, 56, 72, 90 };
        static readonly string[] unlockNames = BuildUnlockNames();

        public static int XpForLevel(int level)
        {
            if (level < 1) level = 1;
            if (level > MaxLevel) level = MaxLevel;
            return levelXp[level - 1];
        }

        public static int LevelForXp(int xp)
        {
            int level = 1;
            for (int i = 1; i < levelXp.Length; i++)
            {
                if (xp < levelXp[i]) break;
                level = i + 1;
            }
            return level;
        }

        /// <summary>XP still missing for the next level; 0 at the maximum level.</summary>
        public static int XpToNextLevel(int xp)
        {
            int level = LevelForXp(xp);
            if (level >= MaxLevel) return 0;
            return levelXp[level] - (xp < 0 ? 0 : xp);
        }

        /// <summary>How far through the current level, 0..1; 1 at the maximum level.</summary>
        public static float LevelProgress01(int xp)
        {
            int level = LevelForXp(xp);
            if (level >= MaxLevel) return 1f;
            int from = levelXp[level - 1], to = levelXp[level];
            float t = (xp - from) / (float)(to - from);
            return t < 0f ? 0f : t > 1f ? 1f : t;
        }

        // ------------------------------------------------ unlocks ------------------------------------------------

        public static int UnlockLevel(PotionType potion) { return PotionCatalog.UnlockLevel(potion); }

        /// <summary>Clear, Overcast, Rain and Fog are there from the start; Storm and Snow arrive last.</summary>
        public static int UnlockLevel(WeatherKind weather)
        {
            switch (weather)
            {
                case WeatherKind.Storm: return StormLevel;
                case WeatherKind.Snow: return SnowLevel;
                default: return 1;
            }
        }

        public static bool IsUnlocked(PotionType potion, int level, bool unlockEverything)
        {
            return unlockEverything || level >= UnlockLevel(potion);
        }

        public static bool IsUnlocked(WeatherKind weather, int level, bool unlockEverything)
        {
            return unlockEverything || level >= UnlockLevel(weather);
        }

        public static bool CombosUnlocked(int level, bool unlockEverything)
        {
            return unlockEverything || level >= CombosLevel;
        }

        /// <summary>What reaching a level gives, e.g. "Yellow Potion (Lightning)". Cached strings, safe to call every frame.</summary>
        public static string UnlockName(int level)
        {
            return level >= 1 && level <= MaxLevel ? unlockNames[level] : "";
        }

        /// <summary>What the level after this one gives. "Everything unlocked" at the maximum level.</summary>
        public static string NextUnlockName(int level)
        {
            if (level >= MaxLevel) return "Everything unlocked";
            return UnlockName(level < 1 ? 2 : level + 1);
        }

        /// <summary>End-screen lines for reaching a level, e.g. "New potion: Yellow - Lightning".</summary>
        public static void AddUnlockMessages(int level, List<string> into)
        {
            if (into == null || level <= 1) return;
            for (int i = 0; i < PotionCatalog.Count; i++)
            {
                PotionType t = (PotionType)i;
                if (PotionCatalog.UnlockLevel(t) == level) into.Add("New potion: " + t + " - " + PotionCatalog.DisasterName(t));
            }
            if (level == CombosLevel) into.Add("New: Potion combos");
            if (level == StormLevel) into.Add("New weather: Storm");
            if (level == SnowLevel) into.Add("New weather: Snow");
        }

        static string[] BuildUnlockNames()
        {
            var names = new string[MaxLevel + 1];   // index = level
            for (int i = 0; i < names.Length; i++) names[i] = "";
            names[1] = "Red and Blue potions";
            for (int i = 0; i < PotionCatalog.Count; i++)
            {
                PotionType t = (PotionType)i;
                int level = PotionCatalog.UnlockLevel(t);
                if (level > 1 && level <= MaxLevel) names[level] = PotionCatalog.Name(t) + " (" + PotionCatalog.DisasterName(t) + ")";
            }
            names[CombosLevel] = "Potion combos";
            names[StormLevel] = "Storm weather";
            names[SnowLevel] = "Snow weather";
            return names;
        }

        // ------------------------------------------------ coins ------------------------------------------------

        public const int CoinsPerPotion = 10;
        public const float MultiplierStep = 0.25f;
        public const float MultiplierCap = 5f;
        const int CapQuarters = 20;   // x5 in quarter steps

        static int MultiplierQuarters(int wavesSurvived)
        {
            if (wavesSurvived < 0) wavesSurvived = 0;
            return wavesSurvived >= CapQuarters - 4 ? CapQuarters : 4 + wavesSurvived;
        }

        /// <summary>Streak multiplier: x1 at the start, +0.25 per wave survived, capped at x5.</summary>
        public static float Multiplier(int wavesSurvived) { return MultiplierQuarters(wavesSurvived) * MultiplierStep; }

        /// <summary>round(10 * wave * multiplier * (Lucky Charm ? 1.2 : 1)), halves rounding up. Exact integer maths.</summary>
        public static int PotionPay(int wave, int wavesSurvived, bool luckyCharm)
        {
            if (wave < 1) wave = 1;
            long twentieths = (long)CoinsPerPotion * wave * MultiplierQuarters(wavesSurvived) * (luckyCharm ? 6 : 5);
            long coins = (twentieths * 2 + 20) / 40;
            return coins > int.MaxValue ? int.MaxValue : (int)coins;
        }

        /// <summary>A completed bonus objective adds 50% of what the wave's potions paid (halves round up).</summary>
        public static int ObjectiveBonus(int wavePaid) { return wavePaid <= 0 ? 0 : (wavePaid + 1) / 2; }

        /// <summary>Banked: keep everything. Died: lose half (the kept half rounds down). Quit: lose everything.</summary>
        public static int CoinsKept(int unbanked, bool died, bool banked)
        {
            if (unbanked <= 0) return 0;
            if (died) return unbanked / 2;
            return banked ? unbanked : 0;
        }

        // ------------------------------------------------ perks ------------------------------------------------

        public const int PerkCount = 6;
        public const int MaxEquipped = 2;

        static readonly int[] perkPrices = { 300, 250, 250, 200, 400, 500 };
        static readonly string[] perkNames = { "Double Jump", "Gas Mask", "Warm Coat", "Rubber Boots", "Lucky Charm", "Second Wind" };
        static readonly string[] perkDescriptions =
        {
            "Jump a second time in mid-air.",
            "Acid fog does half damage.",
            "The cold meter fills twice as slowly.",
            "Immune to electrified water.",
            "+20% coins from every potion you survive.",
            "Once per run, get back up at 30 HP instead of dying.",
        };

        static bool Valid(PerkId perk) { int i = (int)perk; return i >= 0 && i < PerkCount; }

        public static int Price(PerkId perk) { return Valid(perk) ? perkPrices[(int)perk] : 0; }
        public static string PerkName(PerkId perk) { return Valid(perk) ? perkNames[(int)perk] : perk.ToString(); }
        public static string PerkDescription(PerkId perk) { return Valid(perk) ? perkDescriptions[(int)perk] : ""; }

        public static bool Owns(SaveData data, PerkId perk)
        {
            return data != null && data.ownedPerks != null && data.ownedPerks.Contains((int)perk);
        }

        /// <summary>Owned AND equipped.</summary>
        public static bool IsEquipped(SaveData data, PerkId perk)
        {
            return Owns(data, perk) && data.equippedPerks != null && data.equippedPerks.Contains((int)perk);
        }

        public static bool CanBuy(SaveData data, PerkId perk)
        {
            return data != null && Valid(perk) && !Owns(data, perk) && data.coins >= Price(perk);
        }

        /// <summary>
        /// Buys a perk: the coins are spent and the perk becomes owned. It is NOT equipped here; the shop equips it
        /// with SetEquipped when a slot is free, so its "bought and equipped" message stays truthful.
        /// </summary>
        public static bool Buy(SaveData data, PerkId perk)
        {
            if (!CanBuy(data, perk)) return false;
            if (data.ownedPerks == null) data.ownedPerks = new List<int>();
            data.coins -= Price(perk);
            data.ownedPerks.Add((int)perk);
            CleanEquipped(data);
            return true;
        }

        /// <summary>How many perks are equipped right now (0..2).</summary>
        public static int EquippedCount(SaveData data)
        {
            if (data == null || data.equippedPerks == null) return 0;
            int n = 0;
            for (int i = 0; i < PerkCount; i++)
                if (IsEquipped(data, (PerkId)i)) n++;
            return n;
        }

        /// <summary>Equip or unequip an owned perk. At most two are equipped: a third is refused (returns false).</summary>
        public static bool SetEquipped(SaveData data, PerkId perk, bool equipped)
        {
            if (data == null || !Valid(perk) || !Owns(data, perk)) return false;
            CleanEquipped(data);
            int id = (int)perk;
            bool isOn = data.equippedPerks.Contains(id);
            if (equipped)
            {
                if (isOn) return true;
                if (data.equippedPerks.Count >= MaxEquipped) return false;
                data.equippedPerks.Add(id);
                return true;
            }
            if (isOn) data.equippedPerks.Remove(id);
            return true;
        }

        /// <summary>Drops equipped entries that are not owned, repeated, or beyond the two slots (hand-edited saves).</summary>
        static void CleanEquipped(SaveData data)
        {
            if (data.equippedPerks == null) { data.equippedPerks = new List<int>(); return; }
            List<int> eq = data.equippedPerks;
            for (int i = eq.Count - 1; i >= 0; i--)
            {
                int id = eq[i];
                bool owned = data.ownedPerks != null && data.ownedPerks.Contains(id);
                if (!owned || eq.IndexOf(id) != i) eq.RemoveAt(i);
            }
            while (eq.Count > MaxEquipped) eq.RemoveAt(eq.Count - 1);
        }

        // ------------------------------------------------ daily run ------------------------------------------------

        /// <summary>yyyymmdd as a number: the seed of that day's Daily Run.</summary>
        public static int DailySeed(DateTime day) { return day.Year * 10000 + day.Month * 100 + day.Day; }

        /// <summary>yyyy-MM-dd, the format of SaveData.dailyDate.</summary>
        public static string DateKey(DateTime day) { return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        /// <summary>A new day clears yesterday's daily best. Returns true if the save changed.</summary>
        public static bool RefreshDaily(SaveData data, DateTime today)
        {
            if (data == null) return false;
            string key = DateKey(today);
            if (data.dailyDate == key) return false;
            if (data.dailyBest == 0 && string.IsNullOrEmpty(data.dailyDate)) return false;
            data.dailyBest = 0;
            data.dailyDate = "";
            return true;
        }

        public static int DailyBest(SaveData data, DateTime today)
        {
            return data != null && data.dailyDate == DateKey(today) ? data.dailyBest : 0;
        }

        // ------------------------------------------------ end of run ------------------------------------------------

        public static string KillerText(DamageKind kind)
        {
            switch (kind)
            {
                case DamageKind.Fire: return "Burned in the fire";
                case DamageKind.Drowning: return "Drowned in the flood";
                case DamageKind.Lightning: return "Struck by lightning";
                case DamageKind.Acid: return "Choked in the acid fog";
                case DamageKind.Cold: return "Froze in the blizzard";
                case DamageKind.Crush: return "Crushed by a collapsing building";
                case DamageKind.Fissure: return "Swallowed by a fissure";
                case DamageKind.Boulder: return "Flattened by a rolling boulder";
                case DamageKind.ElectrifiedWater: return "Electrocuted in the flood water";
                case DamageKind.AcidWater: return "Dissolved in the acid flood";
                case DamageKind.PotionPool: return "Fell into the giant's potion pool";
                case DamageKind.Meteor: return "Flattened by a meteor";
                case DamageKind.Tornado: return "Thrown by the tornado";
                default: return "Finished off by the giant's magic";
            }
        }

        /// <summary>One-line tip for the end screen: the potion's tip, or a specific one for the side effects.</summary>
        public static string DeathTip(DamageKind kind)
        {
            switch (kind)
            {
                case DamageKind.PotionPool: return "The pit around the giant is deadly. Keep to the ring road.";
                case DamageKind.Boulder: return "Boulders roll downhill in a quake. Get off the cliff ramp.";
                case DamageKind.Fissure: return "Fissures open where the ground cracks first. Step off the marked line.";
                case DamageKind.ElectrifiedWater: return "Lightning electrifies flood water. Get out of the water, or wear Rubber Boots.";
                case DamageKind.AcidWater: return "Acid turns the flood toxic. Climb above the water line.";
                case DamageKind.Other: return "Keep moving. Standing still is never safe.";
                default: return PotionCatalog.DeathTip(DamageInfo.PotionOf(kind));
            }
        }

        /// <summary>
        /// Ends a run: settles the unbanked pot, adds XP (always kept), levels up, updates the records and the daily
        /// best, and fills every field of the summary. Clears the ledger. When no run is active it changes nothing and
        /// returns a summary with zeros. The caller saves and raises ProfileChanged.
        /// </summary>
        public static RunSummary FinishRun(SaveData data, RunLedger run, bool died, bool banked, DamageInfo killer,
            int waveReached, int potionsSurvived, float seconds, DateTime today)
        {
            var s = new RunSummary();
            if (data == null) return s;
            bool wasActive = run != null && run.active;
            int levelBefore = LevelForXp(data.xp);
            s.died = died;
            s.banked = banked && !died;
            s.levelBefore = levelBefore;

            if (wasActive)
            {
                if (waveReached < 0) waveReached = 0;
                if (potionsSurvived < 0) potionsSurvived = 0;
                if (seconds < 0f) seconds = 0f;
                s.daily = run.daily;
                s.waveReached = waveReached;
                s.potionsSurvived = potionsSurvived;
                s.secondsSurvived = seconds;

                int earned = run.unbanked < 0 ? 0 : run.unbanked;
                int kept = CoinsKept(earned, died, banked);
                s.coinsEarned = earned;
                s.coinsKept = kept;
                s.coinsLost = earned - kept;
                s.xpGained = potionsSurvived;

                data.coins += kept;
                data.totalCoinsBanked += kept;
                data.xp += potionsSurvived;
                data.totalRuns++;
                data.totalPotionsSurvived += potionsSurvived;
                if (data.survivedPerPotion != null && run.survivedPerPotion != null)
                {
                    int n = Math.Min(data.survivedPerPotion.Length, run.survivedPerPotion.Length);
                    for (int i = 0; i < n; i++) data.survivedPerPotion[i] += run.survivedPerPotion[i];
                }
                if (died)
                {
                    data.totalDeaths++;
                    int k = (int)DamageInfo.PotionOf(killer.kind);
                    if (data.deathsPerPotion != null && k >= 0 && k < data.deathsPerPotion.Length) data.deathsPerPotion[k]++;
                }
                if (waveReached > data.bestWave)
                {
                    data.bestWave = waveReached;
                    s.newBestWave = true;
                }
                if (run.daily)
                {
                    string key = DateKey(today);
                    if (data.dailyDate != key) { data.dailyDate = key; data.dailyBest = 0; }
                    if (waveReached > data.dailyBest) data.dailyBest = waveReached;
                }
                run.Clear();
            }

            data.level = LevelForXp(data.xp);
            s.levelAfter = data.level;
            for (int level = levelBefore + 1; level <= data.level; level++) AddUnlockMessages(level, s.newUnlocks);
            s.levelProgress01 = LevelProgress01(data.xp);
            s.xpToNextLevel = XpToNextLevel(data.xp);
            s.nextUnlock = NextUnlockName(data.level);

            if (died)
            {
                s.hasKiller = true;
                s.killedBy = killer.kind;
                s.killerPotion = DamageInfo.PotionOf(killer.kind);
                s.killerText = KillerText(killer.kind);
                s.tip = DeathTip(killer.kind);
            }
            else
            {
                s.hasKiller = false;
                s.killedBy = DamageKind.Other;
                s.killerPotion = PotionType.Red;
                if (s.banked)
                {
                    s.killerText = "Banked the coins and walked away";
                    s.tip = "Banked coins are yours for good. Spend them on perks in the shop.";
                }
                else
                {
                    s.killerText = "Left the island";
                    s.tip = "Quitting forfeits every unbanked coin. Bank in a calm phase instead.";
                }
            }
            s.bestWave = data.bestWave;
            s.dailyBest = DailyBest(data, today);
            return s;
        }
    }
}
