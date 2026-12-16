namespace PotionGiant
{
    /// <summary>
    /// Decides when the next potion of a wave is thrown and which one. Plain class without scene access: GameManager
    /// feeds it the situation every frame, ThrowPlannerTests run whole games through it.
    /// The order of preference comes from the run seed and the wave number (Daily Run: the same for everybody); which
    /// potion of that order is taken depends on what is fair where the player stands.
    /// </summary>
    public sealed class WaveScheduler
    {
        /// <summary>Seconds after the wave starts until the giant raises the first bottle.</summary>
        public const float FirstTellDelay = 0.6f;
        /// <summary>A potion that finds no fair moment for this long (while others are running) is dropped from the wave.</summary>
        public const float MaxWait = 9f;
        const float RetryInterval = 0.25f;

        readonly PotionType[] order = new PotionType[PotionCatalog.Count];
        readonly bool[] used = new bool[PotionCatalog.Count];
        int orderCount, planned, thrown, wave;
        float timer, waited;
        System.Random rng = new System.Random(1);

        public int Wave { get { return wave; } }
        /// <summary>Potions this wave still means to throw in total (a dropped one lowers it).</summary>
        public int Planned { get { return planned; } }
        public int Thrown { get { return thrown; } }
        public bool Done { get { return thrown >= planned; } }
        public bool WasUsed(PotionType type) { return used[(int)type]; }

        /// <summary>Starts a wave. unlocked and lastWave are indexed by (int)PotionType.</summary>
        public void Begin(int waveNumber, int runSeed, bool[] unlocked, bool[] lastWave)
        {
            wave = waveNumber;
            rng = new System.Random(WaveMath.WaveSeed(runSeed, waveNumber));
            orderCount = WaveMath.PickPotions(rng, unlocked, lastWave, PotionCatalog.Count, order);
            planned = WaveMath.PotionsInWave(waveNumber);
            thrown = 0;
            waited = 0f;
            timer = FirstTellDelay;
            for (int i = 0; i < used.Length; i++) used[i] = false;
        }

        /// <summary>Advances the clock. True when a potion is thrown now: plan then says which, where and how long the tell is.</summary>
        public bool Tick(float dt, ThrowSituation s, out ThrowPlan plan)
        {
            plan = default(ThrowPlan);
            if (Done) return false;
            timer -= dt;
            if (timer > 0f) return false;
            if (s.telling) return false;                                            // one throwing arm
            // Nothing left to survive: no reason to keep anybody waiting. Otherwise respect the overlap limit.
            if (s.threatCount >= WaveMath.PotionsAtOnce(wave)) { Wait(dt, s); return false; }

            ThrowRole role = PickRole(s);
            float bearing = (float)(rng.NextDouble() * 80.0 - 40.0);
            float distance01 = (float)rng.NextDouble();
            if (!ThrowPlanner.Choose(order, orderCount, used, role, bearing, distance01, WaveMath.TellDuration(wave), s, out plan))
            {
                Wait(dt, s);
                return false;
            }
            used[(int)plan.type] = true;
            thrown++;
            waited = 0f;
            timer = WaveMath.PotionGap(wave);
            return true;
        }

        /// <summary>Brings the next throw forward (everything is quiet although potions are left).</summary>
        public void Hurry(float seconds) { if (timer > seconds) timer = seconds; }

        void Wait(float dt, ThrowSituation s)
        {
            timer = RetryInterval;
            waited += RetryInterval + dt;
            if (waited < MaxWait || thrown == 0 || s.threatCount == 0) return;
            planned--;
            waited = 0f;
        }

        /// <summary>The first potion is for the player himself; later ones also cut him off or wait for him next door.</summary>
        ThrowRole PickRole(ThrowSituation s)
        {
            if (thrown == 0) return ThrowRole.AtPlayer;
            double k = rng.NextDouble();
            bool running = s.velocity.x * s.velocity.x + s.velocity.z * s.velocity.z > 9f;
            if (running) return k < 0.45 ? ThrowRole.AtPlayer : k < 0.75 ? ThrowRole.Ahead : k < 0.9 ? ThrowRole.CutOff : ThrowRole.Neighbour;
            return k < 0.7 ? ThrowRole.AtPlayer : k < 0.85 ? ThrowRole.CutOff : ThrowRole.Neighbour;
        }
    }
}
