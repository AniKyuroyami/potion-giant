using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Blue potion: flood, island-wide. Hazards.WaterLevel rises from sea level to 12 m over 20 s (faster in rain and
    /// during a quake), holds until 30 s and drains over the last 10 s. The water surface, the ice and the drowning
    /// are other systems reading Hazards; this adds the rules (acid water, the level itself) and the drama:
    /// a foam wave from the impact, splashes on the waterline around the player, the rumble and the warning.
    /// </summary>
    public class FloodDisaster : Disaster
    {
        public const float FloodDuration = 40f;
        public const float RiseSeconds = 20f;          // at rise speed x1
        public const float DrainStart = 30f;
        public const float DrainSeconds = 10f;
        public const float AcidWaterDps = 6f;          // x intensity, while acid fog is also active
        public const float ToastDepth = 1f;            // "climb!" once the water is this far over the player's feet

        const float SlowTick = 0.2f;
        const float ShakeInterval = 0.45f;
        const float ShoreRadiusMin = 2.5f;
        const float ShoreRadiusMax = 24f;
        const float PitGuardSqr = (RegionMap.PitRadius + 1f) * (RegionMap.PitRadius + 1f);

        [Header("Assigned by the scene builder (DisastersAPart)")]
        [Tooltip("Ring of foam puffs that races outwards from the impact.")]
        public ParticleSystem waveFront;
        [Tooltip("Fountain of foam where the potion smashes.")]
        public ParticleSystem impactSplash;
        [Tooltip("Foam puffs, emitted by script on the waterline around the player.")]
        public ParticleSystem shoreFoam;
        [Tooltip("Small droplets thrown up with the foam.")]
        public ParticleSystem shoreDroplets;

        public override PotionType Type { get { return PotionType.Blue; } }
        public override float Duration { get { return FloodDuration; } }

        /// <summary>0 at sea level, 1 once the flood has reached its top.</summary>
        public float Rise01 { get { return rise01; } }
        public bool Rising { get { return Running && rise01 < 1f && Elapsed < DrainStart; } }
        public bool Draining { get { return Running && Elapsed >= DrainStart; } }

        float rise01, drainFrom, lastLevel;
        float slowTimer, shakeTimer, foamBudget, toastCooldown;
        float riseRate;                 // metres per second, smoothed
        float loopVolume;
        bool toastArmed, ownsHazards;
        bool hasWave, hasSplash, hasFoam, hasDroplets;
        ParticleSystem.EmitParams foamParams, dropParams;

        /// <summary>Smooth ease in and out (0..1 -> 0..1).</summary>
        public static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Water level of an undisturbed flood at a time after landing, with a constant rise speed multiplier.
        /// The running disaster integrates the same curve step by step because the multiplier can change.
        /// </summary>
        public static float LevelAt(float elapsed, float riseSpeedMul = 1f)
        {
            if (elapsed <= 0f || elapsed >= FloodDuration) return RegionMap.SeaLevel;
            if (riseSpeedMul < 0.05f) riseSpeedMul = 1f;
            float peak = Mathf.Lerp(RegionMap.SeaLevel, RegionMap.FloodTop, Ease(Mathf.Min(elapsed, DrainStart) * riseSpeedMul / RiseSeconds));
            if (elapsed < DrainStart) return peak;
            return Mathf.Lerp(peak, RegionMap.SeaLevel, Ease((elapsed - DrainStart) / DrainSeconds));
        }

        protected override void Awake()
        {
            base.Awake();
            hasWave = waveFront != null;
            hasSplash = impactSplash != null;
            hasFoam = shoreFoam != null;
            hasDroplets = shoreDroplets != null;
            foamParams = new ParticleSystem.EmitParams();
            dropParams = new ParticleSystem.EmitParams();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (ownsHazards) ReleaseHazards();
            SetLoop(0f);
        }

        // ------------------------------------------------ the disaster ------------------------------------------------

        protected override void OnBegin()
        {
            rise01 = 0f;
            drainFrom = RegionMap.SeaLevel;
            lastLevel = RegionMap.SeaLevel;
            riseRate = 0f;
            slowTimer = SlowTick;       // run the slow tick on the first frame
            shakeTimer = 0f;
            foamBudget = 0f;
            toastArmed = true;
            toastCooldown = 0f;

            ownsHazards = true;
            Hazards.FloodActive = true;
            Hazards.WaterLevel = RegionMap.SeaLevel;
            Hazards.WaterContactDps = 0f;

            Vector3 impact = Impact;
            if (hasWave)
            {
                waveFront.transform.position = new Vector3(impact.x, impact.y + 0.7f, impact.z);
                waveFront.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                waveFront.Play(true);
            }
            if (hasSplash)
            {
                impactSplash.transform.position = new Vector3(impact.x, impact.y + 0.3f, impact.z);
                impactSplash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                impactSplash.Play(true);
            }
            G.Audio.Play(Sfx.Splash, 1f);

            IPlayer player = G.Player;
            Vector3 p = player.Position;
            float dx = p.x - impact.x, dz = p.z - impact.z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            if (dist < 70f) player.Shake(Mathf.Lerp(1.4f, 0.4f, dist / 70f), 0.7f);
        }

        protected override void OnTick(float dt)
        {
            float level;
            if (Elapsed < DrainStart)
            {
                if (rise01 < 1f)
                {
                    float mul = G.Weather.Mods.floodRiseSpeedMul;
                    if (mul < 0.05f) mul = 1f;
                    if (ComboRules.QuakeFlood) mul *= 2f;
                    rise01 = Mathf.Min(1f, rise01 + dt * mul / RiseSeconds);
                }
                level = Mathf.Lerp(RegionMap.SeaLevel, RegionMap.FloodTop, Ease(rise01));
                drainFrom = level;
            }
            else
            {
                level = Mathf.Lerp(drainFrom, RegionMap.SeaLevel, Ease((Elapsed - DrainStart) / DrainSeconds));
            }
            Hazards.WaterLevel = level;
            Hazards.FloodActive = true;

            float rate = (level - lastLevel) / dt;
            lastLevel = level;
            riseRate = Mathf.Lerp(riseRate, rate, Mathf.Clamp01(dt * 6f));

            // A gentle rumble while the water climbs, stronger the faster it comes.
            if (riseRate > 0.05f)
            {
                shakeTimer -= dt;
                if (shakeTimer <= 0f)
                {
                    shakeTimer = ShakeInterval;
                    G.Player.Shake(0.12f + 0.3f * Mathf.Clamp01(riseRate / 1.2f), ShakeInterval + 0.15f);
                }
            }

            slowTimer += dt;
            if (slowTimer >= SlowTick)
            {
                slowTimer = 0f;
                SlowUpdate();
            }
            if (toastCooldown > 0f) toastCooldown -= dt;

            EmitShore(dt, Mathf.Abs(riseRate) > 0.08f);
        }

        protected override void OnEnd()
        {
            ReleaseHazards();
            SetLoop(0f);
            if (hasWave) waveFront.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        protected override void OnRunReset()
        {
            ReleaseHazards();
            SetLoop(0f);
            rise01 = 0f;
            riseRate = 0f;
            if (hasWave) waveFront.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (hasSplash) impactSplash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (hasFoam) shoreFoam.Clear(true);
            if (hasDroplets) shoreDroplets.Clear(true);
        }

        /// <summary>Always leaves the sea exactly at sea level.</summary>
        void ReleaseHazards()
        {
            ownsHazards = false;
            Hazards.WaterLevel = RegionMap.SeaLevel;
            Hazards.FloodActive = false;
            Hazards.WaterContactDps = 0f;
        }

        /// <summary>Five times a second: the acid combo, the loop volume and the warning toast.</summary>
        void SlowUpdate()
        {
            Hazards.WaterContactDps = ComboRules.AcidFlood ? AcidWaterDps * Intensity : 0f;

            IPlayer player = G.Player;
            float feet = player.Position.y;
            float gap = feet - Hazards.WaterLevel;          // metres of dry air between the water and the player's feet

            // Louder the closer the water is to the player's feet; never silent while the island is flooding.
            float volume = Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(1f - gap / 10f));
            if (Elapsed >= DrainStart) volume *= Mathf.Lerp(1f, 0.3f, (Elapsed - DrainStart) / DrainSeconds);
            SetLoop(volume);

            if (Elapsed < DrainStart && player.Exists && player.IsAlive)
            {
                if (toastArmed && toastCooldown <= 0f && gap < -ToastDepth)
                {
                    toastArmed = false;
                    toastCooldown = 8f;
                    GameEvents.RaiseToast("Water rising - climb!");
                    G.Audio.Play(Sfx.Warning, 0.7f);
                }
                else if (!toastArmed && gap > 1.5f) toastArmed = true;      // got clear: warn again if it catches up
            }
        }

        void SetLoop(float volume)
        {
            if (volume > 0f && loopVolume > 0f && Mathf.Abs(volume - loopVolume) < 0.04f) return;
            if (volume <= 0f && loopVolume <= 0f) return;
            loopVolume = volume;
            G.Audio.SetLoop(LoopSfx.Flood, volume);
        }

        /// <summary>
        /// Foam and droplets where the water meets the land near the player: the advancing shoreline is what tells
        /// the player how fast it is coming. Positions are sampled from the baked height field, no raycasts.
        /// </summary>
        void EmitShore(float dt, bool moving)
        {
            if (!hasFoam || Hazards.WaterFrozen) return;
            foamBudget += (moving ? 26f : 9f) * dt;
            int n = (int)foamBudget;
            if (n <= 0) return;
            foamBudget -= n;
            if (n > 6) n = 6;

            float level = Hazards.WaterLevel;
            Vector3 centre = G.Player.Position;
            if (!shoreFoam.isPlaying) shoreFoam.Play(false);
            if (hasDroplets && !shoreDroplets.isPlaying) shoreDroplets.Play(false);

            for (int i = 0; i < n; i++)
            {
                bool found = false, haveOpen = false;
                float px = 0f, pz = 0f, ox = 0f, oz = 0f;
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    float a = Random.value * 6.2832f;
                    float r = Mathf.Lerp(ShoreRadiusMin, ShoreRadiusMax, Mathf.Sqrt(Random.value));
                    float x = centre.x + Mathf.Cos(a) * r, z = centre.z + Mathf.Sin(a) * r;
                    // The pit holds the potion pool, not sea water, until the flood tops the ring road.
                    if (level < RegionMap.RoadHeight && x * x + z * z < PitGuardSqr) continue;
                    float depth = level - RegionMap.GroundHeight(x, z);
                    if (depth <= 0.03f) continue;                            // dry land
                    if (depth < 1.3f) { px = x; pz = z; found = true; break; }    // shallows: the waterline
                    if (!haveOpen) { ox = x; oz = z; haveOpen = true; }
                }
                if (!found)
                {
                    if (!haveOpen || Random.value > 0.3f) continue;          // a few whitecaps on open water
                    px = ox;
                    pz = oz;
                }

                foamParams.position = new Vector3(px, level + 0.08f, pz);
                foamParams.velocity = new Vector3(Random.Range(-0.3f, 0.3f), 0.35f, Random.Range(-0.3f, 0.3f));
                foamParams.startSize = Random.Range(0.9f, 1.9f);
                foamParams.startLifetime = Random.Range(0.7f, 1.2f);
                foamParams.rotation = Random.Range(0f, 360f);
                shoreFoam.Emit(foamParams, 1);

                if (!hasDroplets) continue;
                for (int d = 0; d < 2; d++)
                {
                    dropParams.position = new Vector3(px + Random.Range(-0.4f, 0.4f), level + 0.1f, pz + Random.Range(-0.4f, 0.4f));
                    dropParams.velocity = new Vector3(Random.Range(-1.2f, 1.2f), Random.Range(2.4f, 4.6f), Random.Range(-1.2f, 1.2f));
                    dropParams.startSize = Random.Range(0.08f, 0.2f);
                    dropParams.startLifetime = Random.Range(0.4f, 0.75f);
                    shoreDroplets.Emit(dropParams, 1);
                }
            }
        }
    }
}
