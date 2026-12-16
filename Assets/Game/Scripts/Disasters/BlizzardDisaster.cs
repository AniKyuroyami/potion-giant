using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// White potion. Island-wide for 30 s: Hazards.BlizzardActive + ColdDps (the player runs its own cold meter),
    /// all water freezes into walkable ice and visibility drops to 25 m (through Hazards.VisibilityCap only - the
    /// whiteout is real fog, never an overlay). Get under a roof or stand by a fire.
    /// Visuals: a slab of snow streaks spawned upwind of the camera and blown across it by a wind that slowly turns
    /// (the flakes die on roofs and walls, so shelters stay clear), plus toon frost puffs skimming the ground.
    /// </summary>
    public class BlizzardDisaster : Disaster
    {
        public const float Visibility = 25f;
        public const float BaseColdDps = 10f;
        public const float FadeIn = 3f;             // seconds for the whiteout to close in
        public const float FadeOut = 3f;            // and to lift at the end

        public override PotionType Type { get { return PotionType.White; } }
        public override float Duration { get { return 30f; } }

        [Header("Snow (box emitter placed upwind of the camera, facing down the wind)")]
        public ParticleSystem snow;
        public float snowRate = 250f;               // x snowLifetime = live flakes (600)
        public float snowLifetime = 2.4f;
        public float windSpeed = 12.5f;
        public float fallSpeed = 3f;
        public float windTurnDegPerSec = 12f;

        [Header("Frost puffs skimming the ground (toon puffs)")]
        public ParticleSystem groundFrost;
        public float frostRate = 16f;

        /// <summary>Current blizzard wind in m/s (zero when not running).</summary>
        public Vector3 Wind { get; private set; }

        float windAngle;
        float rampFrom = 250f;
        float savedCap = float.MaxValue, lastCap;
        bool capOwned;
        float staleWatch;
        float snowRateNow = -1f, frostRateNow = -1f;
        float loopVolume = -1f, loopTimer;
        bool modulesReady;
        ParticleSystem.EmissionModule snowEmission, frostEmission;
        ParticleSystem.MainModule snowMain;

        // ------------------------------------------------ lifecycle ------------------------------------------------

        protected override void Awake()
        {
            base.Awake();
            CacheModules();
            if (snow != null) SetRate(ref snowEmission, ref snowRateNow, 0f);
            if (groundFrost != null) SetRate(ref frostEmission, ref frostRateNow, 0f);
            loopVolume = 0f;
        }

        void CacheModules()
        {
            if (modulesReady) return;
            modulesReady = true;
            if (snow != null)
            {
                snowEmission = snow.emission;
                snowMain = snow.main;
                snowMain.startLifetime = snowLifetime;
            }
            if (groundFrost != null) frostEmission = groundFrost.emission;
        }

        protected override void Update()
        {
            base.Update();
            if (Running || staleWatch <= 0f) return;
            // Another effect (steam) saved our 25 m cap while we were running and may hand it back after we are gone.
            staleWatch -= Time.deltaTime;
            if (Mathf.Abs(Hazards.VisibilityCap - Visibility) < 0.01f)
            {
                Hazards.VisibilityCap = float.MaxValue;
                staleWatch = 0f;
            }
        }

        void LateUpdate()
        {
            // Stays frozen for the whole blizzard, whatever the ambient weather wrote this frame.
            if (Running) Hazards.WaterFrozen = true;
        }

        protected override void OnBegin()
        {
            CacheModules();
            bool wasFrozen = Hazards.WaterFrozen;
            Hazards.BlizzardActive = true;
            Hazards.ColdDps = BaseColdDps * Intensity;
            Hazards.WaterFrozen = true;
            if (!wasFrozen) G.Audio.Play(Sfx.IceCrack, 0.7f);

            // The whiteout closes in from whatever the weather shows right now, so the fog never snaps.
            rampFrom = Mathf.Clamp(G.Weather.Mods.visibility, Visibility + 1f, 400f);
            savedCap = float.MaxValue;
            capOwned = false;
            staleWatch = 0f;
            ApplyCap(rampFrom);

            windAngle = Random.Range(0f, 360f);
            loopVolume = -1f;
            loopTimer = 0f;
            UpdateStorm(0f);
        }

        protected override void OnTick(float dt)
        {
            Hazards.BlizzardActive = true;
            Hazards.ColdDps = BaseColdDps * Intensity;
            Hazards.WaterFrozen = true;

            float k = Mathf.Min(Mathf.Clamp01(Elapsed / FadeIn), Mathf.Clamp01(Remaining / FadeOut));
            k = k * k * (3f - 2f * k);
            // Interpolated in log space: fog distance is perceived as a ratio, not a difference.
            ApplyCap(k >= 1f ? Visibility : rampFrom * Mathf.Pow(Visibility / rampFrom, k));

            UpdateStorm(dt);
            UpdateLoop(dt);
        }

        protected override void OnEnd()
        {
            Hazards.BlizzardActive = false;
            Hazards.ColdDps = 0f;
            Hazards.WaterFrozen = G.Weather.Mods.pondsFrozen;      // snow weather keeps the ponds frozen
            if (capOwned && Hazards.VisibilityCap == lastCap) Hazards.VisibilityCap = savedCap;
            else staleWatch = 15f;                                  // someone else holds the cap right now
            capOwned = false;
            Wind = Vector3.zero;
            StopVisuals(false);
        }

        protected override void OnRunReset()
        {
            staleWatch = 0f;
            Wind = Vector3.zero;
            StopVisuals(true);
        }

        // ------------------------------------------------ visibility ------------------------------------------------

        /// <summary>
        /// Lowers Hazards.VisibilityCap to want without trampling a lower cap set by another effect (fire + blizzard
        /// steam is 8 m). savedCap is what the cap was when we took it over and is what we give back at the end.
        /// </summary>
        void ApplyCap(float want)
        {
            float cur = Hazards.VisibilityCap;
            if (capOwned && cur == lastCap)
            {
                Hazards.VisibilityCap = want;       // still ours: follow the ramp (also back up at the end)
                lastCap = want;
                return;
            }
            if (cur > want)
            {
                savedCap = cur;                     // take it over
                Hazards.VisibilityCap = want;
                lastCap = want;
                capOwned = true;
                return;
            }
            if (cur == want)
            {
                lastCap = want;                     // handed back to exactly our value: ours again
                capOwned = true;
                return;
            }
            capOwned = false;                       // a lower cap from someone else: leave it alone
        }

        // ------------------------------------------------ snow, wind, frost ------------------------------------------------

        void UpdateStorm(float dt)
        {
            windAngle += (windTurnDegPerSec + 5f * Mathf.Sin(Elapsed * 0.37f)) * dt;
            float gust = windSpeed * (1f + 0.18f * Mathf.Sin(Elapsed * 0.9f) + 0.08f * Mathf.Sin(Elapsed * 2.3f));
            float a = windAngle * Mathf.Deg2Rad;
            Vector3 windDir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            Wind = windDir * gust;

            Vector3 velocity = Wind + Vector3.down * fallSpeed;
            float speed = Mathf.Max(0.1f, velocity.magnitude);
            Vector3 dir = velocity / speed;

            // Emission swells in and stops early enough for the air to clear as the blizzard ends.
            float emit = Mathf.Clamp01(Elapsed / 1.5f) * Mathf.Clamp01((Remaining - snowLifetime * 0.6f) / 2f);

            IPlayer player = G.Player;
            if (snow != null)
            {
                // The slab sits half a flake-lifetime upwind, so the stream is densest around the camera.
                Vector3 eye = player.EyePosition;
                snow.transform.SetPositionAndRotation(eye - dir * (speed * snowLifetime * 0.5f), Quaternion.LookRotation(dir, Vector3.up));
                snowMain.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.88f, speed * 1.12f);
                SetRate(ref snowEmission, ref snowRateNow, snowRate * emit);
            }
            if (groundFrost != null)
            {
                Vector3 feet = player.Position;
                float y = Mathf.Max(RegionMap.GroundHeight(feet.x, feet.z), Hazards.WaterLevel);
                if (player.IsGrounded && feet.y > y) y = feet.y;            // on a deck, a roof or a boardwalk
                groundFrost.transform.SetPositionAndRotation(
                    new Vector3(feet.x, y + 0.3f, feet.z) - windDir * 7f, Quaternion.LookRotation(windDir, Vector3.up));
                SetRate(ref frostEmission, ref frostRateNow, player.Sheltered ? 0f : frostRate * emit);
            }
        }

        static void SetRate(ref ParticleSystem.EmissionModule module, ref float current, float rate)
        {
            if (rate == current) return;
            if (rate > 0f && Mathf.Abs(rate - current) < 0.5f) return;
            current = rate;
            module.rateOverTime = rate;
        }

        void StopVisuals(bool clear)
        {
            CacheModules();
            if (snow != null)
            {
                SetRate(ref snowEmission, ref snowRateNow, 0f);
                if (clear) snow.Clear(true);
            }
            if (groundFrost != null)
            {
                SetRate(ref frostEmission, ref frostRateNow, 0f);
                if (clear) groundFrost.Clear(true);
            }
            SetLoop(0f);
        }

        // ------------------------------------------------ sound ------------------------------------------------

        /// <summary>Howling wind, muffled under a roof. Updated ten times a second.</summary>
        void UpdateLoop(float dt)
        {
            loopTimer -= dt;
            if (loopTimer > 0f) return;
            loopTimer = 0.1f;
            float env = Mathf.Min(Mathf.Clamp01(Elapsed / FadeIn), Mathf.Clamp01(Remaining / FadeOut));
            SetLoop(Mathf.Lerp(0.15f, 1f, env) * (G.Player.Sheltered ? 0.45f : 1f));
        }

        void SetLoop(float volume)
        {
            if (volume == loopVolume) return;
            if (volume > 0f && Mathf.Abs(volume - loopVolume) < 0.02f) return;
            loopVolume = volume;
            G.Audio.SetLoop(LoopSfx.Blizzard, volume);
        }
    }
}
