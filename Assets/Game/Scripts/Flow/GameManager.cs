using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionGiant
{
    /// <summary>
    /// The run loop: Idle -> Countdown -> Wave -> Calm -> Wave ... -> Dead / Banked. Owns the potion throws from the tell
    /// to the end of their disasters, the cash-out prompt, pause, restart-in-place and the way back to the menu.
    /// Everything else hears about it through GameEvents and reads it through G.Flow.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public class GameManager : MonoBehaviour, IGameFlow
    {
        [Header("Scene references (assigned by FlowPart)")]
        [Tooltip("Potion and weather data. Becomes GameDatabase.Active in Awake.")] public GameDatabase database;
        [Tooltip("The giant under Actors. Tells us where the held bottle is when a potion is launched.")] public GiantController giant;
        [Tooltip("Pooled bottles under Systems/Pools.")] public PotionProjectile[] projectiles = new PotionProjectile[0];
        [Tooltip("Pooled landing rings under Systems/Pools; rings[i] goes with projectiles[i].")] public LandingRing[] rings = new LandingRing[0];

        [Header("Tuning")]
        [Tooltip("Radius on the ring road where the player spawns (village side, facing the giant).")] public float spawnRadius = 26.5f;
        [Tooltip("Seconds between a wave starting and its first tell.")] public float firstThrowDelay = 0.75f;
        [Tooltip("Chance that a potion targets the region the player is standing in.")] [Range(0f, 1f)] public float playerRegionChance = 0.6f;
        [Tooltip("In the player's own region the potion lands within this many metres of them.")] public float playerTargetRadius = 25f;
        [Tooltip("Random targets elsewhere land between these radii from the island centre.")] public float targetMinRadius = 45f;
        public float targetMaxRadius = 135f;
        [Tooltip("If a potion's disaster object is missing, the throw counts as over after this many seconds.")] public float missingDisasterSeconds = 5f;

        enum Stage { Tell, Flight, Active }

        sealed class ThrowState
        {
            public PotionThrow t;
            public Stage stage;
            public float timer;                 // tell: time left; flight: time left; active: watchdog
            public PotionProjectile projectile; // null when the pool was empty (timer-only flight)
            public bool finished;               // its disaster ended (set from the DisasterEnded handler)
        }

        // Fallback bottle pose when no giant is wired up (matches the imported model).
        static readonly Vector3 DefaultBottle = new Vector3(15f, 46f, 5.2f);

        RunPhase phase = RunPhase.Idle;
        bool paused, daily, autoStartPending, cashOutOpen;
        int wave, potionsSurvived, nextThrowId, runSeed, runSerial;
        float phaseTimer, runTime, cashOutTimer;
        System.Random rng;

        // current wave
        readonly PotionType[] waveTypes = new PotionType[WaveMath.MaxPotionsPerWave];
        int waveCount, waveThrown;
        float nextThrowTimer;
        readonly bool[] regionUsed = new bool[RegionMap.RegionCount];
        readonly bool[] unlocked = new bool[PotionCatalog.Count];
        readonly bool[] lastWaveTypes = new bool[PotionCatalog.Count];

        readonly List<ThrowState> states = new List<ThrowState>(8);
        readonly List<PotionThrow> activeThrows = new List<PotionThrow>(8);
        readonly Stack<ThrowState> freeStates = new Stack<ThrowState>(8);
        System.Action<PotionThrow> landedCallback;

        // ------------------------------------------------ IGameFlow ------------------------------------------------

        public RunPhase Phase { get { return phase; } }
        public bool RunActive { get { return phase == RunPhase.Countdown || phase == RunPhase.Wave || phase == RunPhase.Calm; } }
        public bool Paused { get { return paused; } }
        public bool IsDailyRun { get { return daily; } }
        public int Wave { get { return wave; } }
        public float Intensity { get { return WaveMath.Intensity(wave); } }
        public float PhaseTimeLeft
        {
            get { return phase == RunPhase.Countdown || phase == RunPhase.Calm ? Mathf.Max(0f, phaseTimer) : 0f; }
        }
        public float RunTime { get { return runTime; } }
        public int PotionsSurvived { get { return potionsSurvived; } }
        public System.Random Rng { get { return rng; } }
        public IReadOnlyList<PotionThrow> ActiveThrows { get { return activeThrows; } }

        /// <summary>True while the "Bank N coins and leave" prompt is up (BankAndLeave works only then).</summary>
        public bool CashOutOpen { get { return cashOutOpen; } }
        /// <summary>Seconds the cash-out prompt has left, 0 when it is closed.</summary>
        public float CashOutTimeLeft { get { return cashOutOpen ? Mathf.Max(0f, cashOutTimer) : 0f; } }

        // ------------------------------------------------ lifecycle ------------------------------------------------

        void Awake()
        {
            G.Flow = this;
            if (database != null) GameDatabase.Active = database;
            rng = new System.Random(System.Environment.TickCount);
            landedCallback = OnProjectileLanded;
            for (int i = 0; i < 8; i++) freeStates.Push(new ThrowState());
            // Pooled objects are inactive, so their Awake has not run: set them up now, not on the first throw.
            if (projectiles != null)
                for (int i = 0; i < projectiles.Length; i++)
                    if (projectiles[i] != null) projectiles[i].Prepare();
            if (rings != null)
                for (int i = 0; i < rings.Length; i++)
                    if (rings[i] != null) rings[i].Prepare();
        }

        void OnEnable()
        {
            GameEvents.PlayerDied += HandlePlayerDied;
            GameEvents.DisasterEnded += HandleDisasterEnded;
        }

        void OnDisable()
        {
            GameEvents.PlayerDied -= HandlePlayerDied;
            GameEvents.DisasterEnded -= HandleDisasterEnded;
        }

        void OnDestroy()
        {
            if (paused) Time.timeScale = 1f;
            if (ReferenceEquals(G.Flow, this)) G.Flow = NullFlow.Instance;
        }

        void Start()
        {
            // The run itself starts in the first Update, after every other system's Start has run.
            autoStartPending = G.AutoStartRun;
        }

        void Update()
        {
            if (autoStartPending)
            {
                autoStartPending = false;
                if (G.AutoStartRun && phase == RunPhase.Idle) StartRun(G.StartDailyRun);
            }
            if (phase == RunPhase.Idle) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;   // paused
            int serial = runSerial;

            if (RunActive) runTime += dt;

            TickThrows(dt);
            if (serial != runSerial) return;    // a handler restarted, ended or left the run

            switch (phase)
            {
                case RunPhase.Countdown:
                    phaseTimer -= dt;
                    if (phaseTimer <= 0f) BeginWave(1);
                    break;
                case RunPhase.Wave:
                    TickWave(dt);
                    break;
                case RunPhase.Calm:
                    TickCalm(dt);
                    break;
            }
        }

        // ------------------------------------------------ run control ------------------------------------------------

        public void StartRun(bool dailyRun)
        {
            runSerial++;
            autoStartPending = false;
            if (RunActive) Finish(false, false, default(DamageInfo));   // abandoned mid-run: unbanked coins are lost
            bool promptWasOpen = cashOutOpen;
            cashOutOpen = false;
            paused = false;
            Time.timeScale = 1f;
            ClearThrows();
            Hazards.Reset();
            UiState.Clear();

            daily = dailyRun;
            runSeed = daily ? G.Progress.DailySeed : System.Environment.TickCount;
            rng = new System.Random(runSeed);
            wave = 0;
            potionsSurvived = 0;
            runTime = 0f;
            nextThrowId = 0;
            waveCount = 0;
            waveThrown = 0;
            for (int i = 0; i < lastWaveTypes.Length; i++) lastWaveTypes[i] = false;
            phase = RunPhase.Countdown;
            phaseTimer = WaveMath.CountdownDuration;

            if (promptWasOpen) GameEvents.RaiseCashOutClosed(false);
            G.Progress.BeginRun(daily);
            G.Weather.ResetForRun(rng);
            GameEvents.RaiseRunReset();

            Vector3 spawn = RegionMap.Point(Region.Village, spawnRadius);
            float yawToGiant = Mathf.Atan2(-spawn.x, -spawn.z) * Mathf.Rad2Deg;
            G.Player.ResetForRun(spawn, yawToGiant);

            GameEvents.RaiseRunStarted();
            GameEvents.RaisePhaseChanged(RunPhase.Countdown);
            Debug.Log(daily ? "[PG] Daily run started." : "[PG] Run started.");
        }

        public void RestartRun() { StartRun(daily); }

        public void BankAndLeave()
        {
            if (phase != RunPhase.Calm || !cashOutOpen) return;
            runSerial++;
            cashOutOpen = false;
            CancelTells();
            paused = false;
            Time.timeScale = 1f;
            phase = RunPhase.Banked;
            phaseTimer = 0f;
            RunSummary summary = Finish(false, true, default(DamageInfo));
            G.Player.SetControl(false);
            GameEvents.RaisePhaseChanged(RunPhase.Banked);
            GameEvents.RaiseCashOutClosed(true);
            GameEvents.RaiseRunEnded(summary);
        }

        public void QuitToMenu()
        {
            runSerial++;
            autoStartPending = false;
            paused = false;
            Time.timeScale = 1f;
            UiState.Clear();
            if (RunActive) Finish(false, false, default(DamageInfo));   // coins lost
            cashOutOpen = false;
            ClearThrows();
            Hazards.Reset();
            G.Audio.StopAllLoops();
            if (phase != RunPhase.Idle)
            {
                phase = RunPhase.Idle;
                phaseTimer = 0f;
                GameEvents.RaisePhaseChanged(RunPhase.Idle);
            }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (Application.CanStreamedLevelBeLoaded(G.MenuScene)) SceneManager.LoadScene(G.MenuScene);
            else Debug.LogWarning("[PG] Scene '" + G.MenuScene + "' is not in Build Settings. Run Tools > Potion Giant > Build Scenes.");
        }

        public void SetPaused(bool value)
        {
            if (value && !RunActive) return;
            if (paused == value) return;
            paused = value;
            Time.timeScale = paused ? 0f : 1f;
        }

        public void DebugThrow(PotionType type, Region region)
        {
            if (!RunActive) return;
            BeginThrow(type, region, false);
        }

        // ------------------------------------------------ phases ------------------------------------------------

        void BeginWave(int n)
        {
            wave = n;
            for (int i = 0; i < PotionCatalog.Count; i++) unlocked[i] = G.Progress.IsUnlocked((PotionType)i);
            var waveRng = new System.Random(WaveMath.WaveSeed(runSeed, n));
            waveCount = WaveMath.PickPotions(waveRng, unlocked, lastWaveTypes, WaveMath.PotionsInWave(n), waveTypes);
            for (int i = 0; i < lastWaveTypes.Length; i++) lastWaveTypes[i] = false;
            for (int i = 0; i < waveCount; i++) lastWaveTypes[(int)waveTypes[i]] = true;
            for (int i = 0; i < regionUsed.Length; i++) regionUsed[i] = false;
            waveThrown = 0;
            nextThrowTimer = firstThrowDelay;
            phaseTimer = 0f;
            phase = RunPhase.Wave;
            GameEvents.RaisePhaseChanged(RunPhase.Wave);
            GameEvents.RaiseWaveStarted(n);
        }

        void TickWave(float dt)
        {
            if (waveThrown < waveCount)
            {
                nextThrowTimer -= dt;
                if (nextThrowTimer <= 0f)
                {
                    PotionType type = waveTypes[waveThrown];
                    waveThrown++;
                    nextThrowTimer += WaveMath.PotionGap;
                    BeginThrow(type, PickRegion(), true);
                }
                return;
            }
            if (states.Count > 0) return;   // potions still in the air or disasters still running

            int serial = runSerial;
            GameEvents.RaiseWaveSurvived(wave);
            if (serial != runSerial || phase != RunPhase.Wave) return;
            BeginCalm();
        }

        void BeginCalm()
        {
            // Read the pot after WaveSurvived so objective bonuses are part of the offer.
            int coins = G.Progress.UnbankedCoins;
            float calm = WaveMath.CalmDuration(wave);
            cashOutOpen = coins > 0;
            if (cashOutOpen)
            {
                cashOutTimer = WaveMath.CashOutPromptSeconds;
                // Late waves have a 4 s calm; the decision to bank always gets its full 5 s.
                calm = Mathf.Max(calm, WaveMath.CashOutPromptSeconds);
            }
            phaseTimer = calm;
            phase = RunPhase.Calm;
            GameEvents.RaisePhaseChanged(RunPhase.Calm);
            if (cashOutOpen && phase == RunPhase.Calm) GameEvents.RaiseCashOutOffered(coins, WaveMath.CashOutPromptSeconds);
        }

        void TickCalm(float dt)
        {
            int serial = runSerial;
            if (cashOutOpen)
            {
                cashOutTimer -= dt;
                if (cashOutTimer <= 0f)
                {
                    cashOutOpen = false;
                    GameEvents.RaiseCashOutClosed(false);
                    if (serial != runSerial || phase != RunPhase.Calm) return;
                }
            }
            phaseTimer -= dt;
            if (phaseTimer > 0f) return;
            if (cashOutOpen)
            {
                cashOutOpen = false;
                GameEvents.RaiseCashOutClosed(false);
                if (serial != runSerial || phase != RunPhase.Calm) return;
            }
            BeginWave(wave + 1);
        }

        void HandlePlayerDied(DamageInfo info)
        {
            if (!RunActive) return;
            runSerial++;
            bool promptWasOpen = cashOutOpen;
            cashOutOpen = false;
            CancelTells();
            paused = false;
            Time.timeScale = 1f;
            phase = RunPhase.Dead;
            phaseTimer = 0f;
            RunSummary summary = Finish(true, false, info);
            G.Player.SetControl(false);
            GameEvents.RaisePhaseChanged(RunPhase.Dead);
            if (promptWasOpen) GameEvents.RaiseCashOutClosed(false);
            GameEvents.RaiseRunEnded(summary);
        }

        RunSummary Finish(bool died, bool banked, DamageInfo killer)
        {
            RunSummary summary = null;
            try
            {
                summary = G.Progress.FinishRun(died, banked, killer, wave, potionsSurvived, runTime);
            }
            catch (System.Exception e)
            {
                Debug.LogError("[PG] FinishRun failed: " + e);
            }
            if (summary == null)
            {
                summary = new RunSummary
                {
                    died = died, banked = banked, daily = daily, waveReached = wave, potionsSurvived = potionsSurvived,
                    secondsSurvived = runTime, hasKiller = died, killedBy = killer.kind, killerPotion = DamageInfo.PotionOf(killer.kind),
                };
            }
            return summary;
        }

        // ------------------------------------------------ throws ------------------------------------------------

        void BeginThrow(PotionType type, Region region, bool scheduled)
        {
            int w = Mathf.Max(1, wave);
            Vector3 target = TargetPoint(region);
            var t = new PotionThrow
            {
                id = ++nextThrowId,
                type = type,
                region = region,
                target = target,
                wave = w,
                intensity = WaveMath.Intensity(w),
                tellDuration = WaveMath.TellDuration(w),
                flightDuration = WaveMath.FlightDuration,
            };
            t.colourHidden = ColourHidden(target);
            if (scheduled) regionUsed[(int)region] = true;

            ThrowState s = freeStates.Count > 0 ? freeStates.Pop() : new ThrowState();
            s.t = t;
            s.stage = Stage.Tell;
            s.timer = t.tellDuration;
            s.projectile = null;
            s.finished = false;
            states.Add(s);
            activeThrows.Add(t);
            GameEvents.RaisePotionTell(t);
        }

        /// <summary>Fog: the bottle's colour cannot be read when the player is too far from where it is held up.</summary>
        bool ColourHidden(Vector3 target)
        {
            float range = G.Weather.Mods.colourReadRange;
            if (range <= 0f || range > 100000f) return false;
            Vector3 heldAt = giant != null ? giant.RaisedBottlePoint(target) : DefaultBottle;
            return (G.Player.EyePosition - heldAt).sqrMagnitude > range * range;
        }

        /// <summary>60% the player's region, else another one; never a region this wave has already hit.</summary>
        Region PickRegion()
        {
            Vector3 pp = G.Player.Position;
            int playerRegion = (int)RegionMap.RegionAt(pp.x, pp.z);
            if (!regionUsed[playerRegion] && rng.NextDouble() < playerRegionChance) return (Region)playerRegion;

            int n = 0;
            for (int r = 0; r < regionUsed.Length; r++) if (!regionUsed[r] && r != playerRegion) n++;
            if (n > 0)
            {
                int k = rng.Next(n);
                for (int r = 0; r < regionUsed.Length; r++)
                {
                    if (regionUsed[r] || r == playerRegion) continue;
                    if (k-- == 0) return (Region)r;
                }
            }
            if (!regionUsed[playerRegion]) return (Region)playerRegion;
            return (Region)rng.Next(RegionMap.RegionCount);
        }

        /// <summary>
        /// Where in the region the potion lands. In the player's own region it lands within playerTargetRadius of them,
        /// so standing still is never safe; elsewhere it is a random point of the wedge.
        /// </summary>
        Vector3 TargetPoint(Region region)
        {
            IPlayer player = G.Player;
            Vector3 pp = player.Position;
            if (player.Exists && RegionMap.RegionAt(pp.x, pp.z) == region)
            {
                double angle = rng.NextDouble() * System.Math.PI * 2.0;
                float dist = playerTargetRadius * Mathf.Sqrt((float)rng.NextDouble());
                float x = pp.x + Mathf.Cos((float)angle) * dist;
                float z = pp.z + Mathf.Sin((float)angle) * dist;
                // Keep it on solid ground inside this wedge: off the pit and the beach, off the neighbours.
                float radius = Mathf.Clamp(RegionMap.Radius(x, z), RegionMap.RoadOuter + 3f, RegionMap.RegionOuter - 8f);
                float offset = Mathf.DeltaAngle(RegionMap.CentreAngleDeg(region), RegionMap.BlenderAngleDeg(x, z));
                return RegionMap.Point(region, radius, Mathf.Clamp(offset, -33f, 33f));
            }
            return RegionMap.RandomPoint(region, rng, targetMinRadius, targetMaxRadius);
        }

        void TickThrows(float dt)
        {
            int serial = runSerial;
            for (int i = states.Count - 1; i >= 0; i--)
            {
                if (i >= states.Count) continue;    // a handler shortened the list
                ThrowState s = states[i];
                switch (s.stage)
                {
                    case Stage.Tell:
                        s.timer -= dt;
                        if (s.timer <= 0f) Launch(s);
                        break;

                    case Stage.Flight:
                        s.timer -= dt;
                        // Normally the projectile calls back on impact; the timer covers an empty pool or a lost bottle.
                        if (s.projectile == null ? s.timer <= 0f : s.timer <= -0.5f) Land(s);
                        break;

                    case Stage.Active:
                        if (!s.finished)
                        {
                            s.timer -= dt;
                            if (s.timer <= 0f) ForceEnd(s);
                        }
                        if (s.finished)
                        {
                            PotionThrow t = s.t;
                            t.ended = true;
                            RemoveState(i);
                            if (RunActive && G.Player.IsAlive)
                            {
                                potionsSurvived++;
                                GameEvents.RaisePotionSurvived(t);
                            }
                        }
                        break;
                }
                if (serial != runSerial) return;
            }
        }

        void Launch(ThrowState s)
        {
            PotionThrow t = s.t;
            s.stage = Stage.Flight;
            s.timer = t.flightDuration;
            Vector3 from = giant != null ? giant.BottlePosition : DefaultBottle;

            s.projectile = null;
            if (projectiles != null)
            {
                for (int i = 0; i < projectiles.Length; i++)
                {
                    PotionProjectile p = projectiles[i];
                    if (p == null || p.InUse) continue;
                    LandingRing ring = rings != null && i < rings.Length ? rings[i] : null;
                    p.Launch(t, from, ring, landedCallback);
                    s.projectile = p;
                    break;
                }
            }
            GameEvents.RaisePotionLaunched(t);
        }

        void OnProjectileLanded(PotionThrow t)
        {
            for (int i = 0; i < states.Count; i++)
            {
                if (states[i].t != t) continue;
                if (states[i].stage == Stage.Flight) Land(states[i]);
                return;
            }
        }

        void Land(ThrowState s)
        {
            PotionThrow t = s.t;
            s.stage = Stage.Active;
            s.projectile = null;
            s.finished = false;
            t.landed = true;

            Disaster disaster = Disaster.Get(t.type);
            if (disaster == null)
            {
                Debug.LogWarning("[PG] No disaster in the scene for the " + PotionCatalog.Name(t.type) + ". Treating it as over in " + missingDisasterSeconds + " s.");
                s.timer = missingDisasterSeconds;
            }
            else
            {
                try
                {
                    disaster.Begin(t);
                    // Watchdog: a disaster that never reports its end must not soft-lock the wave.
                    s.timer = Mathf.Max(disaster.Duration, missingDisasterSeconds) + 10f;
                }
                catch (System.Exception e)
                {
                    Debug.LogError("[PG] " + PotionCatalog.DisasterName(t.type) + " failed to start: " + e);
                    s.timer = missingDisasterSeconds;
                }
            }
            GameEvents.RaisePotionLanded(t);
        }

        void ForceEnd(ThrowState s)
        {
            Disaster disaster = s.t.disaster;
            if (disaster != null && disaster.Running && disaster.Throw == s.t)
            {
                Debug.LogWarning("[PG] " + PotionCatalog.DisasterName(s.t.type) + " overran its duration; ending it.");
                try { disaster.End(); }
                catch (System.Exception e) { Debug.LogError("[PG] " + PotionCatalog.DisasterName(s.t.type) + " failed to end: " + e); }
            }
            s.finished = true;
        }

        void HandleDisasterEnded(Disaster disaster)
        {
            PotionThrow t = disaster != null ? disaster.Throw : null;
            if (t == null) return;
            // Only flag it here: this can arrive in the middle of our own loop (a new Begin ends the old disaster).
            for (int i = 0; i < states.Count; i++)
            {
                if (states[i].t != t) continue;
                states[i].finished = true;
                return;
            }
        }

        /// <summary>
        /// Stop throwing: bottles still in the giant's hand are dropped. Bottles already in the air land and their
        /// disasters play out behind the end screen.
        /// </summary>
        void CancelTells()
        {
            for (int i = states.Count - 1; i >= 0; i--)
            {
                if (states[i].stage != Stage.Tell) continue;
                states[i].t.ended = true;
                RemoveState(i);
            }
        }

        void RemoveState(int index)
        {
            ThrowState s = states[index];
            states.RemoveAt(index);
            activeThrows.Remove(s.t);
            s.t = null;
            s.projectile = null;
            s.finished = false;
            freeStates.Push(s);
        }

        void ClearThrows()
        {
            for (int i = states.Count - 1; i >= 0; i--)
            {
                states[i].t.ended = true;
                RemoveState(i);
            }
            activeThrows.Clear();
            if (projectiles != null)
                for (int i = 0; i < projectiles.Length; i++)
                    if (projectiles[i] != null) projectiles[i].Cancel();
            if (rings != null)
                for (int i = 0; i < rings.Length; i++)
                    if (rings[i] != null) rings[i].Hide();
        }
    }
}
