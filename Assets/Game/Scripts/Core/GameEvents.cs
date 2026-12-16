using System;

namespace PotionGiant
{
    /// <summary>
    /// Global game events. Systems talk through these instead of holding references to each other.
    /// Subscribe in OnEnable, unsubscribe in OnDisable. Only the owner listed in the comment raises an event.
    /// </summary>
    public static class GameEvents
    {
        // ---- run flow (raised by GameManager) ----
        public static event Action<RunPhase> PhaseChanged;
        public static event Action RunStarted;                    // a new run begins (after RunReset)
        public static event Action RunReset;                      // map, hazards and systems must reset in place for a new run
        public static event Action<int> WaveStarted;              // wave number, 1-based
        public static event Action<int> WaveSurvived;             // all disasters of the wave ended, player alive
        public static event Action<PotionThrow> PotionTell;       // giant raises the bottle
        public static event Action<PotionThrow> PotionLaunched;   // bottle in the air, landing ring visible
        public static event Action<PotionThrow> PotionLanded;     // disaster begins
        public static event Action<PotionThrow> PotionSurvived;   // its disaster ended with the player alive
        public static event Action<RunSummary> RunEnded;          // died or banked
        public static event Action<int, float> CashOutOffered;    // coins on offer, seconds the prompt stays
        public static event Action<bool> CashOutClosed;           // true = banked

        // ---- disasters (raised by Disaster base class) ----
        public static event Action<Disaster> DisasterStarted;
        public static event Action<Disaster> DisasterEnded;

        // ---- player (raised by the player) ----
        public static event Action<DamageInfo> PlayerDamaged;
        public static event Action<DamageInfo> PlayerDied;
        public static event Action PlayerRevived;                 // Second Wind perk

        // ---- weather (raised by WeatherSystem) ----
        public static event Action<WeatherKind, WeatherKind> WeatherChanged;   // from, to (blend starts)
        public static event Action<WeatherKind, float> WeatherForecast;        // next state, seconds until it arrives

        // ---- progression (raised by Progression) ----
        public static event Action<int> CoinsAwarded;             // amount added to the unbanked pot
        public static event Action<BonusObjective> ObjectiveChanged;
        public static event Action ProfileChanged;                // banked coins, xp, level, perks changed
        public static event Action SettingsChanged;               // raised by whoever edits SaveSystem.Data.settings

        // ---- presentation (anyone may raise) ----
        public static event Action<string, float> Subtitle;       // giant taunts: text, seconds
        public static event Action<string> Toast;                 // short HUD message

        // ---- intensity (raised by GameManager, NearMissDetector and GiantController) ----
        public static event Action<int> RageStarted;              // every fifth wave: the giant roars, more potions, double coins
        public static event Action<int> RageEnded;                // that wave is over (survived, died or the run was reset)
        public static event Action<int> SuddenDeathStarted;       // first wave at or above WaveMath.SuddenDeathWave
        public static event Action<DamageKind, float, int> NearMiss;   // what missed the player, by how many metres, bonus coins paid (may be 0)
        public static event Action<UnityEngine.Vector3, float> GiantStomp;  // where his foot landed, strength 0..1

        public static void RaisePhaseChanged(RunPhase p) { var h = PhaseChanged; if (h != null) h(p); }
        public static void RaiseRunStarted() { var h = RunStarted; if (h != null) h(); }
        public static void RaiseRunReset() { var h = RunReset; if (h != null) h(); }
        public static void RaiseWaveStarted(int wave) { var h = WaveStarted; if (h != null) h(wave); }
        public static void RaiseWaveSurvived(int wave) { var h = WaveSurvived; if (h != null) h(wave); }
        public static void RaisePotionTell(PotionThrow t) { var h = PotionTell; if (h != null) h(t); }
        public static void RaisePotionLaunched(PotionThrow t) { var h = PotionLaunched; if (h != null) h(t); }
        public static void RaisePotionLanded(PotionThrow t) { var h = PotionLanded; if (h != null) h(t); }
        public static void RaisePotionSurvived(PotionThrow t) { var h = PotionSurvived; if (h != null) h(t); }
        public static void RaiseRunEnded(RunSummary s) { var h = RunEnded; if (h != null) h(s); }
        public static void RaiseCashOutOffered(int coins, float seconds) { var h = CashOutOffered; if (h != null) h(coins, seconds); }
        public static void RaiseCashOutClosed(bool banked) { var h = CashOutClosed; if (h != null) h(banked); }
        public static void RaiseDisasterStarted(Disaster d) { var h = DisasterStarted; if (h != null) h(d); }
        public static void RaiseDisasterEnded(Disaster d) { var h = DisasterEnded; if (h != null) h(d); }
        public static void RaisePlayerDamaged(DamageInfo d) { var h = PlayerDamaged; if (h != null) h(d); }
        public static void RaisePlayerDied(DamageInfo d) { var h = PlayerDied; if (h != null) h(d); }
        public static void RaisePlayerRevived() { var h = PlayerRevived; if (h != null) h(); }
        public static void RaiseWeatherChanged(WeatherKind from, WeatherKind to) { var h = WeatherChanged; if (h != null) h(from, to); }
        public static void RaiseWeatherForecast(WeatherKind next, float seconds) { var h = WeatherForecast; if (h != null) h(next, seconds); }
        public static void RaiseCoinsAwarded(int amount) { var h = CoinsAwarded; if (h != null) h(amount); }
        public static void RaiseObjectiveChanged(BonusObjective o) { var h = ObjectiveChanged; if (h != null) h(o); }
        public static void RaiseProfileChanged() { var h = ProfileChanged; if (h != null) h(); }
        public static void RaiseSettingsChanged() { var h = SettingsChanged; if (h != null) h(); }
        public static void RaiseSubtitle(string text, float seconds) { var h = Subtitle; if (h != null) h(text, seconds); }
        public static void RaiseToast(string text) { var h = Toast; if (h != null) h(text); }
        public static void RaiseRageStarted(int wave) { var h = RageStarted; if (h != null) h(wave); }
        public static void RaiseRageEnded(int wave) { var h = RageEnded; if (h != null) h(wave); }
        public static void RaiseSuddenDeathStarted(int wave) { var h = SuddenDeathStarted; if (h != null) h(wave); }
        public static void RaiseNearMiss(DamageKind kind, float metres, int bonusCoins) { var h = NearMiss; if (h != null) h(kind, metres, bonusCoins); }
        public static void RaiseGiantStomp(UnityEngine.Vector3 point, float strength) { var h = GiantStomp; if (h != null) h(point, strength); }
    }
}
