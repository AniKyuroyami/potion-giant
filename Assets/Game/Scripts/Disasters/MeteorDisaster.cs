using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Orange potion: METEOR SHOWER over one region for 25 s.
    ///
    /// Rules
    /// - About 1.4 impacts per second x intensity, spread over the target wedge (r 35..150).
    /// - Every third meteor is aimed near the player while they are in the region or within 30 m of it: it lands
    ///   6-18 m from where the player is heading, to box them in. Every third aimed meteor goes for the spot itself,
    ///   so standing still is never safe. Direct shots are not fired at a player who is under a roof.
    /// - Every meteor is telegraphed for 1.6 s: a whistle, an orange ring on the ground whose inner ring shrinks to
    ///   the centre, and the rock itself streaking down from 120 m. 45 x intensity damage in the middle of the 5 m
    ///   circle, falling to a fifth at its edge, plus knock-back.
    /// - A ROOF BLOCKS IT: no damage and no knock-back while G.Player.Sheltered. Stone shelters and ruin tunnels are
    ///   the refuge. Houses are not: a meteor that lands on a standing house brings it down (Collapsible.CollapseNow).
    ///   Under a house the ring is drawn on the floor so the people inside can see it coming.
    /// - Combo with fire: every impact ignites burnables within 8 m (FireDisaster.IgniteAround).
    /// - Impacts leave a scorch mark until the next run (16 pooled, oldest recycled).
    ///
    /// Everything it shows is a child made by DisastersDPart; nothing is created at runtime.
    /// </summary>
    public class MeteorDisaster : Disaster
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public override PotionType Type { get { return PotionType.Orange; } }
        public override float Duration { get { return 25f; } }

        [Header("Rules")]
        [Tooltip("Impacts per second at intensity 1.")] public float impactsPerSecond = 1.4f;
        [Tooltip("Seconds between the ring appearing and the rock landing.")] public float telegraphTime = 1.6f;
        [Tooltip("Seconds after the potion lands before the first meteor.")] public float firstDelay = 0.7f;
        public float blastRadius = 5f;
        [Tooltip("Damage at the centre at intensity 1.")] public float damage = 45f;
        [Tooltip("Share of the damage left at the very edge of the circle.")] [Range(0f, 1f)] public float edgeDamageShare = 0.2f;
        [Tooltip("Every Nth meteor is aimed near the player (0 = never).")] public int aimedEvery = 3;
        public float aimMinDistance = 6f;
        public float aimMaxDistance = 18f;
        [Tooltip("Every Nth aimed meteor goes for the spot the player is heading for (0 = never).")] public int directEvery = 3;
        [Tooltip("The player is a target while this close to the region.")] public float nearRegionDistance = 30f;
        public float regionInnerRadius = 35f;
        public float regionOuterRadius = 150f;
        public float regionHalfAngle = 34f;
        public float knockOut = 9f;
        public float knockUp = 5f;
        [Tooltip("Burnables this close to an impact catch fire during the fire combo.")] public float igniteRadius = 8f;
        [Tooltip("Impacts shake the camera inside this distance.")] public float shakeRange = 70f;

        [Header("Look")]
        public float dropHeight = 120f;
        [Tooltip("How far to the side the rock starts, as a share of the drop height.")] public float dropSlant = 0.42f;
        public float rockSizeMin = 1.4f;
        public float rockSizeMax = 2.1f;
        public float wallHeight = 1.3f;
        public float blastFxTime = 0.9f;
        public int smokePerImpact = 10;
        public int embersPerImpact = 9;
        public Color telegraphColor = new Color(1f, 0.45f, 0.08f, 1f);
        public Color telegraphCoreColor = new Color(1f, 0.78f, 0.30f, 1f);
        public Color flashColor = new Color(1f, 0.82f, 0.45f, 1f);
        public Color steamColor = new Color(0.88f, 0.93f, 0.97f, 0.85f);
        public float scorchSizeMin = 6f;
        public float scorchSizeMax = 8.5f;

        [Header("Scene objects (made by DisastersDPart)")]
        public MeteorUnit[] meteors = new MeteorUnit[0];
        public ParticleSystem impactSmoke;
        [Tooltip("The explosion, a child of the impact smoke.")] public ParticleSystem impactFire;
        public ParticleSystem impactEmbers;
        public Transform[] scorchMarks = new Transform[0];

        /// <summary>Impacts since the potion landed.</summary>
        public int ImpactCount { get; private set; }
        /// <summary>Meteors in the air or still showing their blast.</summary>
        public int LiveMeteors { get { return live; } }

        readonly List<MapObject> houseObjects = new List<MapObject>(32);
        readonly List<Collapsible> houseParts = new List<Collapsible>(32);
        bool housesCached;

        MaterialPropertyBlock block;
        Transform smokeTransform, embersTransform;
        bool wired;
        int live;
        float spawnTimer;
        int spawnIndex, aimedIndex;
        int nextScorch;
        Vector3 showerDir = Vector3.right;

        // ------------------------------------------------ lifecycle ------------------------------------------------

        protected override void Awake()
        {
            base.Awake();
            block = new MaterialPropertyBlock();
            wired = meteors != null && meteors.Length > 0;
            if (wired)
            {
                for (int i = 0; i < meteors.Length; i++)
                {
                    MeteorUnit u = meteors[i];
                    if (u == null || !u.IsWired) { wired = false; break; }
                    u.phase = MeteorUnit.Idle;
                    if (u.gameObject.activeSelf) u.gameObject.SetActive(false);
                }
            }
            if (!wired) Debug.LogWarning("[PG] MeteorDisaster has no meteor pool. Run Tools > Potion Giant > Build Scenes.");
            if (scorchMarks == null) scorchMarks = new Transform[0];
            for (int i = 0; i < scorchMarks.Length; i++)
                if (scorchMarks[i] != null && scorchMarks[i].gameObject.activeSelf) scorchMarks[i].gameObject.SetActive(false);
            if (impactSmoke != null) smokeTransform = impactSmoke.transform;
            if (impactEmbers != null) embersTransform = impactEmbers.transform;
            live = 0;
        }

        void Start() { CacheHouses(); }

        void CacheHouses()
        {
            housesCached = true;
            houseObjects.Clear();
            houseParts.Clear();
            List<MapObject> all = MapObject.All;
            for (int i = 0; i < all.Count; i++)
            {
                MapObject m = all[i];
                if (m == null || m.kind != MapObjectKind.House) continue;
                Collapsible c = m.GetComponent<Collapsible>();
                if (c == null) continue;
                houseObjects.Add(m);
                houseParts.Add(c);
            }
        }

        protected override void OnBegin()
        {
            if (!housesCached || houseObjects.Count == 0) CacheHouses();
            System.Random rng = G.Flow.Rng;
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            showerDir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));    // the whole shower streaks in from one side
            spawnTimer = firstDelay;
            spawnIndex = 0;
            aimedIndex = 0;
            ImpactCount = 0;
            if (impactSmoke != null && !impactSmoke.isPlaying) impactSmoke.Play(true);
            if (impactEmbers != null && !impactEmbers.isPlaying) impactEmbers.Play(true);
        }

        protected override void OnTick(float dt)
        {
            if (!wired) return;
            // Stop early enough that everything in the air has landed when the disaster ends.
            if (Remaining < telegraphTime + 0.15f) return;
            float rate = impactsPerSecond * Intensity;
            if (rate <= 0f) return;
            spawnTimer -= dt;
            int guard = 0;
            while (spawnTimer <= 0f && guard < 4)
            {
                guard++;
                float jitter = 0.55f + 0.9f * (float)G.Flow.Rng.NextDouble();   // averages 1
                spawnTimer += jitter / rate;
                Spawn();
            }
            if (spawnTimer < 0f) spawnTimer = 0f;
        }

        protected override void Update()
        {
            base.Update();
            if (live <= 0) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            for (int i = 0; i < meteors.Length; i++)
            {
                MeteorUnit u = meteors[i];
                if (u.phase == MeteorUnit.Idle) continue;
                u.timer += dt;
                if (u.phase == MeteorUnit.Falling)
                {
                    if (u.timer >= telegraphTime) Land(u);
                    else { WarnHouse(u); ShowFalling(u, dt); }
                }
                else ShowBlast(u);
            }
        }

        protected override void OnEnd()
        {
            if (!wired) return;
            // Normally nothing is left in the air (see OnTick). If the disaster is cut short, call the rocks off.
            for (int i = 0; i < meteors.Length; i++)
                if (meteors[i].phase == MeteorUnit.Falling)
                {
                    MeteorUnit u = meteors[i];
                    if (u.houseWarned && u.houseIndex >= 0 && u.houseIndex < houseParts.Count && houseParts[u.houseIndex] != null)
                        houseParts[u.houseIndex].CancelWarning();
                    Retire(u);
                }
        }

        /// <summary>
        /// A hit house comes down on everyone around it, not only inside the meteor's circle, so the whole footprint is
        /// marked while the rock is still falling. The warning is timed to run out just after the impact, which ends it.
        /// </summary>
        void WarnHouse(MeteorUnit u)
        {
            if (u.houseWarned || u.houseIndex < 0 || u.houseIndex >= houseParts.Count) return;
            if (u.timer < telegraphTime - Collapsible.WarningTime + 0.05f) return;
            u.houseWarned = true;
            Collapsible house = houseParts[u.houseIndex];
            if (house != null) house.Collapse(u.intensity);
        }

        protected override void OnRunReset()
        {
            if (wired)
                for (int i = 0; i < meteors.Length; i++)
                    if (meteors[i].phase != MeteorUnit.Idle) Retire(meteors[i]);
            live = 0;
            for (int i = 0; i < scorchMarks.Length; i++)
                if (scorchMarks[i] != null && scorchMarks[i].gameObject.activeSelf) scorchMarks[i].gameObject.SetActive(false);
            nextScorch = 0;
            ImpactCount = 0;
            if (impactSmoke != null) impactSmoke.Clear(true);
            if (impactEmbers != null) impactEmbers.Clear(true);
        }

        // ------------------------------------------------ spawning ------------------------------------------------

        MeteorUnit FreeUnit()
        {
            for (int i = 0; i < meteors.Length; i++)
                if (meteors[i].phase == MeteorUnit.Idle) return meteors[i];
            return null;
        }

        void Spawn()
        {
            System.Random rng = G.Flow.Rng;
            // Always four draws per meteor, so the run's random stream (Daily Run) does not depend on what the player does.
            float r0 = (float)rng.NextDouble(), r1 = (float)rng.NextDouble(), r2 = (float)rng.NextDouble(), r3 = (float)rng.NextDouble();
            spawnIndex++;

            MeteorUnit u = FreeUnit();
            if (u == null) return;      // pool exhausted at very high intensity: the rate tops out

            Region region = TargetRegion;
            IPlayer player = G.Player;
            float x, z;
            bool aimed = aimedEvery > 0 && spawnIndex % aimedEvery == 0 && player.Exists && player.IsAlive
                         && MeteorTornadoMath.DistanceToRegion(player.Position, region, regionInnerRadius, regionOuterRadius) <= nearRegionDistance;
            if (aimed)
            {
                aimedIndex++;
                Vector3 lead = player.Velocity;
                lead.y = 0f;
                lead = Vector3.ClampMagnitude(lead, 10f) * (telegraphTime * 0.9f);
                Vector3 centre = player.Position + lead;
                bool direct = directEvery > 0 && aimedIndex % directEvery == 0 && Elapsed > 2.5f && !player.Sheltered;
                float dist = direct ? r1 * blastRadius * 0.5f : Mathf.Lerp(aimMinDistance, aimMaxDistance, r1);
                float ang = r0 * Mathf.PI * 2f;
                x = centre.x + Mathf.Cos(ang) * dist;
                z = centre.z + Mathf.Sin(ang) * dist;
                // Never into the pit, never out to sea.
                float tr = RegionMap.Radius(x, z);
                float clamped = Mathf.Clamp(tr, RegionMap.PitRadius + 3f, RegionMap.CoastRadius - 4f);
                if (tr > 0.01f && clamped != tr) { x *= clamped / tr; z *= clamped / tr; }
            }
            else
            {
                float off = (r0 * 2f - 1f) * regionHalfAngle;
                float rr = Mathf.Sqrt(Mathf.Lerp(regionInnerRadius * regionInnerRadius, regionOuterRadius * regionOuterRadius, r1));
                Vector3 d = RegionMap.Direction(region, off);
                x = d.x * rr;
                z = d.z * rr;
            }

            ResolveSurface(u, x, z);

            u.phase = MeteorUnit.Falling;
            u.timer = 0f;
            u.intensity = Intensity;
            Vector3 side = Quaternion.AngleAxis((r2 * 2f - 1f) * 14f, Vector3.up) * showerDir;
            u.start = u.impactPoint + Vector3.up * dropHeight + side * (dropHeight * dropSlant);
            Vector3 axis = new Vector3(r3 - 0.5f, 0.35f, r2 - 0.5f);
            u.spinAxis = axis.normalized;
            u.spinSpeed = 240f + 300f * r3;

            u.gameObject.SetActive(true);
            u.telegraph.gameObject.SetActive(true);
            u.telegraph.SetPositionAndRotation(u.markPoint + u.markNormal * 0.14f, Quaternion.FromToRotation(Vector3.up, u.markNormal));
            float size = Mathf.Lerp(rockSizeMin, rockSizeMax, r3);
            u.rock.position = u.start;
            u.rock.localScale = new Vector3(size, size, size);
            u.rockRenderer.enabled = true;
            u.flashRenderer.enabled = false;
            u.shockwaveRenderer.enabled = false;
            u.trail.Clear(true);
            u.trail.Play(true);
            live++;
            ShowFalling(u, 0f);

            G.Audio.PlayAt(Sfx.MeteorWhistle, u.markPoint, aimed ? 1f : 0.7f);
        }

        /// <summary>Works out where the rock lands (roof, deck, ground or water) and where its ring is drawn.</summary>
        void ResolveSurface(MeteorUnit u, float x, float z)
        {
            float groundY = RegionMap.GroundHeight(x, z);
            Vector3 groundNormal = MeteorTornadoMath.GroundNormal(x, z);
            Vector3 from = new Vector3(x, 240f, z);
            RaycastHit hit;
            if (Physics.Raycast(from, Vector3.down, out hit, 300f, Layers.TerrainMask, QueryTriggerInteraction.Ignore))
            {
                groundY = hit.point.y;
                groundNormal = hit.normal;
            }

            // Roofs, decks and tunnels (mesh colliders) stop the rock. Tree trunks and boulders do not count.
            bool roof = false, flatRoof = false;
            float roofY = groundY;
            if (Physics.Raycast(from, Vector3.down, out hit, 300f, Layers.StructureMask, QueryTriggerInteraction.Ignore)
                && hit.point.y > groundY + 0.4f && hit.collider is MeshCollider)
            {
                roof = true;
                roofY = hit.point.y;
                flatRoof = hit.normal.y > 0.7f;
            }

            Vector3 ground = new Vector3(x, groundY, z);
            int house = FindHouse(x, z);
            if (house >= 0)
            {
                // The ring goes on the floor so whoever is hiding in the house sees it; the rock hits the roof.
                u.markPoint = ground;
                u.markNormal = groundNormal;
                u.impactPoint = roof ? new Vector3(x, roofY, z) : ground;
                u.leaveScorch = false;
            }
            else if (roof && flatRoof)
            {
                u.impactPoint = new Vector3(x, roofY, z);
                u.markPoint = u.impactPoint;
                u.markNormal = Vector3.up;
                u.leaveScorch = true;
            }
            else
            {
                u.impactPoint = ground;
                u.markPoint = ground;
                u.markNormal = groundNormal;
                u.leaveScorch = true;
            }
            u.houseIndex = house;
            u.houseWarned = false;

            // Ponds, the sea and flood water: it lands on the surface.
            u.onWater = false;
            float water = Hazards.WaterLevel;
            if (water > u.impactPoint.y + 0.3f)
            {
                u.impactPoint = new Vector3(x, water, z);
                u.markPoint = u.impactPoint;
                u.markNormal = Vector3.up;
                u.onWater = true;
                u.leaveScorch = false;
                u.houseIndex = -1;
            }
        }

        int FindHouse(float x, float z)
        {
            for (int i = 0; i < houseObjects.Count; i++)
            {
                MapObject m = houseObjects[i];
                if (m == null || m.destroyed) continue;
                Collapsible c = houseParts[i];
                if (c == null || !c.Standing) continue;
                if (c.InDangerZone(new Vector3(x, m.baseY + 1f, z), 0.5f)) return i;
            }
            return -1;
        }

        // ------------------------------------------------ per-frame visuals ------------------------------------------------

        void Tint(Renderer r, Color c, float alpha)
        {
            c.a *= alpha;
            block.SetColor(BaseColorId, c);
            r.SetPropertyBlock(block);
        }

        void ShowFalling(MeteorUnit u, float dt)
        {
            float k = Mathf.Clamp01(u.timer / telegraphTime);

            // The rock speeds up on the way down and arrives exactly when the inner ring closes.
            float e = k * (0.5f + 0.5f * k);
            u.rock.position = Vector3.LerpUnclamped(u.start, u.impactPoint, e);
            if (dt > 0f) u.rock.Rotate(u.spinAxis, u.spinSpeed * dt, Space.World);

            float appear = Mathf.Clamp01(u.timer / 0.15f);
            float pulse = 0.72f + 0.28f * Mathf.Sin(u.timer * (9f + 26f * k));     // flickers faster as it gets close
            float d = blastRadius * 2f;
            float outer = d * (0.85f + 0.15f * appear);
            u.outerRing.localScale = new Vector3(outer, 1f, outer);
            float inner = Mathf.Lerp(d, d * 0.06f, k);
            u.innerRing.localScale = new Vector3(inner, 1f, inner);
            u.wall.localScale = new Vector3(blastRadius, wallHeight * (0.6f + 0.4f * pulse), blastRadius);
            Tint(u.outerRingRenderer, telegraphColor, appear * pulse);
            Tint(u.innerRingRenderer, telegraphCoreColor, appear);
            Tint(u.wallRenderer, telegraphColor, appear * (0.30f + 0.50f * k));
        }

        void ShowBlast(MeteorUnit u)
        {
            float t = u.timer;

            float fk = Mathf.Clamp01(t / 0.22f);
            if (fk < 1f)
            {
                float s = Mathf.Lerp(2f, blastRadius * 2.2f, Mathf.Sqrt(fk));
                u.flash.localScale = new Vector3(s, s, s);
                Tint(u.flashRenderer, flashColor, (1f - fk) * (1f - fk));
            }
            else if (u.flashRenderer.enabled) u.flashRenderer.enabled = false;

            float sk = Mathf.Clamp01(t / 0.55f);
            if (sk < 1f)
            {
                float ease = 1f - (1f - sk) * (1f - sk);
                float s = Mathf.Lerp(blastRadius * 0.8f, blastRadius * 3.6f, ease);
                u.shockwave.localScale = new Vector3(s, 1f, s);
                Tint(u.shockwaveRenderer, flashColor, (1f - sk) * 0.9f);
            }
            else if (u.shockwaveRenderer.enabled) u.shockwaveRenderer.enabled = false;

            if (t >= blastFxTime) Retire(u);
        }

        void Retire(MeteorUnit u)
        {
            if (u.phase == MeteorUnit.Idle) return;
            u.phase = MeteorUnit.Idle;
            u.gameObject.SetActive(false);
            if (live > 0) live--;
        }

        // ------------------------------------------------ impact ------------------------------------------------

        void Land(MeteorUnit u)
        {
            Vector3 p = u.impactPoint;
            ImpactCount++;

            // visuals
            u.phase = MeteorUnit.Blast;
            u.timer = 0f;
            u.telegraph.gameObject.SetActive(false);
            u.rockRenderer.enabled = false;
            u.rock.position = p;
            u.trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            bool onRoof = u.houseIndex >= 0;
            Vector3 n = onRoof ? Vector3.up : u.markNormal;
            u.flash.position = p + n * 0.6f;
            u.flashRenderer.enabled = true;
            u.shockwave.SetPositionAndRotation(p + n * 0.22f, Quaternion.FromToRotation(Vector3.up, n));
            u.shockwaveRenderer.enabled = true;
            ShowBlast(u);
            Burst(p, n, u.onWater);
            if (u.leaveScorch) PlaceScorch(u.markPoint, u.markNormal);

            // sound
            G.Audio.PlayAt(Sfx.MeteorImpact, p, 1f);
            if (u.onWater) G.Audio.PlayAt(Hazards.WaterFrozen ? Sfx.IceCrack : Sfx.Splash, p, 0.8f);

            // the player
            IPlayer player = G.Player;
            if (player.Exists && player.IsAlive)
            {
                Vector3 pp = player.Position;
                float dx = pp.x - p.x, dz = pp.z - p.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                float dy = pp.y - p.y;

                if (d < shakeRange)
                {
                    float near = 1f - d / shakeRange;
                    player.Shake(0.25f + 2.75f * near * near, 0.25f + 0.35f * near);
                }

                // A roof blocks it. So does being on another level (on a tower deck above, under a deck below).
                if (!player.Sheltered && dy > -4.5f && dy < 5f)
                {
                    if (d < blastRadius)
                    {
                        float fall = Mathf.SmoothStep(1f, edgeDamageShare, Mathf.InverseLerp(1.5f, blastRadius, d));
                        player.Damage(new DamageInfo(damage * u.intensity * fall, DamageKind.Meteor, p));
                    }
                    float reach = blastRadius * 1.8f;
                    if (d < reach)
                    {
                        float push = 1f - d / reach;
                        Vector3 dir = d > 0.05f ? new Vector3(dx / d, 0f, dz / d) : new Vector3(-showerDir.x, 0f, -showerDir.z);
                        Vector3 shove = dir * (knockOut * push);
                        shove = MeteorTornadoMath.SafePush(pp, shove, RegionMap.RoadOuter + 3f, RegionMap.CoastRadius - 6f, true);
                        shove.y = knockUp * push;
                        IKnockback body = player as IKnockback;
                        if (body != null) body.AddImpulse(shove);
                    }
                }
            }

            // the map
            if (u.houseIndex >= 0 && u.houseIndex < houseParts.Count)
            {
                Collapsible house = houseParts[u.houseIndex];
                if (house != null && house.Standing) house.CollapseNow(u.intensity);
            }
            if (ComboRules.MeteorFire) FireDisaster.IgniteAround(p, igniteRadius);
        }

        void Burst(Vector3 p, Vector3 n, bool water)
        {
            Quaternion facing = Quaternion.FromToRotation(Vector3.forward, n);   // the emitters throw along their +Z
            if (impactSmoke != null && smokePerImpact > 0)
            {
                smokeTransform.SetPositionAndRotation(p + n * 0.5f, facing);
                if (water)
                {
                    var steam = new ParticleSystem.EmitParams();
                    steam.startColor = steamColor;
                    impactSmoke.Emit(steam, smokePerImpact);
                }
                else impactSmoke.Emit(smokePerImpact);
                if (impactFire != null && !water) impactFire.Emit(4);      // moves with the smoke, it is a child of it
            }
            if (impactEmbers != null && embersPerImpact > 0 && !water)
            {
                embersTransform.SetPositionAndRotation(p + n * 0.3f, facing);
                impactEmbers.Emit(embersPerImpact);
            }
        }

        void PlaceScorch(Vector3 p, Vector3 n)
        {
            if (scorchMarks.Length == 0) return;
            Transform t = scorchMarks[nextScorch];
            nextScorch = (nextScorch + 1) % scorchMarks.Length;     // oldest mark is reused first
            if (t == null) return;
            float size = Random.Range(scorchSizeMin, scorchSizeMax);
            t.SetPositionAndRotation(p + n * 0.07f,
                Quaternion.FromToRotation(Vector3.up, n) * Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up));
            t.localScale = new Vector3(size, 1f, size);
            if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
        }
    }
}
