using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    // =====================================================================================================
    //  Service interfaces. Each is implemented by ONE MonoBehaviour that sets G.X = this in Awake and puts the
    //  null object back in OnDestroy (only if G.X is still itself). Everything else reads G.X - never
    //  FindObjectOfType, never a direct reference to another system's class. The null objects below make every
    //  call safe when a system is missing (main menu scene, edit-mode tests).
    // =====================================================================================================

    public interface IPlayer
    {
        bool Exists { get; }                // false for the null object
        Vector3 Position { get; }           // feet, world space
        Vector3 EyePosition { get; }        // camera, world space
        Vector3 Forward { get; }            // camera forward flattened to XZ, normalised
        float YawDeg { get; }               // heading in degrees, 0 = +Z, clockwise
        Vector3 Velocity { get; }
        Camera Cam { get; }
        float Health { get; }
        float MaxHealth { get; }
        float Stamina01 { get; }
        bool IsAlive { get; }
        bool IsGrounded { get; }
        Region Region { get; }
        // Status, recomputed a few times per second by the player itself.
        bool Sheltered { get; }             // a roof within 6 m overhead
        float WaterDepth { get; }           // metres of water above the feet, 0 = dry
        bool HeadUnderwater { get; }
        float Breath01 { get; }             // 1 = full lungs
        float Cold01 { get; }               // 0 = warm, 1 = freezing and taking damage
        bool InAcidFog { get; }             // camera below the fog surface
        bool NearFire { get; }              // within 5 m of flames or a lit brazier
        bool OnIce { get; }
        bool SecondWindUsed { get; }
        void Damage(DamageInfo info);       // applies perks, raises PlayerDamaged / PlayerDied
        void Kill(DamageInfo info);         // unconditional (pit)
        void Heal(float amount);
        void Shake(float amplitude, float duration);   // camera shake, amplitude in degrees-ish (0.5 small, 3 big)
        void Teleport(Vector3 feet, float yawDeg);
        void SetControl(bool enabled);      // false: no move / look (menus, dead). Does not touch the cursor.
        void ResetForRun(Vector3 feet, float yawDeg);  // full health, meters cleared, control on
    }

    public interface IGameFlow
    {
        RunPhase Phase { get; }
        bool RunActive { get; }             // Countdown, Wave or Calm
        bool Paused { get; }
        bool IsDailyRun { get; }
        int Wave { get; }                   // 0 before the first wave
        float Intensity { get; }            // 1 + 0.12 * (Wave - 1)
        float PhaseTimeLeft { get; }        // seconds left of Countdown / Calm, else 0
        float RunTime { get; }              // seconds since the run started
        int PotionsSurvived { get; }
        System.Random Rng { get; }          // seeded per run (Daily Run = date seed). Use for gameplay randomness.
        IReadOnlyList<PotionThrow> ActiveThrows { get; }   // tell, flight or disaster not yet ended
        void StartRun(bool daily);          // reset in place, countdown
        void RestartRun();                  // same mode again, in under 2 s, no scene reload
        void BankAndLeave();                // only valid while the cash-out prompt is up
        void QuitToMenu();                  // loses unbanked coins
        void SetPaused(bool paused);
        void DebugThrow(PotionType type, Region region);   // testing hook: throw this potion now
    }

    public interface IWeather
    {
        WeatherKind Current { get; }
        WeatherKind Next { get; }           // the state the forecast shows (== Current when none is scheduled)
        float TimeToNext { get; }           // seconds until Next starts blending in
        bool ForecastVisible { get; }       // true in the last 15 s before a change
        WeatherModifiers Mods { get; }      // blended values, already unlock-filtered
        Vector3 WindAt(Vector3 position);   // push in m/s at a position (stronger on the cliffs)
        void ResetForRun(System.Random rng);
        void Force(WeatherKind kind);       // testing hook
    }

    public interface IProgression
    {
        // profile
        int Coins { get; }
        int Xp { get; }
        int Level { get; }
        int MaxLevel { get; }
        float LevelProgress01 { get; }
        int XpToNextLevel { get; }
        string NextUnlockName { get; }
        bool IsUnlocked(PotionType potion);
        bool IsUnlocked(WeatherKind weather);
        bool CombosUnlocked { get; }
        // perks
        bool Owns(PerkId perk);
        bool HasPerk(PerkId perk);          // owned AND equipped
        int Price(PerkId perk);
        string PerkName(PerkId perk);
        string PerkDescription(PerkId perk);
        bool Buy(PerkId perk);              // false if too expensive / already owned
        bool SetEquipped(PerkId perk, bool equipped);   // max two equipped; false if refused
        // run
        int UnbankedCoins { get; }
        float Multiplier { get; }           // x1 .. x5
        BonusObjective Objective { get; }   // current wave's objective, may be null
        void BeginRun(bool daily);
        RunSummary FinishRun(bool died, bool banked, DamageInfo killer, int waveReached, int potionsSurvived, float seconds);
        int DailySeed { get; }              // yyyymmdd
    }

    public interface IAudio
    {
        void Play(Sfx sfx, float volume = 1f);
        void PlayAt(Sfx sfx, Vector3 position, float volume = 1f);
        void SetLoop(LoopSfx loop, float volume);   // 0 stops it; fades over ~0.5 s
        void StopAllLoops();
    }

    /// <summary>Global service locator.</summary>
    public static class G
    {
        public static IPlayer Player = NullPlayer.Instance;
        public static IGameFlow Flow = NullFlow.Instance;
        public static IWeather Weather = NullWeather.Instance;
        public static IProgression Progress = NullProgression.Instance;
        public static IAudio Audio = NullAudio.Instance;

        public static GameSettings Settings { get { return SaveSystem.Data.settings; } }

        public const string GameScene = "Game";
        public const string MenuScene = "MainMenu";

        /// <summary>Set by the menu before loading the Game scene; the GameManager reads it in Start.</summary>
        public static bool StartDailyRun;

        /// <summary>Dev hook: when true the GameManager does not start a run by itself (automated tests drive it).</summary>
        public static bool AutoStartRun = true;
    }

    // ----------------------------------------- null objects -----------------------------------------

    public sealed class NullPlayer : IPlayer
    {
        public static readonly NullPlayer Instance = new NullPlayer();
        public bool Exists { get { return false; } }
        public Vector3 Position { get { return new Vector3(0f, RegionMap.RoadHeight, -26f); } }
        public Vector3 EyePosition { get { return new Vector3(0f, RegionMap.RoadHeight + 1.7f, -26f); } }
        public Vector3 Forward { get { return Vector3.forward; } }
        public float YawDeg { get { return 0f; } }
        public Vector3 Velocity { get { return Vector3.zero; } }
        public Camera Cam { get { return null; } }
        public float Health { get { return 100f; } }
        public float MaxHealth { get { return 100f; } }
        public float Stamina01 { get { return 1f; } }
        public bool IsAlive { get { return true; } }
        public bool IsGrounded { get { return true; } }
        public Region Region { get { return Region.Village; } }
        public bool Sheltered { get { return false; } }
        public float WaterDepth { get { return 0f; } }
        public bool HeadUnderwater { get { return false; } }
        public float Breath01 { get { return 1f; } }
        public float Cold01 { get { return 0f; } }
        public bool InAcidFog { get { return false; } }
        public bool NearFire { get { return false; } }
        public bool OnIce { get { return false; } }
        public bool SecondWindUsed { get { return false; } }
        public void Damage(DamageInfo info) { }
        public void Kill(DamageInfo info) { }
        public void Heal(float amount) { }
        public void Shake(float amplitude, float duration) { }
        public void Teleport(Vector3 feet, float yawDeg) { }
        public void SetControl(bool enabled) { }
        public void ResetForRun(Vector3 feet, float yawDeg) { }
    }

    public sealed class NullFlow : IGameFlow
    {
        public static readonly NullFlow Instance = new NullFlow();
        static readonly List<PotionThrow> none = new List<PotionThrow>();
        readonly System.Random rng = new System.Random(12345);
        public RunPhase Phase { get { return RunPhase.Idle; } }
        public bool RunActive { get { return false; } }
        public bool Paused { get { return false; } }
        public bool IsDailyRun { get { return false; } }
        public int Wave { get { return 0; } }
        public float Intensity { get { return 1f; } }
        public float PhaseTimeLeft { get { return 0f; } }
        public float RunTime { get { return 0f; } }
        public int PotionsSurvived { get { return 0; } }
        public System.Random Rng { get { return rng; } }
        public IReadOnlyList<PotionThrow> ActiveThrows { get { return none; } }
        public void StartRun(bool daily) { }
        public void RestartRun() { }
        public void BankAndLeave() { }
        public void QuitToMenu() { }
        public void SetPaused(bool paused) { }
        public void DebugThrow(PotionType type, Region region) { }
    }

    public sealed class NullWeather : IWeather
    {
        public static readonly NullWeather Instance = new NullWeather();
        public WeatherKind Current { get { return WeatherKind.Clear; } }
        public WeatherKind Next { get { return WeatherKind.Clear; } }
        public float TimeToNext { get { return 999f; } }
        public bool ForecastVisible { get { return false; } }
        public WeatherModifiers Mods { get { return WeatherModifiers.Neutral; } }
        public Vector3 WindAt(Vector3 position) { return Vector3.zero; }
        public void ResetForRun(System.Random rng) { }
        public void Force(WeatherKind kind) { }
    }

    public sealed class NullProgression : IProgression
    {
        public static readonly NullProgression Instance = new NullProgression();
        public int Coins { get { return 0; } }
        public int Xp { get { return 0; } }
        public int Level { get { return 1; } }
        public int MaxLevel { get { return 1; } }
        public float LevelProgress01 { get { return 0f; } }
        public int XpToNextLevel { get { return 0; } }
        public string NextUnlockName { get { return ""; } }
        public bool IsUnlocked(PotionType potion) { return true; }
        public bool IsUnlocked(WeatherKind weather) { return true; }
        public bool CombosUnlocked { get { return true; } }
        public bool Owns(PerkId perk) { return false; }
        public bool HasPerk(PerkId perk) { return false; }
        public int Price(PerkId perk) { return 0; }
        public string PerkName(PerkId perk) { return perk.ToString(); }
        public string PerkDescription(PerkId perk) { return ""; }
        public bool Buy(PerkId perk) { return false; }
        public bool SetEquipped(PerkId perk, bool equipped) { return false; }
        public int UnbankedCoins { get { return 0; } }
        public float Multiplier { get { return 1f; } }
        public BonusObjective Objective { get { return null; } }
        public void BeginRun(bool daily) { }
        public RunSummary FinishRun(bool died, bool banked, DamageInfo killer, int waveReached, int potionsSurvived, float seconds)
        {
            return new RunSummary { died = died, banked = banked, waveReached = waveReached, potionsSurvived = potionsSurvived, secondsSurvived = seconds };
        }
        public int DailySeed { get { return 20260101; } }
    }

    public sealed class NullAudio : IAudio
    {
        public static readonly NullAudio Instance = new NullAudio();
        public void Play(Sfx sfx, float volume = 1f) { }
        public void PlayAt(Sfx sfx, Vector3 position, float volume = 1f) { }
        public void SetLoop(LoopSfx loop, float volume) { }
        public void StopAllLoops() { }
    }
}
