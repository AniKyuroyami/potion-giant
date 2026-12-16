using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Yellow potion. Island-wide for 25 s: one telegraphed strike every 1.2 s / (intensity x weather rate).
    /// Every second strike hunts the player, but only while nothing is overhead AND he is on high ground (eye above
    /// 12 m) or standing next to something tall; all other strikes hit random tall map objects, weighted to tall
    /// ones and to ones the player can see. A strike is a 1 s warning circle (4 m), then the bolt: 60 x intensity
    /// damage inside the circle unless a roof is overhead.
    /// Combo (flood + lightning): a strike on flooded ground electrifies the water for 25 m around it.
    /// Also owns the Storm weather's stray strikes: while G.Weather.Mods.strayLightning is set and no lightning
    /// disaster is running, one telegraphed strike lands 15-40 m from the player every 20 s.
    /// </summary>
    public class LightningDisaster : Disaster
    {
        public const float WarnTime = 1f;
        public const float StrikeRadius = 4f;
        public const float BaseInterval = 1.2f;
        public const float MinInterval = 0.28f;         // keeps the pool of strikes from running dry at high waves
        public const float BaseDamage = 60f;
        public const float HighGround = 12f;            // eye height (absolute) above which the player attracts strikes
        public const float TallReach = 4f;              // ... or this close to a tree, tower or house
        public const float ElectrifyRadius = 25f;
        public const float ElectrifyDamage = 30f;
        public const float StrayInterval = 20f;
        public const float StrayFirstDelay = 8f;        // first stray strike after a storm rolls in
        public const float StrayMinDistance = 15f;
        public const float StrayMaxDistance = 40f;
        public const float NearPlayerRange = 120f;
        const float RingLift = 0.12f;

        public override PotionType Type { get { return PotionType.Yellow; } }
        public override float Duration { get { return 25f; } }

        [Header("Pool (children of Strikes, inactive while idle)")]
        public LightningStrike[] strikes = new LightningStrike[0];

        [Header("Shared impact effects (world space, fired with Emit)")]
        public ParticleSystem flashFx;
        public ParticleSystem sparkFx;
        public ParticleSystem smokeFx;
        public ParticleSystem waterSparkFx;
        public int sparkCount = 16;
        public int smokeCount = 4;

        static LightningDisaster instance;

        float strikeTimer;
        float strayTimer = StrayFirstDelay;
        int strikeCount;
        uint rngState = 0x9E3779B9u;
        MapObject lastTarget;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { instance = null; }

        // ------------------------------------------------ lifecycle ------------------------------------------------

        protected override void Awake()
        {
            base.Awake();
            instance = this;
            strayTimer = StrayFirstDelay;
            HideAllStrikes();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (instance == this) instance = null;
        }

        protected override void Update()
        {
            base.Update();                  // the disaster clock (OnTick, auto end)
            float dt = Time.deltaTime;
            if (dt <= 0f) return;           // paused
            TickStray(dt);
            TickStrikes(dt);                // strikes also run when the disaster does not (stray strikes)
        }

        protected override void OnBegin()
        {
            // A private random stream per potion: strikes never eat numbers from the run's seeded generator,
            // so a Daily Run keeps the same potion order however many bolts fall.
            unchecked
            {
                PotionThrow t = Throw;
                int seed = t != null ? t.id * 7919 + t.wave * 104729 : 17;
                seed ^= G.Flow.IsDailyRun ? G.Progress.DailySeed : System.Environment.TickCount;
                rngState = (uint)seed * 2654435761u + 0x9E3779B9u;
            }
            if (rngState == 0u) rngState = 0x9E3779B9u;
            strikeCount = 0;
            lastTarget = null;

            // The first bolt answers the potion: it comes down where the bottle smashed.
            Vector3 p = Impact;
            float ground = Mathf.Max(RegionMap.GroundHeight(p.x, p.z), Hazards.WaterLevel);
            if (p.y < ground) p.y = ground;
            Launch(p, ground, Intensity, false);
            strikeTimer = Interval() * 0.75f;
        }

        protected override void OnTick(float dt)
        {
            // Every strike finishes its warning before the disaster is over, so "survived" really means survived.
            if (Remaining < WarnTime + 0.25f) return;
            strikeTimer -= dt;
            if (strikeTimer > 0f) return;
            strikeTimer = Interval();
            NextStrike();
        }

        protected override void OnEnd()
        {
            // Nothing to switch off: strikes already on their way resolve by themselves.
        }

        protected override void OnRunReset()
        {
            HideAllStrikes();
            if (flashFx != null) flashFx.Clear(true);
            if (sparkFx != null) sparkFx.Clear(true);
            if (smokeFx != null) smokeFx.Clear(true);
            if (waterSparkFx != null) waterSparkFx.Clear(true);
            strayTimer = StrayFirstDelay;
            strikeTimer = 0f;
            strikeCount = 0;
            lastTarget = null;
        }

        float Interval()
        {
            float rate = Intensity * Mathf.Max(0.25f, G.Weather.Mods.lightningRateMul);
            return Mathf.Max(MinInterval, BaseInterval / rate);
        }

        // ------------------------------------------------ targeting ------------------------------------------------

        void NextStrike()
        {
            strikeCount++;
            IPlayer player = G.Player;

            // Half of the strikes go for the player, but only while he is exposed.
            if ((strikeCount & 1) == 0 && PlayerExposed(player))
            {
                Vector3 feet = player.Position;
                float ground = Mathf.Max(RegionMap.GroundHeight(feet.x, feet.z), Hazards.WaterLevel);
                float ringY = player.IsGrounded ? feet.y : Mathf.Max(ground, feet.y - 1.4f);
                if (ringY < Hazards.WaterLevel) ringY = Hazards.WaterLevel;
                Launch(new Vector3(feet.x, ringY, feet.z), ringY, Intensity, false);
                return;
            }

            Vector3 around = player.Position;
            MapObject target = PickTallObject(around);
            if (target != null)
            {
                Vector3 top = target.TopPoint;
                float ringY = Mathf.Max(target.baseY, Hazards.WaterLevel);
                if (top.y < ringY) top.y = ringY;
                Launch(top, RingHeightFor(player, top, ringY), Intensity, false);
                return;
            }

            // Nothing tall left standing: open ground somewhere around the player.
            float a = Rand01() * Mathf.PI * 2f;
            float r = Mathf.Lerp(18f, 70f, Rand01());
            float x = around.x + Mathf.Cos(a) * r, z = around.z + Mathf.Sin(a) * r;
            float y = Mathf.Max(RegionMap.GroundHeight(x, z), Hazards.WaterLevel);
            Launch(new Vector3(x, y, z), y, Intensity, false);
        }

        /// <summary>Nothing overhead AND (on high ground OR right next to a tree, tower or house).</summary>
        static bool PlayerExposed(IPlayer player)
        {
            if (!player.Exists || !player.IsAlive || player.Sheltered) return false;
            Vector3 p = player.Position;
            // While the land is under water the lookout decks are the only way out, so the storm leaves them alone.
            if (Hazards.FloodActive && Refuge.OnLookoutAboveFlood(p)) return false;
            if (player.EyePosition.y > HighGround) return true;
            List<MapObject> all = MapObject.All;
            for (int i = 0; i < all.Count; i++)
            {
                MapObject m = all[i];
                if (!m.IsTall) continue;
                if (p.y > m.topY + 2f) continue;                       // standing above it
                Vector3 c = m.Position;
                float dx = c.x - p.x, dz = c.z - p.z;
                float reach = TallReach + m.footprintRadius * 0.5f;    // measured from the trunk / wall, not the centre
                if (dx * dx + dz * dz <= reach * reach) return true;
            }
            return false;
        }

        /// <summary>Weighted pick: taller objects and higher ground attract more, and so does being where the player can see it.</summary>
        MapObject PickTallObject(Vector3 playerPos)
        {
            List<MapObject> all = MapObject.All;
            MapObject pick = null;
            float total = 0f;
            for (int i = 0; i < all.Count; i++)
            {
                MapObject m = all[i];
                if (!m.IsTall || m == lastTarget) continue;
                if (m.kind == MapObjectKind.LookoutTower && Hazards.FloodActive) continue;
                float h = Mathf.Clamp(m.Height, 3f, 40f);
                float w = h * h;
                if (m.topY > 18f) w *= 2f;                              // the highest points of the island
                Vector3 c = m.Position;
                float dx = c.x - playerPos.x, dz = c.z - playerPos.z;
                float d2 = dx * dx + dz * dz;
                if (d2 < 45f * 45f) w *= 8f;
                else if (d2 < NearPlayerRange * NearPlayerRange) w *= 4f;
                total += w;
                if (Rand01() * total < w) pick = m;                     // weighted reservoir sampling, single pass
            }
            if (pick != null) lastTarget = pick;
            return pick;
        }

        /// <summary>
        /// The warning circle is drawn on the ground at the foot of the struck object. If the player is standing on
        /// it (tower deck, roof, boardwalk) the circle is lifted to his feet so he can actually see it.
        /// </summary>
        static float RingHeightFor(IPlayer player, Vector3 point, float ringY)
        {
            if (!player.Exists) return ringY;
            Vector3 feet = player.Position;
            float dx = feet.x - point.x, dz = feet.z - point.z;
            const float reach = StrikeRadius + 6f;
            if (dx * dx + dz * dz > reach * reach) return ringY;
            if (feet.y > ringY + 1.5f && feet.y < point.y + 3f) return feet.y;
            return ringY;
        }

        // ------------------------------------------------ strikes ------------------------------------------------

        /// <summary>
        /// A telegraphed strike with the same rules as the disaster's, usable when the disaster is not running
        /// (Storm weather). The bolt lands at point; the warning circle is drawn on the ground or water below it.
        /// </summary>
        public static void StrayStrike(Vector3 point)
        {
            LightningDisaster d = instance;
            if (d == null || !d.isActiveAndEnabled) return;
            float ground = Mathf.Max(RegionMap.GroundHeight(point.x, point.z), Hazards.WaterLevel);
            if (point.y < ground) point.y = ground;
            d.Launch(point, RingHeightFor(G.Player, point, ground), Mathf.Max(1f, G.Flow.Intensity), true);
        }

        bool Launch(Vector3 point, float ringY, float intensity, bool stray)
        {
            LightningStrike s = FreeStrike();
            if (s == null) return false;
            s.Arm(point, ringY + RingLift, StrikeRadius, WarnTime, intensity, WaterStruck(point), ElectrifyRadius, stray);
            G.Audio.PlayAt(Sfx.StrikeWarn, new Vector3(point.x, ringY, point.z), stray ? 0.8f : 1f);
            return true;
        }

        /// <summary>Flood + lightning combo: the ground under the strike is flooded.</summary>
        static bool WaterStruck(Vector3 point)
        {
            return ComboRules.FloodLightning && RegionMap.GroundHeight(point.x, point.z) < Hazards.WaterLevel - 0.05f;
        }

        LightningStrike FreeStrike()
        {
            for (int i = 0; i < strikes.Length; i++)
            {
                LightningStrike s = strikes[i];
                if (s != null && s.CurrentPhase == LightningStrike.Phase.Idle) return s;
            }
            return null;
        }

        void HideAllStrikes()
        {
            if (strikes == null) { strikes = new LightningStrike[0]; return; }
            for (int i = 0; i < strikes.Length; i++)
                if (strikes[i] != null) strikes[i].Hide();
        }

        void TickStrikes(float dt)
        {
            for (int i = 0; i < strikes.Length; i++)
            {
                LightningStrike s = strikes[i];
                if (s == null) continue;
                switch (s.CurrentPhase)
                {
                    case LightningStrike.Phase.Warning:
                        if (s.TickWarning(dt)) Resolve(s);
                        break;
                    case LightningStrike.Phase.Bolt:
                        if (s.TickBolt(dt)) s.Hide();
                        break;
                }
            }
        }

        /// <summary>The warning ran out: bolt, flash, thunder, shake and damage.</summary>
        void Resolve(LightningStrike s)
        {
            Vector3 p = s.Point;
            bool electrified = s.Electrify && WaterStruck(p);
            s.Fire(electrified);

            EmitAt(flashFx, new Vector3(p.x, p.y + 1.5f, p.z), 1);
            EmitAt(sparkFx, new Vector3(p.x, p.y + 0.3f, p.z), sparkCount);
            EmitAt(smokeFx, new Vector3(p.x, p.y + 0.4f, p.z), smokeCount);
            if (electrified) EmitWaterSparks(p);
            G.Audio.PlayAt(Sfx.Thunder, p, 1f);

            IPlayer player = G.Player;
            if (!player.Exists) return;
            Vector3 feet = player.Position;
            float dx = feet.x - p.x, dz = feet.z - p.z;
            float flat = Mathf.Sqrt(dx * dx + dz * dz);
            if (flat < 220f)
            {
                float near = 1f - flat / 220f;
                player.Shake(Mathf.Lerp(0.12f, 2.6f, near * near), Mathf.Lerp(0.2f, 0.45f, near));
            }
            if (!player.IsAlive) return;

            // A roof blocks the bolt even inside the circle. Someone standing well above the struck point is not hit either.
            bool direct = flat <= StrikeRadius && !player.Sheltered && feet.y < p.y + 3f;
            if (direct)
                player.Damage(new DamageInfo(BaseDamage * s.Intensity, DamageKind.Lightning, p));
            else if (electrified && flat <= ElectrifyRadius && player.WaterDepth > 0.05f)
                player.Damage(new DamageInfo(ElectrifyDamage * s.Intensity, DamageKind.ElectrifiedWater, p));
        }

        static void EmitAt(ParticleSystem ps, Vector3 position, int count)
        {
            if (ps == null || count <= 0) return;
            var ep = new ParticleSystem.EmitParams();
            ep.position = position;
            ep.applyShapeToPosition = true;
            ps.Emit(ep, count);
        }

        void EmitWaterSparks(Vector3 p)
        {
            if (waterSparkFx == null) return;
            float y = Hazards.WaterLevel + 0.1f;
            for (int i = 0; i < 12; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                float r = ElectrifyRadius * Mathf.Sqrt(Random.value);
                EmitAt(waterSparkFx, new Vector3(p.x + Mathf.Cos(a) * r, y, p.z + Mathf.Sin(a) * r), 3);
            }
        }

        // ------------------------------------------------ stray strikes (Storm weather) ------------------------------------------------

        void TickStray(float dt)
        {
            if (Running || !G.Flow.RunActive || !G.Weather.Mods.strayLightning)
            {
                strayTimer = StrayFirstDelay;
                return;
            }
            strayTimer -= dt;
            if (strayTimer > 0f) return;
            strayTimer = StrayInterval;
            IPlayer player = G.Player;
            if (!player.Exists || !player.IsAlive) return;
            StrayStrike(PickStrayPoint(player.Position));
        }

        /// <summary>A tall object 15-40 m from the player if there is one (lightning likes trees), else open ground in that ring.</summary>
        Vector3 PickStrayPoint(Vector3 playerPos)
        {
            List<MapObject> all = MapObject.All;
            MapObject pick = null;
            int seen = 0;
            for (int i = 0; i < all.Count; i++)
            {
                MapObject m = all[i];
                if (!m.IsTall) continue;
                Vector3 c = m.Position;
                float dx = c.x - playerPos.x, dz = c.z - playerPos.z;
                float d2 = dx * dx + dz * dz;
                if (d2 < StrayMinDistance * StrayMinDistance || d2 > StrayMaxDistance * StrayMaxDistance) continue;
                seen++;
                if (Rand01() * seen < 1f) pick = m;
            }
            if (pick != null) return pick.TopPoint;

            float a = Rand01() * Mathf.PI * 2f;
            float r = Mathf.Lerp(StrayMinDistance, StrayMaxDistance, Rand01());
            float x = playerPos.x + Mathf.Cos(a) * r, z = playerPos.z + Mathf.Sin(a) * r;
            return new Vector3(x, RegionMap.GroundHeight(x, z), z);
        }

        // xorshift32: allocation-free and private to this disaster.
        float Rand01()
        {
            uint x = rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            rngState = x;
            return (x & 0xFFFFFFu) / 16777216f;
        }
    }
}
