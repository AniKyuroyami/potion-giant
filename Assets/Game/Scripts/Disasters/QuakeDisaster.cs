using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Purple potion: a 20 s earthquake in one region.
    /// - Everyone feels it (camera shake, rumble, toon dust kicked up around the player), harder inside the region.
    /// - Every standing Collapsible of the region comes down, one by one in random order, spread evenly over ~16 s.
    ///   Each is telegraphed for 1.2 s by the Collapsible itself (shudder, dust, red ring = footprint + 2 m) and then
    ///   crushes whoever is still inside the ring. From wave 4 the structures of neighbouring regions within 40 m of
    ///   the impact go too, and the whole sequence is packed into less time.
    /// - Telegraphed fissures split the ground near the player: all the time where there is little or nothing to
    ///   collapse (forest, swamp, cliffs), now and then in built-up regions. Never inside a refuge.
    /// - The region's boulders shake loose and roll downhill (cliffs).
    /// Fallen buildings, cracks and moved boulders stay until the run resets.
    /// </summary>
    public class QuakeDisaster : Disaster
    {
        public override PotionType Type { get { return PotionType.Purple; } }
        public override float Duration { get { return 20f; } }

        [Header("Scene references (assigned by DisastersCPart)")]
        public QuakeFx fx;

        [Header("Collapses")]
        [Tooltip("Seconds over which the region's structures come down at intensity 1.")] public float collapseWindow = 16f;
        public float firstCollapseAt = 1f;
        [Tooltip("From this intensity (wave 4) structures of other regions near the impact collapse too.")] public float spillIntensity = 1.35f;
        public float spillRange = 40f;

        [Header("Fissures")]
        [Tooltip("Fewer standing structures than this in the region = open country: fissures at the full rate.")] public int fewStructures = 6;
        [Tooltip("Seconds between fissures at intensity 1 in open country.")] public float fissureInterval = 1.5f;
        [Tooltip("Seconds between fissures at intensity 1 in built-up regions.")] public float fissureIntervalBuiltUp = 3.5f;
        public float fissureRadius = 3f;
        public float fissureWarning = 1.2f;
        public float fissureDamage = 25f;
        [Range(0f, 1f)] [Tooltip("Share of fissures aimed at where the player will be when they open.")] public float fissureAimedChance = 0.4f;
        public float fissureMinDistance = 10f;
        public float fissureMaxDistance = 30f;

        [Header("Boulders")]
        public float firstBoulderAt = 1.5f;
        [Tooltip("Seconds over which the region's boulders are let go.")] public float boulderReleaseWindow = 5f;

        [Header("Feel")]
        public float shakeInRegion = 1.25f;
        public float shakeElsewhere = 0.45f;
        public float rumbleInRegion = 1f;
        public float rumbleElsewhere = 0.55f;
        [Tooltip("Seconds between dust puffs kicked up around the player.")] public float playerDustInterval = 0.14f;

        const int MaxFissures = 8;

        readonly List<Collapsible> collapseQueue = new List<Collapsible>(96);
        readonly List<RollingBoulder> boulderQueue = new List<RollingBoulder>(48);
        readonly List<MapObject> refugeSpots = new List<MapObject>(32);
        readonly bool[] fissureLive = new bool[MaxFissures];
        readonly Vector3[] fissurePos = new Vector3[MaxFissures];
        readonly float[] fissureTimer = new float[MaxFissures];
        readonly int[] fissureRing = new int[MaxFissures];

        int collapseIndex, boulderIndex, regionStructures;
        float nextCollapseAt, collapseInterval, nextBoulderAt, boulderInterval;
        float fissureClock, fissureEvery, shakeClock, dustClock, rumble = -1f;
        bool builtUp, boulderToastShown;

        /// <summary>Structures this quake still has to bring down.</summary>
        public int CollapsesPending { get { return Running ? Mathf.Max(0, collapseQueue.Count - collapseIndex) : 0; } }
        /// <summary>True when the struck region has enough structures that collapses, not fissures, are the main threat.</summary>
        public bool BuiltUp { get { return builtUp; } }

        protected override void Awake()
        {
            base.Awake();
            if (fx == null) fx = GetComponentInChildren<QuakeFx>(true);
            for (int i = 0; i < MaxFissures; i++) fissureRing[i] = -1;
        }

        // ------------------------------------------------ disaster life cycle ------------------------------------------------

        protected override void OnBegin()
        {
            System.Random rng = G.Flow.Rng;
            RollingBoulder.RebuildBlockers();
            BuildRefugeSpots();
            BuildCollapseQueue(rng);
            BuildBoulderQueue(rng);

            builtUp = regionStructures >= fewStructures;
            fissureEvery = (builtUp ? fissureIntervalBuiltUp : fissureInterval) / Mathf.Max(0.25f, Intensity);
            fissureClock = 1.2f;
            shakeClock = 0f;
            dustClock = 0f;
            rumble = -1f;
            boulderToastShown = false;
            ClearFissures();

            G.Player.Shake(InRegion(G.Player.Position) ? 2.4f : 1f, 0.6f);     // the first jolt
        }

        protected override void OnTick(float dt)
        {
            IPlayer player = G.Player;
            Vector3 pp = player.Position;
            bool inRegion = InRegion(pp);
            float envelope = Mathf.Clamp01(Elapsed / 1.2f) * Mathf.Clamp01(Remaining / 2f);

            // Continuous shake: renewed a few times a second so it never lets go while the quake lasts.
            shakeClock -= dt;
            if (shakeClock <= 0f)
            {
                shakeClock = 0.2f;
                float amp = (inRegion ? shakeInRegion : shakeElsewhere) * envelope * Mathf.Min(1.6f, 0.85f + 0.15f * Intensity);
                if (amp > 0.05f) player.Shake(amp, 0.38f);
            }

            float wanted = inRegion ? rumbleInRegion : rumbleElsewhere;
            if (Mathf.Abs(wanted - rumble) > 0.01f)
            {
                rumble = wanted;
                G.Audio.SetLoop(LoopSfx.Quake, rumble);
            }

            dustClock -= dt;
            if (dustClock <= 0f)
            {
                dustClock = inRegion ? playerDustInterval : playerDustInterval * 3f;
                KickUpDust(pp);
            }

            TickCollapses();
            TickBoulders(inRegion);
            TickFissures(dt, player, pp, inRegion);
        }

        protected override void OnEnd()
        {
            G.Audio.SetLoop(LoopSfx.Quake, 0f);
            rumble = -1f;
            ClearFissures();
            // Normally nothing is mid-warning here (the schedule finishes early); this covers a quake that is cut short.
            for (int i = 0; i < collapseQueue.Count; i++)
            {
                Collapsible c = collapseQueue[i];
                if (c != null && c.State == CollapseState.Warning) c.CancelWarning();
            }
            for (int i = 0; i < boulderQueue.Count; i++)
                if (boulderQueue[i] != null) boulderQueue[i].Settle();
        }

        protected override void OnRunReset()
        {
            // Collapsibles, boulders and the effect pools put themselves back on GameEvents.RunReset.
            collapseQueue.Clear();
            boulderQueue.Clear();
            refugeSpots.Clear();
            collapseIndex = 0;
            boulderIndex = 0;
            ClearFissures();
        }

        // ------------------------------------------------ helpers ------------------------------------------------

        bool InRegion(Vector3 p) { return RegionMap.RegionAt(p.x, p.z) == TargetRegion; }

        static float Next(System.Random rng) { return (float)rng.NextDouble(); }

        static void Shuffle<T>(List<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }

        void BuildRefugeSpots()
        {
            refugeSpots.Clear();
            List<MapObject> all = MapObject.All;
            for (int i = 0; i < all.Count; i++)
            {
                MapObject m = all[i];
                if (m == null) continue;
                if (m.kind == MapObjectKind.StoneCircle || m.kind == MapObjectKind.StoneShelter || m.kind == MapObjectKind.LookoutTower)
                    refugeSpots.Add(m);
            }
        }

        // ------------------------------------------------ collapses ------------------------------------------------

        void BuildCollapseQueue(System.Random rng)
        {
            collapseQueue.Clear();
            collapseIndex = 0;
            regionStructures = 0;
            bool spill = Intensity >= spillIntensity;
            Vector3 impact = Impact;
            Region region = TargetRegion;
            List<Collapsible> all = Collapsible.All;
            for (int i = 0; i < all.Count; i++)
            {
                Collapsible c = all[i];
                if (c == null || c.State != CollapseState.Standing) continue;
                MapObject m = c.Map;
                if (m == null || m.destroyed) continue;
                if (m.region == region)
                {
                    collapseQueue.Add(c);
                    regionStructures++;
                }
                else if (spill && m.FlatDistance(impact) <= spillRange) collapseQueue.Add(c);
            }
            Shuffle(collapseQueue, rng);

            // Durations never scale with intensity, rates do: a stronger quake packs the same collapses into less time.
            float window = Mathf.Clamp(collapseWindow / Mathf.Sqrt(Mathf.Max(1f, Intensity)), Mathf.Min(9f, collapseWindow), collapseWindow);
            float latest = Duration - Collapsible.WarningTime - Collapsible.ImpactDelay - 0.6f - firstCollapseAt;
            if (window > latest) window = Mathf.Max(1f, latest);
            collapseInterval = collapseQueue.Count > 0 ? window / collapseQueue.Count : 1f;
            nextCollapseAt = firstCollapseAt;
        }

        void TickCollapses()
        {
            while (collapseIndex < collapseQueue.Count && Elapsed >= nextCollapseAt)
            {
                Collapsible c = collapseQueue[collapseIndex++];
                nextCollapseAt += collapseInterval;
                if (c != null && c.State == CollapseState.Standing) c.Collapse(Intensity);
            }
        }

        // ------------------------------------------------ boulders ------------------------------------------------

        void BuildBoulderQueue(System.Random rng)
        {
            boulderQueue.Clear();
            boulderIndex = 0;
            Region region = TargetRegion;
            List<RollingBoulder> all = RollingBoulder.All;
            for (int i = 0; i < all.Count; i++)
            {
                RollingBoulder b = all[i];
                if (b == null || b.IsRolling) continue;
                MapObject m = b.Map;
                if (m == null || m.destroyed || m.region != region) continue;
                Vector3 p = m.Position;
                if (RegionMap.Radius(p.x, p.z) <= RegionMap.RoadOuter + 6f) continue;       // already at the bottom
                boulderQueue.Add(b);
            }
            Shuffle(boulderQueue, rng);
            boulderInterval = boulderQueue.Count > 0 ? Mathf.Min(0.6f, boulderReleaseWindow / boulderQueue.Count) : 1f;
            nextBoulderAt = firstBoulderAt;
        }

        void TickBoulders(bool playerInRegion)
        {
            // The last ones are let go early enough to finish their run before the quake ends.
            while (boulderIndex < boulderQueue.Count && Elapsed >= nextBoulderAt && Remaining > 4f)
            {
                RollingBoulder b = boulderQueue[boulderIndex++];
                nextBoulderAt += boulderInterval;
                if (b == null) continue;
                b.StartRolling(Intensity);
                if (!boulderToastShown && playerInRegion)
                {
                    boulderToastShown = true;
                    GameEvents.RaiseToast("Rockslide! Boulders are rolling downhill");
                }
            }
        }

        // ------------------------------------------------ fissures ------------------------------------------------

        void ClearFissures()
        {
            for (int i = 0; i < MaxFissures; i++)
            {
                if (fissureRing[i] >= 0 && fx != null) fx.ReleaseRing(fissureRing[i]);
                fissureRing[i] = -1;
                fissureLive[i] = false;
            }
        }

        void TickFissures(float dt, IPlayer player, Vector3 pp, bool inRegion)
        {
            for (int i = 0; i < MaxFissures; i++)
            {
                if (!fissureLive[i]) continue;
                fissureTimer[i] -= dt;
                if (fissureTimer[i] <= 0f) OpenFissure(i, player);
            }

            // Stop early enough that every warning has opened before the quake ends.
            if (Remaining <= fissureWarning + 0.3f) return;
            fissureClock -= dt;
            if (fissureClock > 0f) return;
            fissureClock += fissureEvery;
            if (fissureClock < 0f) fissureClock = 0f;
            SpawnFissure(player, pp, inRegion);
        }

        void SpawnFissure(IPlayer player, Vector3 pp, bool inRegion)
        {
            int slot = -1;
            for (int i = 0; i < MaxFissures; i++)
                if (!fissureLive[i]) { slot = i; break; }
            if (slot < 0) return;

            System.Random rng = G.Flow.Rng;
            Vector3 vel = player.Velocity;
            vel.y = 0f;
            float speed = vel.magnitude;
            Vector3 pos = Vector3.zero;
            bool found = false;

            if (inRegion && player.Exists && player.IsAlive)
            {
                for (int attempt = 0; attempt < 8 && !found; attempt++)
                {
                    if (attempt < 2 && Next(rng) < fissureAimedChance)
                    {
                        // Where the player will be when it opens (right under them if they stand still): keep moving, change course.
                        float lead = fissureWarning + 0.1f + Next(rng) * 0.4f;
                        float a = Next(rng) * Mathf.PI * 2f, d = Mathf.Sqrt(Next(rng)) * 2.2f;
                        pos = pp + vel * lead + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
                    }
                    else
                    {
                        // Somewhere around: 10-30 m away, half of them in the half-circle ahead when the player is running.
                        float a;
                        if (speed > 1f && Next(rng) < 0.5f) a = Mathf.Atan2(vel.x, vel.z) + (Next(rng) * 2f - 1f) * 1.2f;
                        else a = Next(rng) * Mathf.PI * 2f;
                        float d = Mathf.Lerp(fissureMinDistance, fissureMaxDistance, Next(rng));
                        pos = pp + new Vector3(Mathf.Sin(a) * d, 0f, Mathf.Cos(a) * d);
                    }
                    found = ValidFissureSpot(ref pos);
                }
            }
            // Player elsewhere (or nothing near them fits): the region still tears itself up.
            for (int attempt = 0; attempt < 4 && !found; attempt++)
            {
                pos = RegionMap.RandomPoint(TargetRegion, rng, RegionMap.RoadOuter + 6f, RegionMap.RegionOuter - 8f, 30f);
                found = ValidFissureSpot(ref pos);
            }
            if (!found) return;

            fissureLive[slot] = true;
            fissurePos[slot] = pos;
            fissureTimer[slot] = fissureWarning;
            fissureRing[slot] = fx != null ? fx.ShowRing(pos, Vector3.right, Vector3.forward, 0f, 0f, fissureRadius, fissureWarning) : -1;
        }

        bool ValidFissureSpot(ref Vector3 pos)
        {
            if (RegionMap.RegionAt(pos.x, pos.z) != TargetRegion) return false;
            float r = RegionMap.Radius(pos.x, pos.z);
            if (r < RegionMap.PitRadius + fissureRadius + 2.5f || r > RegionMap.RegionOuter - 2f) return false;
            float ground = RegionMap.GroundHeight(pos.x, pos.z);
            if (Hazards.WaterLevel - ground > 1f) return false;        // not at the bottom of a pond or a flood

            // Refuges stay whole: no crack may reach into a stone circle, shelter or tower.
            for (int i = 0; i < refugeSpots.Count; i++)
            {
                MapObject m = refugeSpots[i];
                if (m == null) continue;
                Vector3 c = m.Position;
                float keep = m.footprintRadius + fissureRadius + 1.5f;
                float dx = c.x - pos.x, dz = c.z - pos.z;
                if (dx * dx + dz * dz < keep * keep) return false;
            }
            float apart = fissureRadius * 1.6f;
            for (int i = 0; i < MaxFissures; i++)
            {
                if (!fissureLive[i]) continue;
                float dx = fissurePos[i].x - pos.x, dz = fissurePos[i].z - pos.z;
                if (dx * dx + dz * dz < apart * apart) return false;
            }
            pos.y = ground;
            return true;
        }

        void OpenFissure(int slot, IPlayer player)
        {
            fissureLive[slot] = false;
            Vector3 c = fissurePos[slot];
            if (fx != null) fx.ReleaseRing(fissureRing[slot]);
            fissureRing[slot] = -1;

            float dist = 9999f;
            if (player.Exists)
            {
                Vector3 pp = player.Position;
                float dx = pp.x - c.x, dz = pp.z - c.z;
                dist = Mathf.Sqrt(dx * dx + dz * dz);
                // Flat circle, and only for someone on that ground: a player up on a tower deck above it is fine.
                if (player.IsAlive && dist <= fissureRadius && Mathf.Abs(pp.y - c.y) < 2.6f)
                    player.Damage(new DamageInfo(fissureDamage * Intensity, DamageKind.Fissure, c));
                float amp = 1.8f * Mathf.Clamp01(1f - dist / 30f);
                if (amp > 0.2f) player.Shake(amp, 0.35f);
            }
            G.Audio.PlayAt(Sfx.Fissure, c, 1f);

            if (fx == null) return;
            fx.OpenCrack(c, fissureRadius);
            fx.DustBurst(c, Vector3.right, Vector3.forward, fissureRadius * 0.8f, fissureRadius * 0.8f, 0.8f, 9, 1.9f);
            if (dist < 60f) fx.SpawnDebris(c, Vector3.right, Vector3.forward, fissureRadius * 0.5f, fissureRadius * 0.5f, 0.6f, 3, null, 0.7f);
        }

        // ------------------------------------------------ dust around the player ------------------------------------------------

        void KickUpDust(Vector3 pp)
        {
            if (fx == null) return;
            float a = Random.Range(0f, Mathf.PI * 2f), d = Random.Range(2.5f, 10f);
            float x = pp.x + Mathf.Cos(a) * d, z = pp.z + Mathf.Sin(a) * d;
            float ground = RegionMap.GroundHeight(x, z);
            if (ground < Hazards.WaterLevel - 0.05f) return;       // no dust off water
            if (Mathf.Abs(ground - pp.y) > 6f) return;             // not off a cliff face or a pit wall
            fx.Puff(new Vector3(x, ground + 0.4f, z),
                new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(0.7f, 1.6f), Random.Range(-0.6f, 0.6f)),
                Random.Range(1.3f, 2.5f), Random.Range(1.1f, 1.7f));
        }
    }
}
