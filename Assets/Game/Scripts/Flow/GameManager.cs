using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionGiant
{
    /// <summary>
    /// The run loop: Idle -> Countdown -> Wave -> Calm -> Wave ... -> Dead / Banked. Owns the potion throws from the tell
    /// to the end of their disasters, the cash-out prompt, pause, restart-in-place and the way back to the menu.
    /// WaveScheduler says when a potion is due and ThrowPlanner where it lands (at the player) and whether it is fair;
    /// this class feeds them the situation and carries the throws out. Every fifth wave is a rage wave with double coins.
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

        [Tooltip("Short slow motion on close calls; on the same object.")] public TimePunch timePunch;

        [Header("Tuning")]
        [Tooltip("Where a run starts: metres from the island centre, in the village, facing the giant. Far enough out to see all of him.")] public float spawnRadius = RegionMap.SpawnRadius;
        [Tooltip("Debug throws into the player's own region land within this many metres of them.")] public float playerTargetRadius = 25f;
        [Tooltip("Debug throws elsewhere land between these radii from the island centre.")] public float targetMinRadius = 45f;
        public float targetMaxRadius = 135f;
        [Tooltip("While the bottle is held up its landing point follows the player this often (seconds).")] public float reaimInterval = 0.1f;
        [Tooltip("If a potion's disaster object is missing, the throw counts as over after this many seconds.")] public float missingDisasterSeconds = 5f;

        enum Stage { Tell, Flight, Active }

        sealed class ThrowState
        {
            public PotionThrow t;
            public Stage stage;
            public float timer;                 // tell: time left; flight: time left; active: watchdog
            public PotionProjectile projectile; // null when the pool was empty (timer-only flight)
            public bool finished;               // its disaster ended (set from the DisasterEnded handler)
            public float flown;                 // active: seconds since it landed
            public bool follows;                // scheduled throws are re-aimed at the player until the bottle leaves the hand
            public float reaim;
            public ThrowRole role;
            public float bearingOffset, distance01;
        }

        // Fallback bottle pose when no giant is wired up (matches the imported model).
        static readonly Vector3 DefaultBottle = new Vector3(15f, 46f, 5.2f);

        RunPhase phase = RunPhase.Idle;
        bool paused, daily, autoStartPending, cashOutOpen;
        int wave, potionsSurvived, nextThrowId, runSeed, runSerial;
        float phaseTimer, runTime, cashOutTimer;
        System.Random rng;

        // current wave
        readonly WaveScheduler scheduler = new WaveScheduler();
        readonly ThrowSituation situation = new ThrowSituation();
        readonly bool[] unlocked = new bool[PotionCatalog.Count];
        readonly bool[] lastWaveTypes = new bool[PotionCatalog.Count];
        bool rageActive;
        int rageWave;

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
        /// <summary>True during a rage wave (double coins).</summary>
        public bool RageActive { get { return rageActive; } }
        /// <summary>True from wave WaveMath.SuddenDeathWave on.</summary>
        public bool SuddenDeath { get { return RunActive && WaveMath.IsSuddenDeath(wave); } }

        // ------------------------------------------------ lifecycle ------------------------------------------------

        void Awake()
        {
            G.Flow = this;
            if (database != null) GameDatabase.Active = database;
            rng = new System.Random(System.Environment.TickCount);
            landedCallback = OnProjectileLanded;
            if (timePunch == null) timePunch = GetComponent<TimePunch>();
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
            RestoreTime();
            EndRage();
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
            CollectRefuges();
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
            RestoreTime();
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
            RestoreTime();
            EndRage();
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
            if (timePunch != null) timePunch.Forget();
            Time.timeScale = paused ? 0f : 1f;
        }

        public void DebugThrow(PotionType type, Region region)
        {
            if (!RunActive) return;
            BeginThrow(type, region);
        }

        // ------------------------------------------------ phases ------------------------------------------------

        void BeginWave(int n)
        {
            wave = n;
            for (int i = 0; i < PotionCatalog.Count; i++) unlocked[i] = G.Progress.IsUnlocked((PotionType)i);
            scheduler.Begin(n, runSeed, unlocked, lastWaveTypes);
            phaseTimer = 0f;
            phase = RunPhase.Wave;
            int serial = runSerial;
            GameEvents.RaisePhaseChanged(RunPhase.Wave);
            if (serial != runSerial) return;
            GameEvents.RaiseWaveStarted(n);
            if (serial != runSerial) return;
            if (n == WaveMath.SuddenDeathWave) GameEvents.RaiseSuddenDeathStarted(n);
            if (WaveMath.IsRage(n))
            {
                rageActive = true;
                rageWave = n;
                GameEvents.RaiseRageStarted(n);
            }
        }

        void EndRage()
        {
            if (!rageActive) return;
            rageActive = false;
            GameEvents.RaiseRageEnded(rageWave);
        }

        void TickWave(float dt)
        {
            if (!scheduler.Done)
            {
                if (states.Count == 0) scheduler.Hurry(0.5f);   // nothing is happening: do not keep anybody waiting
                BuildSituation();
                ThrowPlan plan;
                if (scheduler.Tick(dt, situation, out plan)) BeginPlanned(plan);
                return;
            }
            if (states.Count > 0) return;   // potions still in the air or disasters still running

            for (int i = 0; i < lastWaveTypes.Length; i++) lastWaveTypes[i] = scheduler.WasUsed((PotionType)i);
            int serial = runSerial;
            int before = G.Progress.UnbankedCoins;
            GameEvents.RaiseWaveSurvived(wave);
            if (serial != runSerial || phase != RunPhase.Wave) return;
            PayRageDouble(before);
            EndRage();
            if (serial != runSerial || phase != RunPhase.Wave) return;
            BeginCalm();
        }

        // ------------------------------------------------ extra coins ------------------------------------------------

        /// <summary>Rage waves pay double: whatever the pot has just gained is paid a second time.</summary>
        void PayRageDouble(int coinsBefore)
        {
            if (!rageActive) return;
            AddBonusCoins((G.Progress.UnbankedCoins - coinsBefore) * (WaveMath.RageCoinMultiplier - 1));
        }

        /// <summary>Puts extra coins into the unbanked pot (rage waves, close calls). Returns what was really added.</summary>
        public int AddBonusCoins(int coins)
        {
            if (coins <= 0 || !RunActive) return 0;
            var progression = G.Progress as Progression;
            if (progression == null || progression.ledger == null || !progression.ledger.active) return 0;
            progression.ledger.unbanked += coins;
            GameEvents.RaiseCoinsAwarded(coins);
            return coins;
        }

        /// <summary>A lethal hit missed the player by under two metres: coins, a toast, a blink of slow motion.</summary>
        public void CloseCall(DamageKind kind, float metres)
        {
            if (phase != RunPhase.Wave || !G.Player.IsAlive) return;
            int coins = AddBonusCoins(WaveMath.CloseCallBonus(wave));
            if (timePunch != null) timePunch.Punch();
            G.Audio.Play(Sfx.CloseCall);
            GameEvents.RaiseNearMiss(kind, metres, coins);
            GameEvents.RaiseToast(coins > 0 ? "CLOSE CALL  +" + coins : "CLOSE CALL");
        }

        // ------------------------------------------------ phases, continued ------------------------------------------------

        void BeginCalm()
        {
            // Read the pot after WaveSurvived so objective bonuses are part of the offer.
            int coins = G.Progress.UnbankedCoins;
            cashOutOpen = coins > 0;
            if (cashOutOpen) cashOutTimer = WaveMath.CashOutPromptSeconds;
            phaseTimer = WaveMath.CalmDuration(wave, cashOutOpen);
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
            RestoreTime();
            phase = RunPhase.Dead;
            phaseTimer = 0f;
            RunSummary summary = Finish(true, false, info);
            G.Player.SetControl(false);
            GameEvents.RaisePhaseChanged(RunPhase.Dead);
            if (promptWasOpen) GameEvents.RaiseCashOutClosed(false);
            EndRage();
            GameEvents.RaiseRunEnded(summary);
        }

        /// <summary>Normal speed again, whatever slowed or stopped it.</summary>
        void RestoreTime()
        {
            if (timePunch != null) timePunch.Forget();
            Time.timeScale = 1f;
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

        /// <summary>A throw the scheduler planned: at the player, with the tell fairness asks for.</summary>
        void BeginPlanned(ThrowPlan plan)
        {
            ThrowState s = StartTell(plan.type, plan.region, plan.target, plan.tell);
            s.follows = true;
            s.role = plan.role;
            s.bearingOffset = plan.bearingOffset;
            s.distance01 = plan.distance01;
            s.reaim = reaimInterval;
            GameEvents.RaisePotionTell(s.t);
        }

        /// <summary>A throw somebody asked for by name (DebugThrow). It keeps its landing point from the tell on.</summary>
        void BeginThrow(PotionType type, Region region)
        {
            ThrowState s = StartTell(type, region, TargetPoint(region), WaveMath.TellDuration(wave));
            GameEvents.RaisePotionTell(s.t);
        }

        ThrowState StartTell(PotionType type, Region region, Vector3 target, float tell)
        {
            int w = Mathf.Max(1, wave);
            var t = new PotionThrow
            {
                id = ++nextThrowId,
                type = type,
                region = region,
                target = target,
                wave = w,
                intensity = WaveMath.Intensity(w),
                tellDuration = tell,
                flightDuration = WaveMath.FlightDuration,
            };
            t.colourHidden = ColourHidden(target);

            ThrowState s = freeStates.Count > 0 ? freeStates.Pop() : new ThrowState();
            s.t = t;
            s.stage = Stage.Tell;
            s.timer = t.tellDuration;
            s.projectile = null;
            s.finished = false;
            s.follows = false;
            s.flown = 0f;
            states.Add(s);
            activeThrows.Add(t);
            return s;
        }

        // ------------------------------------------------ what the planner looks at ------------------------------------------------

        void CollectRefuges()
        {
            List<Refuge> all = Refuge.All;
            if (situation.refuges.Length < all.Count) situation.refuges = new RefugeSpot[all.Count];
            int n = 0;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null) situation.refuges[n++] = new RefugeSpot(all[i].kind, all[i].standPoint);
            situation.refugeCount = n;
        }

        void BuildSituation()
        {
            IPlayer player = G.Player;
            WeatherModifiers mods = G.Weather.Mods;
            if (situation.refugeCount == 0 && Refuge.All.Count > 0) CollectRefuges();
            situation.player = player.Position;
            situation.velocity = player.Velocity;
            situation.yawDeg = player.YawDeg;
            situation.intensity = WaveMath.Intensity(wave);
            situation.coldFillMul = mods.coldFillMul;
            situation.floodRiseMul = mods.floodRiseSpeedMul;
            situation.combos = ComboRules.Enabled;
            situation.telling = false;
            int n = 0;
            for (int i = 0; i < states.Count && n < situation.threats.Length; i++)
            {
                ThrowState s = states[i];
                PotionThrow t = s.t;
                var threat = new PotionThreat { type = t.type, target = t.target };
                float duration = ThrowPlanner.Duration(t.type);
                switch (s.stage)
                {
                    case Stage.Tell:
                        situation.telling = true;
                        threat.landsIn = Mathf.Max(0f, s.timer) + t.flightDuration;
                        threat.endsIn = threat.landsIn + duration;
                        break;
                    case Stage.Flight:
                        threat.landsIn = Mathf.Max(0f, s.timer);
                        threat.endsIn = threat.landsIn + duration;
                        break;
                    default:
                        threat.landsIn = -s.flown;
                        threat.endsIn = t.disaster != null && t.disaster.Running && ReferenceEquals(t.disaster.Throw, t)
                            ? t.disaster.Remaining : Mathf.Max(0f, s.timer);
                        break;
                }
                situation.threats[n++] = threat;
            }
            situation.threatCount = n;
        }

        /// <summary>Until the bottle leaves the hand its landing point follows the player (and with it the region).</summary>
        void Reaim(ThrowState s)
        {
            if (!s.follows || !G.Player.Exists || !G.Player.IsAlive) return;
            situation.player = G.Player.Position;
            situation.velocity = G.Player.Velocity;
            situation.yawDeg = G.Player.YawDeg;
            Vector3 p = ThrowPlanner.LandingPoint(situation, s.role, s.bearingOffset, s.distance01);
            s.t.target = p;
            s.t.region = RegionMap.RegionAt(p);
        }

        /// <summary>Fog: the bottle's colour cannot be read when the player is too far from where it is held up.</summary>
        bool ColourHidden(Vector3 target)
        {
            float range = G.Weather.Mods.colourReadRange;
            if (range <= 0f || range > 100000f) return false;
            Vector3 heldAt = giant != null ? giant.RaisedBottlePoint(target) : DefaultBottle;
            return (G.Player.EyePosition - heldAt).sqrMagnitude > range * range;
        }

        /// <summary>
        /// Landing point of a debug throw: within playerTargetRadius of the player in their own region, elsewhere a
        /// random point of the wedge. Scheduled throws are aimed by ThrowPlanner.LandingPoint.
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
                        s.reaim -= dt;
                        if (s.follows && (s.reaim <= 0f || s.timer <= 0f))
                        {
                            s.reaim = reaimInterval;
                            Reaim(s);
                        }
                        if (s.timer <= 0f) Launch(s);
                        break;

                    case Stage.Flight:
                        s.timer -= dt;
                        // Normally the projectile calls back on impact; the timer covers an empty pool or a lost bottle.
                        if (s.projectile == null ? s.timer <= 0f : s.timer <= -0.5f) Land(s);
                        break;

                    case Stage.Active:
                        s.flown += dt;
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
                                int before = G.Progress.UnbankedCoins;
                                GameEvents.RaisePotionSurvived(t);
                                if (serial == runSerial) PayRageDouble(before);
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
            s.flown = 0f;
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
