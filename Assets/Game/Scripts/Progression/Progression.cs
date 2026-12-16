using System;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// The hook: coins, streak multiplier, XP and levels, perks, bonus objectives, records and the Daily Run.
    /// Lives under Systems in both scenes. The rules themselves are in ProgressionRules / RunLedger / ObjectiveTracker
    /// (plain classes, unit-tested); this component wires them to GameEvents and the save file.
    /// </summary>
    [DefaultExecutionOrder(-95)]
    [DisallowMultipleComponent]
    public class Progression : MonoBehaviour, IProgression
    {
        [Header("Tuning")]
        [Tooltip("Seconds between two checks of the bonus objective.")] [Min(0.05f)] public float objectivePollInterval = 0.25f;
        [Tooltip("The objective is chosen when the wave's first potion is raised. If none is raised for this long, a general one is picked.")]
        public float objectiveMaxWait = 2f;

        [Header("This run (live, read-only)")]
        public RunLedger ledger = new RunLedger();

        readonly ObjectiveTracker tracker = new ObjectiveTracker();
        System.Random objectiveRng;
        bool objectivePending;
        float objectiveWait, pollTimer;
        int lastObjectiveKind = -1;
        DateTime runDay;

        // ------------------------------------------------ profile ------------------------------------------------

        static SaveData Save { get { return SaveSystem.Data; } }
        static bool UnlockAll { get { return SaveSystem.Data.settings.unlockEverything; } }

        public int Coins { get { return Save.coins; } }
        public int Xp { get { return Save.xp; } }
        public int Level { get { return ProgressionRules.LevelForXp(Save.xp); } }
        public int MaxLevel { get { return ProgressionRules.MaxLevel; } }
        public float LevelProgress01 { get { return ProgressionRules.LevelProgress01(Save.xp); } }
        public int XpToNextLevel { get { return ProgressionRules.XpToNextLevel(Save.xp); } }
        public string NextUnlockName { get { return ProgressionRules.NextUnlockName(Level); } }
        public bool IsUnlocked(PotionType potion) { return ProgressionRules.IsUnlocked(potion, Level, UnlockAll); }
        public bool IsUnlocked(WeatherKind weather) { return ProgressionRules.IsUnlocked(weather, Level, UnlockAll); }
        public bool CombosUnlocked { get { return ProgressionRules.CombosUnlocked(Level, UnlockAll); } }

        // ------------------------------------------------ perks ------------------------------------------------

        public bool Owns(PerkId perk) { return ProgressionRules.Owns(Save, perk); }
        public bool HasPerk(PerkId perk) { return ProgressionRules.IsEquipped(Save, perk); }
        public int Price(PerkId perk) { return ProgressionRules.Price(perk); }
        public string PerkName(PerkId perk) { return ProgressionRules.PerkName(perk); }
        public string PerkDescription(PerkId perk) { return ProgressionRules.PerkDescription(perk); }

        public bool Buy(PerkId perk)
        {
            if (!ProgressionRules.Buy(Save, perk)) return false;
            SaveSystem.Save();
            GameEvents.RaiseProfileChanged();
            return true;
        }

        public bool SetEquipped(PerkId perk, bool equipped)
        {
            if (!ProgressionRules.SetEquipped(Save, perk, equipped)) return false;
            SaveSystem.Save();
            GameEvents.RaiseProfileChanged();
            return true;
        }

        // ------------------------------------------------ run ------------------------------------------------

        public int UnbankedCoins { get { return ledger.unbanked; } }
        public float Multiplier { get { return ledger.Multiplier; } }
        public BonusObjective Objective { get { return tracker.Current; } }
        public int DailySeed { get { return ProgressionRules.DailySeed(DateTime.Now); } }

        public void BeginRun(bool daily)
        {
            runDay = DateTime.Now;
            ledger.Begin(daily);
            tracker.Clear();
            objectivePending = false;
            lastObjectiveKind = -1;
        }

        public RunSummary FinishRun(bool died, bool banked, DamageInfo killer, int waveReached, int potionsSurvived, float seconds)
        {
            bool wasActive = ledger.active;
            RunSummary summary = Settle(died, banked, killer, waveReached, potionsSurvived, seconds);
            if (!wasActive) return summary;
            if (tracker.Abandon()) GameEvents.RaiseObjectiveChanged(tracker.Current);
            GameEvents.RaiseProfileChanged();
            return summary;
        }

        /// <summary>Writes the run into the save. No events, so it is also safe while the application shuts down.</summary>
        RunSummary Settle(bool died, bool banked, DamageInfo killer, int waveReached, int potionsSurvived, float seconds)
        {
            objectivePending = false;
            bool wasActive = ledger.active;
            // A Daily Run started before midnight still counts for the day it was started on.
            DateTime day = wasActive && ledger.daily ? runDay : DateTime.Now;
            RunSummary summary = ProgressionRules.FinishRun(Save, ledger, died, banked, killer, waveReached, potionsSurvived, seconds, day);
            if (wasActive) SaveSystem.Save();
            return summary;
        }

        // ------------------------------------------------ lifecycle ------------------------------------------------

        void Awake()
        {
            G.Progress = this;
            ledger.Clear();
            SaveData data = Save;
            int level = ProgressionRules.LevelForXp(data.xp);   // XP is the truth; the stored level is a copy
            bool changed = data.level != level;
            data.level = level;
            if (ProgressionRules.RefreshDaily(data, DateTime.Now)) changed = true;
            if (changed) SaveSystem.Save();
        }

        void OnDestroy()
        {
            if (ReferenceEquals(G.Progress, this)) G.Progress = NullProgression.Instance;
        }

        /// <summary>Closing the game mid-run counts as quitting: the unbanked coins are gone, the XP is kept.</summary>
        void OnApplicationQuit()
        {
            if (!ledger.active) return;
            IGameFlow flow = G.Flow;
            Settle(false, false, default(DamageInfo), flow.Wave, flow.PotionsSurvived, flow.RunTime);
        }

        void OnEnable()
        {
            GameEvents.WaveStarted += HandleWaveStarted;
            GameEvents.WaveSurvived += HandleWaveSurvived;
            GameEvents.PotionTell += HandlePotionTell;
            GameEvents.PotionLanded += HandlePotionLanded;
            GameEvents.PotionSurvived += HandlePotionSurvived;
            GameEvents.PlayerDamaged += HandlePlayerDamaged;
        }

        void OnDisable()
        {
            GameEvents.WaveStarted -= HandleWaveStarted;
            GameEvents.WaveSurvived -= HandleWaveSurvived;
            GameEvents.PotionTell -= HandlePotionTell;
            GameEvents.PotionLanded -= HandlePotionLanded;
            GameEvents.PotionSurvived -= HandlePotionSurvived;
            GameEvents.PlayerDamaged -= HandlePlayerDamaged;
        }

        void Update()
        {
            if (!ledger.active) return;
            float dt = Time.deltaTime;
            if (objectivePending)
            {
                objectiveWait += dt;
                if (objectiveWait >= objectiveMaxWait) CreateObjective(null);
                return;
            }
            if (!tracker.Active) return;
            pollTimer += dt;
            if (pollTimer < objectivePollInterval) return;
            float step = pollTimer;
            pollTimer = 0f;
            if (tracker.Tick(ObjectiveSample.Capture(), step)) AnnounceObjective();
        }

        // ------------------------------------------------ events ------------------------------------------------

        void HandleWaveStarted(int wave)
        {
            if (!ledger.active) return;
            ledger.BeginWave(wave);

            // Roll now (so a Daily Run draws its numbers in a fixed order), choose when the first bottle goes up a
            // moment later: only then is it known which objectives make sense.
            System.Random rng = G.Flow.Rng;
            objectiveRng = rng != null ? new System.Random(rng.Next()) : new System.Random();
            tracker.Clear();
            objectivePending = true;
            objectiveWait = 0f;
        }

        void HandlePotionTell(PotionThrow t)
        {
            if (objectivePending && ledger.active) CreateObjective(t);
        }

        void CreateObjective(PotionThrow first)
        {
            objectivePending = false;
            pollTimer = 0f;
            ObjectiveSample sample = ObjectiveSample.Capture();
            ObjectiveKind kind = ObjectiveTracker.Pick(objectiveRng, first, sample, lastObjectiveKind);
            lastObjectiveKind = (int)kind;
            tracker.Begin(kind, first, ledger.wave, objectiveRng, sample);
            GameEvents.RaiseObjectiveChanged(tracker.Current);
        }

        void HandlePotionLanded(PotionThrow t)
        {
            if (tracker.Active && tracker.OnPotionLanded(t, ObjectiveSample.Capture())) AnnounceObjective();
        }

        void HandlePlayerDamaged(DamageInfo info)
        {
            if (tracker.OnDamaged(info.amount)) AnnounceObjective();
        }

        void HandlePotionSurvived(PotionThrow t)
        {
            if (t == null || !ledger.active) return;
            int paid = ledger.PayPotion(t.type, t.wave, HasPerk(PerkId.LuckyCharm));
            if (paid > 0) GameEvents.RaiseCoinsAwarded(paid);   // the HUD shows it and plays the coin sound
        }

        void HandleWaveSurvived(int wave)
        {
            if (!ledger.active) return;
            objectivePending = false;
            bool wasActive = tracker.Active;
            bool completed = tracker.OnWaveSurvived(ObjectiveSample.Capture());
            if (wasActive) GameEvents.RaiseObjectiveChanged(tracker.Current);
            int bonus = ledger.EndWave(wave, completed);
            if (bonus <= 0) return;
            GameEvents.RaiseCoinsAwarded(bonus);
            GameEvents.RaiseToast("Bonus objective: +" + bonus + " coins");
        }

        /// <summary>Tells the HUD about a change during the wave. The bonus itself is paid when the wave is survived.</summary>
        void AnnounceObjective()
        {
            BonusObjective o = tracker.Current;
            GameEvents.RaiseObjectiveChanged(o);
            if (o.state == ObjectiveState.Completed) GameEvents.RaiseToast("Objective done! Survive the wave for +50% coins");
        }
    }
}
