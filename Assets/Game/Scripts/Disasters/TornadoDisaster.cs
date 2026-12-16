using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Teal potion: TORNADO for 28 s. A funnel forms where the potion lands and wanders through the target region.
    ///
    /// Rules
    /// - 2.5 s spawn telegraph: a swirling teal ring tightens onto the spot while the funnel builds. Harmless until it closes.
    /// - Movement: a wander path (G.Flow.Rng) mixed with a slow pursuit of the player, at 7 m/s x sqrt(intensity) but
    ///   never above the player's walking speed (6 m/s) until intensity passes 2. It stays between r 34 and r 150 and
    ///   is steered back into its wedge when it strays.
    /// - Pull: inside 35 m (x1.5 over flood water, ComboRules.TornadoFlood) the player is dragged towards it, harder
    ///   the closer they are, through IKnockback.AddImpulse(acceleration * dt).
    /// - Catch: inside 6 m the player is flung up and out, takes 35 x intensity damage and cannot be caught again for 2.5 s.
    /// - SHELTER BREAKS IT: no pull and no catch while G.Player.Sheltered, and no pull while a Structure collider is
    ///   between the funnel and the player's chest. Hiding behind a wall works.
    /// - It uproots Burnable trees within 5 m: they tip over and count as destroyed until the next run.
    /// - Fairness: a pull or fling is never allowed to push the player into the potion pit or out to sea.
    /// - The last 3 s it winds down: the funnel lifts off, the pull fades, nothing is caught.
    ///
    /// The funnel is the user's ToonTornadoEfc prefab, placed (and sized) by DisastersDPart, plus a dust ring, flying
    /// debris, a ground shadow and the telegraph rings. Nothing is created at runtime.
    /// </summary>
    public class TornadoDisaster : Disaster
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        const int MaxFalling = 16;

        public override PotionType Type { get { return PotionType.Teal; } }
        public override float Duration { get { return 28f; } }

        [Header("Rules")]
        public float telegraphTime = 2.5f;
        [Tooltip("Travel speed at intensity 1, multiplied by sqrt(intensity).")] public float baseSpeed = 7f;
        [Tooltip("The funnel is never faster than this...")] public float playerWalkSpeed = 6f;
        [Tooltip("...until the intensity passes this.")] public float fastAboveIntensity = 2f;
        public float spinUpTime = 2f;
        public float pullRadius = 35f;
        [Tooltip("Pull radius multiplier while the flood combo is on.")] public float floodPullMul = 1.5f;
        [Tooltip("Pull in m/s^2 right at the core. It falls to zero at the pull radius.")] public float pullAccel = 32f;
        public float catchRadius = 6f;
        [Tooltip("Damage of a catch at intensity 1.")] public float catchDamage = 35f;
        public float flingOut = 14f;
        public float flingUp = 16f;
        public float catchImmunity = 2.5f;
        public float uprootRadius = 5f;
        public float tipAngle = 80f;
        public float tipTime = 0.6f;
        public float minRadius = 34f;
        public float maxRadius = 150f;
        [Tooltip("Degrees from the region's centre line at which it starts turning back.")] public float wedgeHalfAngle = 32f;
        [Range(0f, 1f)] public float pursuitWeight = 0.4f;
        public float pursuitRange = 90f;
        public float turnRateDeg = 70f;
        [Tooltip("Seconds before the end at which the funnel stops forming and the pull starts to fade.")] public float fadeOutTime = 3f;
        [Tooltip("How high the funnel reaches: players above it are out of its grip.")] public float funnelHeight = 45f;

        [Header("Look")]
        public float maxLeanDeg = 14f;
        public float telegraphStartRadius = 18f;
        public Color telegraphColor = new Color(0.10f, 0.92f, 0.84f, 1f);
        public Color shadowColor = new Color(0f, 0f, 0f, 0.5f);
        [Tooltip("Seconds the rig stays on after the end so the last puffs can fade.")] public float lingerTime = 5f;
        [Tooltip("The wind loop is silent beyond this distance (a faint rumble carries everywhere while it is active).")] public float audibleRange = 150f;

        [Header("Scene objects (made by DisastersDPart)")]
        public GameObject rig;
        public Transform funnelLean;
        public ParticleSystem funnel;
        public ParticleSystem dustRing;
        public ParticleSystem debris;
        public Transform shadow;
        public Renderer shadowRenderer;
        public GameObject telegraph;
        public Transform ringA;
        public Renderer ringARenderer;
        public Transform ringB;
        public Renderer ringBRenderer;
        public Transform ringWall;
        public Renderer ringWallRenderer;

        /// <summary>Where the funnel touches the ground.</summary>
        public Vector3 FunnelPosition { get { return pos; } }
        /// <summary>True while it pulls and catches (after the telegraph, before the wind-down).</summary>
        public bool Dangerous { get; private set; }
        /// <summary>Trees it has knocked over this run.</summary>
        public int UprootedCount { get { return tipped.Count; } }

        // tree cache (built once: the map never changes its objects, only their state)
        MapObject[] trees = new MapObject[0];
        Transform[] treeTransforms = new Transform[0];
        Vector3[] treePositions = new Vector3[0];
        Quaternion[] treeRotations = new Quaternion[0];
        bool[] treeTipped = new bool[0];
        bool treesCached;
        readonly List<int> tipped = new List<int>(64);
        readonly int[] fallTree = new int[MaxFalling];
        readonly float[] fallClock = new float[MaxFalling];
        readonly Vector3[] fallAxis = new Vector3[MaxFalling];
        int fallCount;

        MaterialPropertyBlock block;
        Transform rigTransform, telegraphTransform;
        bool wired;

        Vector3 pos;
        Vector3 heading = Vector3.forward;
        float headingDeg;
        float speedNow;
        Vector3 waypoint;
        float waypointTimer;
        float lean;
        float immunity;
        float losTimer, uprootTimer, audioTimer, shakeTimer;
        bool losBlocked;
        float lastVolume;
        bool telegraphOn, spinning, funnelStopped;
        float linger;

        // ------------------------------------------------ lifecycle ------------------------------------------------

        protected override void Awake()
        {
            base.Awake();
            block = new MaterialPropertyBlock();
            wired = rig != null && funnelLean != null && shadow != null && shadowRenderer != null && telegraph != null
                    && ringA != null && ringARenderer != null && ringB != null && ringBRenderer != null
                    && ringWall != null && ringWallRenderer != null;
            if (!wired)
            {
                Debug.LogWarning("[PG] TornadoDisaster is not wired. Run Tools > Potion Giant > Build Scenes.");
                return;
            }
            rigTransform = rig.transform;
            telegraphTransform = telegraph.transform;
            if (rig.activeSelf) rig.SetActive(false);
            if (telegraph.activeSelf) telegraph.SetActive(false);
        }

        void Start() { CacheTrees(); }

        void CacheTrees()
        {
            treesCached = true;
            List<MapObject> all = MapObject.All;
            var found = new List<MapObject>(200);
            for (int i = 0; i < all.Count; i++)
            {
                MapObject m = all[i];
                if (m == null || !m.IsTreeLike) continue;
                if (m.GetComponent<Burnable>() == null) continue;
                found.Add(m);
            }
            int n = found.Count;
            trees = found.ToArray();
            treeTransforms = new Transform[n];
            treePositions = new Vector3[n];
            treeRotations = new Quaternion[n];
            treeTipped = new bool[n];
            for (int i = 0; i < n; i++)
            {
                Transform t = trees[i].transform;
                treeTransforms[i] = t;
                treePositions[i] = t.position;
                treeRotations[i] = t.rotation;
            }
            tipped.Clear();
            fallCount = 0;
        }

        protected override void OnBegin()
        {
            if (!wired) return;
            if (!treesCached || (trees.Length == 0 && tipped.Count == 0)) CacheTrees();

            // Start where the potion landed, kept inside the band the funnel is allowed in.
            Vector3 p = Impact;
            float r = RegionMap.Radius(p.x, p.z);
            if (r < 0.01f)
            {
                p = RegionMap.Point(TargetRegion, 80f);
                r = 80f;
            }
            float cr = Mathf.Clamp(r, minRadius + 2f, maxRadius - 2f);
            p.x *= cr / r;
            p.z *= cr / r;
            p.y = SurfaceY(p.x, p.z);
            pos = p;

            speedNow = 0f;
            lean = 0f;
            immunity = 0f;
            losTimer = 0f;
            losBlocked = false;
            uprootTimer = 0f;
            audioTimer = 0f;
            shakeTimer = 0f;
            lastVolume = 0f;
            linger = 0f;
            spinning = false;
            funnelStopped = false;
            Dangerous = false;

            PickWaypoint();
            float wx = waypoint.x - pos.x, wz = waypoint.z - pos.z;
            headingDeg = Mathf.Atan2(wx, wz) * Mathf.Rad2Deg;
            float hr = headingDeg * Mathf.Deg2Rad;
            heading = new Vector3(Mathf.Sin(hr), 0f, Mathf.Cos(hr));

            rigTransform.position = pos;
            funnelLean.localRotation = Quaternion.identity;
            rig.SetActive(true);
            if (funnel != null) { funnel.Clear(true); funnel.Play(true); }     // it grows during the telegraph
            if (dustRing != null) { dustRing.Clear(true); dustRing.Play(true); }
            if (debris != null) { debris.Clear(true); debris.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
            Tint(shadowRenderer, shadowColor, 0f);

            Vector3 n = GroundNormalAt(pos);
            telegraphTransform.SetPositionAndRotation(pos + n * 0.18f, Quaternion.FromToRotation(Vector3.up, n));
            telegraph.SetActive(true);
            telegraphOn = true;
            ShowTelegraph(0f, 1f);
        }

        protected override void OnTick(float dt)
        {
            if (!wired) return;
            float t = Elapsed;
            float remaining = Duration - t;
            bool forming = t < telegraphTime;

            // 1 while it is at full strength, fading to 0 during the wind-down.
            float power = forming ? 0f : Mathf.Clamp01((remaining - fadeOutTime * 0.4f) / (fadeOutTime * 0.6f));
            Dangerous = power > 0.75f;

            if (telegraphOn)
            {
                if (forming) ShowTelegraph(t, 1f);
                else
                {
                    float fade = 1f - (t - telegraphTime) / 0.35f;
                    if (fade <= 0f) { telegraph.SetActive(false); telegraphOn = false; }
                    else ShowTelegraph(telegraphTime, fade);
                }
            }

            if (!forming)
            {
                if (!spinning)
                {
                    spinning = true;
                    if (debris != null) debris.Play(true);
                }
                Steer(dt, remaining);
            }
            if (!funnelStopped && remaining <= fadeOutTime) StopFunnel();

            PlaceRig(dt, t, remaining);

            if (immunity > 0f) immunity -= dt;
            if (power > 0f) Affect(dt, power);

            if (Dangerous)
            {
                uprootTimer -= dt;
                if (uprootTimer <= 0f) { uprootTimer = 0.2f; Uproot(); }
            }

            audioTimer -= dt;
            if (audioTimer <= 0f)
            {
                audioTimer = 0.12f;
                float strength = forming ? 0.5f * t / telegraphTime : Mathf.Clamp01(remaining / fadeOutTime);
                UpdateAudio(strength);
            }
        }

        protected override void Update()
        {
            base.Update();
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (fallCount > 0) AnimateFalling(dt);
            if (linger > 0f)
            {
                linger -= dt;
                if (linger <= 0f && !Running && wired) rig.SetActive(false);
            }
        }

        protected override void OnEnd()
        {
            Dangerous = false;
            if (lastVolume > 0f) { lastVolume = 0f; G.Audio.SetLoop(LoopSfx.Tornado, 0f); }
            if (!wired) return;
            if (!funnelStopped) StopFunnel();
            if (telegraphOn) { telegraph.SetActive(false); telegraphOn = false; }
            Tint(shadowRenderer, shadowColor, 0f);
            linger = lingerTime;        // the puffs already in the air finish rising and fade
        }

        protected override void OnRunReset()
        {
            // Stand the trees back up.
            for (int n = 0; n < tipped.Count; n++)
            {
                int i = tipped[n];
                treeTipped[i] = false;
                if (treeTransforms[i] != null) treeTransforms[i].rotation = treeRotations[i];
                if (trees[i] != null) trees[i].destroyed = false;
            }
            tipped.Clear();
            fallCount = 0;
            linger = 0f;
            Dangerous = false;
            if (!wired) return;
            if (funnel != null) funnel.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (dustRing != null) dustRing.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (debris != null) debris.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            telegraph.SetActive(false);
            telegraphOn = false;
            rig.SetActive(false);
        }

        // ------------------------------------------------ movement ------------------------------------------------

        static float SurfaceY(float x, float z)
        {
            return Mathf.Max(RegionMap.GroundHeight(x, z), Hazards.WaterLevel);
        }

        static Vector3 GroundNormalAt(Vector3 p)
        {
            // Flat on water (ponds, flood), tilted with the slope on land.
            return p.y <= Hazards.WaterLevel + 0.05f ? Vector3.up : MeteorTornadoMath.GroundNormal(p.x, p.z);
        }

        float TopSpeed()
        {
            float intensity = Mathf.Max(0.01f, Intensity);
            float s = baseSpeed * Mathf.Sqrt(intensity);
            if (intensity <= fastAboveIntensity && s > playerWalkSpeed) s = playerWalkSpeed;
            return s;
        }

        void PickWaypoint()
        {
            System.Random rng = G.Flow.Rng;
            waypoint = RegionMap.RandomPoint(TargetRegion, rng, minRadius + 10f, maxRadius - 12f, 28f);
            waypointTimer = 3.5f + 3.5f * (float)rng.NextDouble();
        }

        void Steer(float dt, float remaining)
        {
            float wind = Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(remaining / fadeOutTime));
            float ramp = Mathf.Clamp01((Elapsed - telegraphTime) / Mathf.Max(0.01f, spinUpTime));
            speedNow = Mathf.MoveTowards(speedNow, TopSpeed() * ramp * wind, 6f * dt);

            // 1. the wander path
            waypointTimer -= dt;
            float wx = waypoint.x - pos.x, wz = waypoint.z - pos.z;
            if (waypointTimer <= 0f || wx * wx + wz * wz < 64f)
            {
                PickWaypoint();
                wx = waypoint.x - pos.x;
                wz = waypoint.z - pos.z;
            }
            float wl = Mathf.Sqrt(wx * wx + wz * wz);
            float dxWant = wl > 0.01f ? wx / wl : heading.x;
            float dzWant = wl > 0.01f ? wz / wl : heading.z;

            // 2. a slow pursuit of a player who is out in the open, in or near the region
            IPlayer player = G.Player;
            if (pursuitWeight > 0f && player.Exists && player.IsAlive && !player.Sheltered)
            {
                Vector3 pp = player.Position;
                float px = pp.x - pos.x, pz = pp.z - pos.z;
                float pd = Mathf.Sqrt(px * px + pz * pz);
                if (pd > 1f && pd < pursuitRange && MeteorTornadoMath.DistanceToRegion(pp, TargetRegion, minRadius, maxRadius) < 25f)
                {
                    float w = pursuitWeight;
                    dxWant = dxWant * (1f - w) + px / pd * w;
                    dzWant = dzWant * (1f - w) + pz / pd * w;
                }
            }

            // 3. mostly inside the region: turn back when it strays past the wedge or towards the pit / the coast
            float r = RegionMap.Radius(pos.x, pos.z);
            float off = MeteorTornadoMath.OffsetDeg(pos, TargetRegion);
            float stray = (Mathf.Abs(off) - wedgeHalfAngle) / 8f;
            stray = Mathf.Max(stray, (minRadius + 6f - r) / 6f);
            stray = Mathf.Max(stray, (r - (maxRadius - 6f)) / 6f);
            if (stray > 0f)
            {
                stray = Mathf.Clamp01(stray);
                Vector3 home = RegionMap.Direction(TargetRegion, Mathf.Clamp(off, -22f, 22f)) * Mathf.Clamp(r, minRadius + 20f, maxRadius - 20f);
                float hx = home.x - pos.x, hz = home.z - pos.z;
                float hd = Mathf.Sqrt(hx * hx + hz * hz);
                if (hd > 0.01f)
                {
                    dxWant = Mathf.Lerp(dxWant, hx / hd, stray);
                    dzWant = Mathf.Lerp(dzWant, hz / hd, stray);
                }
            }

            if (dxWant * dxWant + dzWant * dzWant > 0.0001f)
            {
                float want = Mathf.Atan2(dxWant, dzWant) * Mathf.Rad2Deg;
                headingDeg = Mathf.MoveTowardsAngle(headingDeg, want, turnRateDeg * dt);
                float hr = headingDeg * Mathf.Deg2Rad;
                heading = new Vector3(Mathf.Sin(hr), 0f, Mathf.Cos(hr));
            }

            pos.x += heading.x * speedNow * dt;
            pos.z += heading.z * speedNow * dt;
            r = RegionMap.Radius(pos.x, pos.z);
            float cr = Mathf.Clamp(r, minRadius, maxRadius);
            if (r > 0.01f && cr != r)
            {
                pos.x *= cr / r;
                pos.z *= cr / r;
            }
            pos.y = Mathf.MoveTowards(pos.y, SurfaceY(pos.x, pos.z), 14f * dt);
        }

        // ------------------------------------------------ visuals ------------------------------------------------

        void Tint(Renderer r, Color c, float alpha)
        {
            c.a *= alpha;
            block.SetColor(BaseColorId, c);
            r.SetPropertyBlock(block);
        }

        void ShowTelegraph(float t, float fade)
        {
            float k = Mathf.Clamp01(t / telegraphTime);
            float e = k * k * (3f - 2f * k);
            float radius = Mathf.Lerp(telegraphStartRadius, catchRadius, e);
            float d = radius * 2f;
            ringA.localScale = new Vector3(d, 1f, d);
            ringA.localRotation = Quaternion.AngleAxis(t * (140f + 260f * k), Vector3.up);
            ringB.localScale = new Vector3(d * 1.25f, 1f, d * 1.25f);
            ringB.localRotation = Quaternion.AngleAxis(-t * 110f, Vector3.up);
            ringWall.localScale = new Vector3(radius, 1.2f + 2.4f * k, radius);
            float a = Mathf.Clamp01(t / 0.25f) * fade;
            Tint(ringARenderer, telegraphColor, a * (0.6f + 0.4f * k));
            Tint(ringBRenderer, telegraphColor, a * 0.45f);
            Tint(ringWallRenderer, telegraphColor, a * (0.3f + 0.5f * k));
        }

        void PlaceRig(float dt, float t, float remaining)
        {
            rigTransform.position = pos;

            // Lean into the direction of travel, with a slow sway so it never looks rigid.
            float top = Mathf.Max(0.1f, TopSpeed());
            float wantLean = maxLeanDeg * Mathf.Clamp01(speedNow / top);
            lean = Mathf.Lerp(lean, wantLean, 1f - Mathf.Exp(-3f * dt));
            Vector3 axis = new Vector3(heading.z, 0f, -heading.x);              // cross(up, heading)
            funnelLean.localRotation = Quaternion.AngleAxis(lean, axis) * Quaternion.AngleAxis(Mathf.Sin(t * 1.7f) * 2.5f, heading);

            Vector3 n = GroundNormalAt(pos);
            shadow.SetPositionAndRotation(pos + n * 0.15f, Quaternion.FromToRotation(Vector3.up, n));
            Tint(shadowRenderer, shadowColor, Mathf.Clamp01(t / 3f) * Mathf.Clamp01(remaining / 2f));
        }

        void StopFunnel()
        {
            funnelStopped = true;
            if (funnel != null) funnel.Stop(true, ParticleSystemStopBehavior.StopEmitting);     // it lifts off the ground
            if (dustRing != null) dustRing.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (debris != null) debris.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        void UpdateAudio(float strength)
        {
            Vector3 e = G.Player.EyePosition;
            float dx = e.x - pos.x, dz = e.z - pos.z;
            float near = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dz * dz) / Mathf.Max(1f, audibleRange));
            float vol = Mathf.Clamp01(strength) * (0.08f + 0.92f * near * near);
            if (Mathf.Abs(vol - lastVolume) < 0.02f && !(vol <= 0f && lastVolume > 0f)) return;
            lastVolume = vol;
            G.Audio.SetLoop(LoopSfx.Tornado, vol);
        }

        // ------------------------------------------------ the player ------------------------------------------------

        void Affect(float dt, float power)
        {
            IPlayer player = G.Player;
            if (!player.Exists || !player.IsAlive) return;
            Vector3 pp = player.Position;
            float dx = pos.x - pp.x, dz = pos.z - pp.z;                     // from the player to the funnel
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            float radius = pullRadius * (ComboRules.TornadoFlood ? floodPullMul : 1f);
            if (d >= radius) return;
            float dy = pp.y - pos.y;
            if (dy < -8f || dy > funnelHeight) return;                      // under a cliff edge, or above the funnel
            if (player.Sheltered) return;                                   // shelter breaks it

            shakeTimer -= dt;
            if (shakeTimer <= 0f && d < 24f)
            {
                shakeTimer = 0.25f;
                player.Shake(0.2f + 0.9f * (1f - d / 24f) * power, 0.3f);
            }

            if (d < catchRadius && immunity <= 0f && power > 0.75f)
            {
                Catch(player, pp, dx, dz, d);
                return;
            }

            // Line of sight at chest height, a few times a second: a wall between you and the funnel stops the pull.
            losTimer -= dt;
            if (losTimer <= 0f)
            {
                losTimer = 0.15f;
                float chestY = pp.y + 1.2f;
                Vector3 a = new Vector3(pos.x, Mathf.Clamp(chestY, pos.y + 1.5f, pos.y + funnelHeight), pos.z);
                Vector3 b = new Vector3(pp.x, chestY, pp.z);
                losBlocked = Physics.Linecast(a, b, Layers.StructureMask, QueryTriggerInteraction.Ignore);
            }
            if (losBlocked) return;

            float k = 1f - d / radius;
            float accel = pullAccel * k * Mathf.Sqrt(k) * power;
            if (immunity > 0f) accel *= 0.4f;                               // a moment to get clear after a fling
            float inv = d > 0.01f ? 1f / d : 0f;
            float ix = dx * inv, iz = dz * inv;                             // inward
            Vector3 pull = new Vector3(ix * 0.92f - iz * 0.3f, 0f, iz * 0.92f + ix * 0.3f) * (accel * dt);   // inward plus a little swirl, the way the funnel spins
            pull = MeteorTornadoMath.SafePush(pp, pull, RegionMap.RoadOuter + 3f, RegionMap.RegionOuter + 4f, false);
            IKnockback body = player as IKnockback;
            if (body != null) body.AddImpulse(pull);
        }

        void Catch(IPlayer player, Vector3 pp, float dx, float dz, float d)
        {
            immunity = catchImmunity;
            // Out of the funnel, swung round with the spin.
            Vector3 dir = d > 0.3f ? new Vector3(-dx / d, 0f, -dz / d) : new Vector3(heading.z, 0f, -heading.x);
            dir = Quaternion.AngleAxis(35f, Vector3.up) * dir;
            Vector3 fling = MeteorTornadoMath.SafePush(pp, dir * flingOut, 55f, RegionMap.RegionOuter - 14f, true);
            fling.y = flingUp;
            IKnockback body = player as IKnockback;
            if (body != null) body.AddImpulse(fling);
            player.Shake(2.6f, 0.6f);
            G.Audio.Play(Sfx.TornadoFling);
            player.Damage(new DamageInfo(catchDamage * Intensity, DamageKind.Tornado, pos));
        }

        // ------------------------------------------------ trees ------------------------------------------------

        void Uproot()
        {
            float r2 = uprootRadius * uprootRadius;
            for (int i = 0; i < trees.Length; i++)
            {
                if (treeTipped[i]) continue;
                Vector3 c = treePositions[i];
                float dx = c.x - pos.x, dz = c.z - pos.z;
                if (dx * dx + dz * dz > r2) continue;
                MapObject m = trees[i];
                if (m == null || m.destroyed) continue;                    // already burnt down
                if (Mathf.Abs(c.y - pos.y) > 12f) continue;
                if (fallCount >= MaxFalling) return;

                m.destroyed = true;
                treeTipped[i] = true;
                tipped.Add(i);
                // It falls away from the funnel, dragged round a little by the spin.
                float len = Mathf.Sqrt(dx * dx + dz * dz);
                float fx = len > 0.1f ? dx / len : heading.x, fz = len > 0.1f ? dz / len : heading.z;
                float sx = fx + fz * 0.5f, sz = fz - fx * 0.5f;
                float sl = Mathf.Sqrt(sx * sx + sz * sz);
                sx /= sl;
                sz /= sl;
                fallTree[fallCount] = i;
                fallClock[fallCount] = 0f;
                fallAxis[fallCount] = new Vector3(sz, 0f, -sx);             // cross(up, fall direction)
                fallCount++;
                G.Audio.PlayAt(Sfx.Collapse, c, 0.35f);
            }
        }

        void AnimateFalling(float dt)
        {
            for (int j = fallCount - 1; j >= 0; j--)
            {
                fallClock[j] += dt;
                float k = Mathf.Clamp01(fallClock[j] / Mathf.Max(0.01f, tipTime));
                int i = fallTree[j];
                Transform t = treeTransforms[i];
                if (t != null) t.rotation = Quaternion.AngleAxis(tipAngle * k * k, fallAxis[j]) * treeRotations[i];
                if (k >= 1f)
                {
                    fallCount--;
                    fallTree[j] = fallTree[fallCount];
                    fallClock[j] = fallClock[fallCount];
                    fallAxis[j] = fallAxis[fallCount];
                }
            }
        }
    }
}
