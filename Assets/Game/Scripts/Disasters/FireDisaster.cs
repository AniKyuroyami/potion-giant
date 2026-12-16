using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Red potion: fire. Ignites everything burnable around the impact, then spreads from object to object every
    /// two seconds while the disaster runs. Never across water, never onto the ring road.
    /// This object also owns what every fire in the game needs, whoever lit it (the potion, a meteor): the pooled
    /// flame emitters, the burn damage to the player, the fire loop and the steam of the fire + blizzard combo.
    /// That part keeps ticking while the disaster itself is not running.
    /// </summary>
    public class FireDisaster : Disaster
    {
        public const float FireDuration = 30f;
        public const float IgniteRadius = 12f;         // everything burnable this close to the impact catches fire
        public const float FallbackRadius = 30f;       // nothing that close: the nearest burnable within this range
        public const float SpreadRadius = 8f;
        public const float SpreadInterval = 2f;        // x weather fireSpreadIntervalMul
        public const int SpreadPerSource = 2;          // new ignitions per burning object per tick, x intensity
        public const float DamagePerSecond = 15f;      // x intensity
        public const float DamageReach = 3f;           // metres from the flames
        public const float PatchRadius = 8f;           // ground fire where nothing burnable is around
        public const float PatchSeconds = 12f;
        public const float EmberPatchRadius = 3.5f;    // small fire left at the impact when something did catch
        public const float EmberPatchSeconds = 5f;
        public const float BurnOutSeconds = 2f;        // when the disaster ends everything still alight burns out
        public const float SteamVisibility = 8f;
        public const float SteamSeconds = 10f;

        const int MaxSpreadPerSource = 6;
        const float QuarterTick = 0.25f;
        const float AudioRange = 60f;
        const float ComboGrace = 1f;                   // let the fire show for a moment before the blizzard kills it

        [Header("Assigned by the scene builder (DisastersAPart)")]
        [Tooltip("Pooled flame emitters, children of FlamePool. Handed nearest-first to burning objects.")]
        public FlameEmitter[] flamePool = new FlameEmitter[0];
        [Tooltip("Flames of the ground fire patch at the impact point.")]
        public FlameEmitter groundFire;
        [Tooltip("One-shot burst of flame puffs where the potion smashes.")]
        public ParticleSystem impactBurst;
        [Tooltip("Toon steam puffs, emitted by script where fires are put out.")]
        public ParticleSystem steam;

        public override PotionType Type { get { return PotionType.Red; } }
        public override float Duration { get { return FireDuration; } }

        /// <summary>Number of map objects on fire right now.</summary>
        public static int BurningCount { get { return Burnable.Burning.Count; } }
        /// <summary>True while the ground fire patch at the impact burns.</summary>
        public bool PatchActive { get { return patchActive; } }
        /// <summary>True during the 10 s of steam after fire meets blizzard.</summary>
        public bool SteamActive { get { return steamTimer > 0f; } }

        FlameEmitter[] pool = new FlameEmitter[0];
        Burnable[] top = new Burnable[1];
        int topCount;
        int stamp;
        bool hasGroundFire, hasBurst, hasSteam;

        readonly List<Burnable> spreadScratch = new List<Burnable>(256);
        readonly Burnable[] cand = new Burnable[MaxSpreadPerSource];
        readonly float[] candDist = new float[MaxSpreadPerSource];

        readonly FireSource patchSource = new FireSource();
        bool patchActive;
        Vector3 patchPos;
        float patchRadius, patchTimer;

        float spreadTimer, quarterTimer;
        float steamTimer;
        bool burningOut;
        bool steamOwned;
        float lastSteamSfx = -10f;
        bool massExtinguish;
        float fireLoopVolume;
        ParticleSystem.EmitParams steamParams;

        // ------------------------------------------------ static API ------------------------------------------------

        /// <summary>
        /// Sets every Fresh burnable within radius of pos alight, whether or not the fire disaster is running
        /// (meteor impacts call this). The objects burn out by themselves.
        /// </summary>
        public static void IgniteAround(Vector3 pos, float radius)
        {
            List<Burnable> all = Burnable.All;
            for (int i = 0; i < all.Count; i++)
            {
                Burnable b = all[i];
                if (!b.IsFresh) continue;
                if (b.FlatDistanceTo(pos) - b.SpreadPad > radius) continue;
                b.Ignite();
            }
        }

        // ------------------------------------------------ lifecycle ------------------------------------------------

        protected override void Awake()
        {
            base.Awake();
            int n = 0;
            if (flamePool != null)
                for (int i = 0; i < flamePool.Length; i++) if (flamePool[i] != null) n++;
            pool = new FlameEmitter[n];
            n = 0;
            if (flamePool != null)
                for (int i = 0; i < flamePool.Length; i++) if (flamePool[i] != null) pool[n++] = flamePool[i];
            top = new Burnable[Mathf.Max(1, pool.Length)];
            hasGroundFire = groundFire != null;
            hasBurst = impactBurst != null;
            hasSteam = steam != null;
            patchSource.harmful = true;
            steamParams = new ParticleSystem.EmitParams();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            Burnable.Extinguished -= HandleExtinguished;
            Burnable.Extinguished += HandleExtinguished;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            Burnable.Extinguished -= HandleExtinguished;
            if (patchActive) { patchActive = false; FireSources.Remove(patchSource); }
            EndSteamVisibility();
            SetFireLoop(0f);
        }

        protected override void Update()
        {
            base.Update();
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            TickAmbient(dt);
        }

        // ------------------------------------------------ the disaster ------------------------------------------------

        protected override void OnBegin()
        {
            spreadTimer = 0f;
            Vector3 impact = Impact;
            int lit = 0;
            Burnable nearest = null;
            float nearestDist = float.MaxValue;
            List<Burnable> all = Burnable.All;
            for (int i = 0; i < all.Count; i++)
            {
                Burnable b = all[i];
                if (!b.IsFresh) continue;
                float d = b.FlatDistanceTo(impact) - b.SpreadPad;
                if (d <= IgniteRadius)
                {
                    if (b.Ignite()) lit++;
                }
                else if (d <= FallbackRadius && d < nearestDist && b.CanIgnite)
                {
                    nearestDist = d;
                    nearest = b;
                }
            }
            if (lit == 0 && nearest != null && nearest.Ignite()) lit++;

            bool underWater = Hazards.WaterLevel > impact.y + 0.15f;
            if (underWater)
            {
                // The potion fell into water: a hiss of steam and no ground fire.
                EmitSteam(new Vector3(impact.x, Hazards.WaterLevel + 0.5f, impact.z), 10, 3f);
                PlaySteamSfx(impact, 0.8f);
            }
            else
            {
                if (hasBurst)
                {
                    impactBurst.transform.position = new Vector3(impact.x, impact.y + 0.4f, impact.z);
                    impactBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    impactBurst.Play(true);
                }
                // Nothing burnable around: the ground itself burns. Otherwise a small fire marks the impact.
                float mul = G.Weather.Mods.fireBurnTimeMul;
                if (mul < 0.05f) mul = 1f;
                float radius = lit == 0 ? PatchRadius : EmberPatchRadius;
                float seconds = lit == 0 ? PatchSeconds * mul : EmberPatchSeconds;
                radius = Mathf.Min(radius, RegionMap.Radius(impact) - RegionMap.RoadOuter);     // never across the ring road
                radius = SafePatchRadius(impact, radius);
                if (radius >= 1.5f && RegionMap.Radius(impact) >= RegionMap.RoadOuter) StartPatch(impact, radius, seconds);
            }
            quarterTimer = QuarterTick;     // hand out flame emitters on the next frame
        }

        protected override void OnTick(float dt)
        {
            if (Elapsed >= ComboGrace && ComboRules.FireBlizzard)
            {
                TriggerSteam();
                End();
                return;
            }
            if (Remaining <= BurnOutSeconds)
            {
                // The last seconds: everything goes out, so nothing hurts any more once the fire is declared over.
                if (!burningOut) { burningOut = true; BurnOut(Mathf.Max(0.1f, Remaining)); }
                return;
            }
            float mul = G.Weather.Mods.fireSpreadIntervalMul;
            if (mul < 0.05f) mul = 1f;
            spreadTimer += dt;
            if (spreadTimer >= SpreadInterval * mul)
            {
                spreadTimer = 0f;
                Spread();
            }
        }

        protected override void OnEnd()
        {
            // Cut short: whatever is still alight burns out quickly and stays charred.
            BurnOut(BurnOutSeconds);
            burningOut = false;
        }

        void BurnOut(float seconds)
        {
            List<Burnable> burning = Burnable.Burning;
            for (int i = 0; i < burning.Count; i++) burning[i].BurnOutWithin(seconds);
            if (patchActive && patchTimer > seconds) patchTimer = seconds;
        }

        protected override void OnRunReset()
        {
            // Burnables reset themselves on RunReset; here only the effects owned by this object.
            if (patchActive) { patchActive = false; FireSources.Remove(patchSource); }
            for (int i = 0; i < pool.Length; i++) pool[i].Kill();
            if (hasGroundFire) groundFire.Kill();
            if (hasBurst) impactBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (hasSteam) steam.Clear(true);
            EndSteamVisibility();
            SetFireLoop(0f);
            spreadTimer = 0f;
            quarterTimer = 0f;
            topCount = 0;
            massExtinguish = false;
        }

        /// <summary>Each burning object lights the nearest Fresh burnables within reach.</summary>
        void Spread()
        {
            List<Burnable> burning = Burnable.Burning;
            if (burning.Count == 0) return;
            spreadScratch.Clear();
            for (int i = 0; i < burning.Count; i++) spreadScratch.Add(burning[i]);   // igniting changes the live list
            int maxNew = Mathf.Clamp(Mathf.RoundToInt(SpreadPerSource * Intensity), 1, MaxSpreadPerSource);
            List<Burnable> all = Burnable.All;
            for (int s = 0; s < spreadScratch.Count; s++)
            {
                Burnable src = spreadScratch[s];
                if (!src.IsBurning) continue;
                float srcPad = src.SpreadPad;
                int found = 0;
                for (int i = 0; i < all.Count; i++)
                {
                    Burnable t = all[i];
                    if (!t.IsFresh) continue;
                    if (t.IslandRadius < RegionMap.RoadOuter) continue;       // never onto the ring road or into the pit
                    float d = src.FlatDistanceTo(t) - srcPad - t.SpreadPad;
                    if (d > SpreadRadius) continue;
                    if (!t.CanIgnite) continue;                               // under water: fire does not cross it
                    if (found == maxNew && d >= candDist[found - 1]) continue;
                    int k = found < maxNew ? found++ : maxNew - 1;
                    while (k > 0 && candDist[k - 1] > d) { cand[k] = cand[k - 1]; candDist[k] = candDist[k - 1]; k--; }
                    cand[k] = t;
                    candDist[k] = d;
                }
                for (int k = 0; k < found; k++) { cand[k].Ignite(); cand[k] = null; }
            }
            spreadScratch.Clear();
        }

        // ------------------------------------------------ always on ------------------------------------------------

        void TickAmbient(float dt)
        {
            if (steamTimer > 0f)
            {
                steamTimer -= dt;
                if (steamTimer > 0f)
                {
                    // Keep the cap down even if another system rewrites it.
                    if (Hazards.VisibilityCap > SteamVisibility) Hazards.VisibilityCap = SteamVisibility;
                }
                else EndSteamVisibility();
            }

            if (patchActive)
            {
                patchTimer -= dt;
                if (patchTimer <= 0f) StopPatch();
            }

            for (int i = 0; i < pool.Length; i++)
                if (pool[i].Lingering) pool[i].Tick(dt);
            if (hasGroundFire && groundFire.Lingering) groundFire.Tick(dt);

            quarterTimer += dt;
            if (quarterTimer < QuarterTick) return;
            quarterTimer = 0f;

            if (patchActive && Hazards.WaterLevel > patchPos.y + 0.2f)
            {
                // The flood reached the ground fire.
                EmitSteam(new Vector3(patchPos.x, Hazards.WaterLevel + 0.4f, patchPos.z), 8, patchRadius * 0.6f);
                PlaySteamSfx(patchPos, 0.7f);
                StopPatch();
            }
            AssignEmitters();
            BurnPlayerAndMixLoop();
        }

        /// <summary>
        /// Gives the pooled emitters to the burning objects that matter most to the camera: nearest first, objects
        /// behind the player count as three times as far. The rest glow instead (see Burnable).
        /// </summary>
        void AssignEmitters()
        {
            int poolSize = pool.Length;
            if (poolSize == 0) return;
            for (int i = 0; i < poolSize; i++)
            {
                FlameEmitter e = pool[i];
                if (e.Emitting && (e.Target == null || !e.Target.IsBurning)) e.Release();
            }
            List<Burnable> burning = Burnable.Burning;
            int n = burning.Count;
            if (n == 0) { topCount = 0; return; }

            IPlayer player = G.Player;
            Vector3 eye = player.EyePosition;
            Vector3 fwd = player.Forward;
            topCount = 0;
            for (int i = 0; i < n; i++)
            {
                Burnable b = burning[i];
                Vector3 c = b.FlameCentre;
                float dx = c.x - eye.x, dz = c.z - eye.z;
                float key = dx * dx + dz * dz;
                if (key > 144f && dx * fwd.x + dz * fwd.z < 0f) key *= 9f;     // behind the camera
                if (b.HasEmitter) key *= 0.6f;                                 // hysteresis: keep what is already lit
                b.sortKey = key;
                if (topCount == poolSize && key >= top[poolSize - 1].sortKey) continue;
                int k = topCount < poolSize ? topCount++ : poolSize - 1;
                while (k > 0 && top[k - 1].sortKey > key) { top[k] = top[k - 1]; k--; }
                top[k] = b;
            }
            stamp++;
            for (int i = 0; i < topCount; i++) top[i].selectStamp = stamp;
            for (int i = 0; i < poolSize; i++)
            {
                FlameEmitter e = pool[i];
                if (e.Emitting && e.Target.selectStamp != stamp) e.Release();
            }
            int free = 0;
            for (int i = 0; i < topCount; i++)
            {
                Burnable b = top[i];
                top[i] = null;
                if (b.HasEmitter) continue;
                while (free < poolSize && pool[free].Emitting) free++;
                if (free >= poolSize) continue;
                Vector3 centre, size;
                Quaternion rotation;
                b.GetFlameVolume(out centre, out rotation, out size);
                pool[free].Attach(b, centre, rotation, size);
            }
            topCount = 0;
        }

        /// <summary>15 HP/s x intensity within 3 m of any harmful flames, four times a second; also the fire loop volume.</summary>
        void BurnPlayerAndMixLoop()
        {
            List<FireSource> sources = FireSources.Active;
            int count = sources.Count;
            if (count == 0) { SetFireLoop(0f); return; }

            IPlayer player = G.Player;
            Vector3 feet = player.Position;
            float nearestEdge = float.MaxValue;
            Vector3 nearestPos = feet;
            float heard = 0f;
            bool any = false;
            for (int i = 0; i < count; i++)
            {
                FireSource s = sources[i];
                if (!s.harmful) continue;
                any = true;
                float dx = s.position.x - feet.x, dz = s.position.z - feet.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < AudioRange) heard += 1f - d / AudioRange;
                float dy = s.position.y - feet.y;
                if (dy < -8f || dy > 7f) continue;          // fire far below (on a tower deck) or far above
                float edge = d - s.radius;
                if (edge < nearestEdge) { nearestEdge = edge; nearestPos = s.position; }
            }
            SetFireLoop(any ? Mathf.Clamp01(0.12f + heard * 0.25f) : 0f);

            if (nearestEdge > DamageReach) return;
            if (!G.Flow.RunActive || !player.Exists || !player.IsAlive || player.HeadUnderwater) return;
            float intensity = Running ? Intensity : G.Flow.Intensity;
            if (intensity < 1f) intensity = 1f;
            player.Damage(new DamageInfo(DamagePerSecond * intensity * QuarterTick, DamageKind.Fire, nearestPos));
        }

        void SetFireLoop(float volume)
        {
            if (volume > 0f && fireLoopVolume > 0f && Mathf.Abs(volume - fireLoopVolume) < 0.04f) return;
            if (volume <= 0f && fireLoopVolume <= 0f) return;
            fireLoopVolume = volume;
            G.Audio.SetLoop(LoopSfx.Fire, volume);
        }

        // ------------------------------------------------ ground fire ------------------------------------------------

        /// <summary>A stone circle is the fire refuge: the ground fire must never reach someone standing in one.</summary>
        static float SafePatchRadius(Vector3 pos, float radius)
        {
            List<Refuge> refuges = Refuge.All;
            for (int i = 0; i < refuges.Count; i++)
            {
                Refuge r = refuges[i];
                if (r.kind != RefugeKind.Clearing) continue;
                // Measured from the middle of the circle: the safe zone reaches 10.5 m out on the side of the stand point.
                Vector3 c = r.transform.position;
                float dx = c.x - pos.x, dz = c.z - pos.z;
                float allowed = Mathf.Sqrt(dx * dx + dz * dz) - (DamageReach + 10.5f);
                if (allowed < radius) radius = allowed;
            }
            return radius;
        }

        void StartPatch(Vector3 pos, float radius, float seconds)
        {
            patchActive = true;
            patchPos = pos;
            patchRadius = radius;
            patchTimer = seconds;
            patchSource.position = new Vector3(pos.x, pos.y + 0.5f, pos.z);
            patchSource.radius = radius;
            patchSource.harmful = true;
            FireSources.Add(patchSource);
            if (hasGroundFire)
                groundFire.Attach(null, new Vector3(pos.x, pos.y + 0.35f, pos.z), Quaternion.identity,
                    new Vector3(radius * 1.8f, 0.6f, radius * 1.8f));
            G.Audio.PlayAt(Sfx.Ignite, pos, 1f);
        }

        void StopPatch()
        {
            if (!patchActive) return;
            patchActive = false;
            FireSources.Remove(patchSource);
            if (hasGroundFire) groundFire.Release();
        }

        // ------------------------------------------------ steam ------------------------------------------------

        /// <summary>Fire + blizzard: everything goes out in a cloud of steam, visibility 8 m for 10 s.</summary>
        void TriggerSteam()
        {
            IPlayer player = G.Player;
            Vector3 around = player.Position;
            // The puffs around the player first, so the particle cap cannot starve them.
            for (int i = 0; i < 14; i++)
            {
                float a = Random.value * 6.2832f;
                float r = Random.Range(4f, 11f);
                EmitSteam(new Vector3(around.x + Mathf.Cos(a) * r, around.y + 1.2f, around.z + Mathf.Sin(a) * r), 1, 0.5f);
            }
            massExtinguish = true;
            List<Burnable> burning = Burnable.Burning;
            for (int i = burning.Count - 1; i >= 0; i--)
            {
                if (i < burning.Count) burning[i].Extinguish();
            }
            massExtinguish = false;
            if (patchActive)
            {
                EmitSteam(new Vector3(patchPos.x, patchPos.y + 1f, patchPos.z), 8, patchRadius * 0.6f);
                StopPatch();
            }
            steamTimer = SteamSeconds;
            steamOwned = true;
            if (Hazards.VisibilityCap > SteamVisibility) Hazards.VisibilityCap = SteamVisibility;
            G.Audio.Play(Sfx.Steam, 1f);
            GameEvents.RaiseToast("Steam! The blizzard put the fire out");
        }

        /// <summary>Lifts the steam's visibility cap. A blizzard that is still going sets its own again on its next tick.</summary>
        void EndSteamVisibility()
        {
            steamTimer = 0f;
            if (!steamOwned) return;
            steamOwned = false;
            if (Hazards.VisibilityCap <= SteamVisibility + 0.01f) Hazards.VisibilityCap = float.MaxValue;
        }

        void HandleExtinguished(Burnable b)
        {
            Vector3 c = b.FlameCentre;
            Vector3 eye = G.Player.EyePosition;
            float dx = c.x - eye.x, dz = c.z - eye.z;
            if (dx * dx + dz * dz > 80f * 80f) return;       // too far to see: save the particles
            EmitSteam(c, massExtinguish ? 3 : 5, b.FlameRadius);
            if (!massExtinguish) PlaySteamSfx(c, 0.6f);
        }

        void PlaySteamSfx(Vector3 pos, float volume)
        {
            float now = Time.time;
            if (now - lastSteamSfx < 0.5f && now >= lastSteamSfx) return;
            lastSteamSfx = now;
            G.Audio.PlayAt(Sfx.Steam, pos, volume);
        }

        void EmitSteam(Vector3 centre, int count, float spread)
        {
            if (!hasSteam) return;
            if (!steam.isPlaying) steam.Play(false);
            for (int i = 0; i < count; i++)
            {
                Vector2 r = Random.insideUnitCircle * spread;
                steamParams.position = new Vector3(centre.x + r.x, centre.y + Random.Range(-0.4f, 1.4f), centre.z + r.y);
                steamParams.startSize = Random.Range(1.6f, 3.2f);
                steamParams.startLifetime = Random.Range(1.8f, 3.2f);
                steamParams.rotation = Random.Range(0f, 360f);
                steam.Emit(steamParams, 1);
            }
        }
    }
}
