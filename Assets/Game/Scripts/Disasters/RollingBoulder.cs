using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// A cliff boulder a quake can shake loose. StartRolling() makes it wobble out of the ground for a moment (the
    /// telegraph), then roll downhill towards the island centre following the RegionMap height gradient, with no
    /// physics simulation. Touching it while it moves costs 25 x intensity (DamageKind.Boulder) and knocks the player
    /// back. It steers around refuges, trees and buildings, stops where the slope flattens (the ring road) or after
    /// 12 s, and stays there as a solid rock until GameEvents.RunReset puts it back.
    /// </summary>
    [RequireComponent(typeof(MapObject))]
    [DisallowMultipleComponent]
    public class RollingBoulder : MonoBehaviour
    {
        public const float BaseDamage = 25f;
        /// <summary>Contact radius is the footprint radius plus this.</summary>
        public const float ContactMargin = 0.6f;
        public const float MaxRollTime = 12f;
        /// <summary>Seconds the boulder shakes loose before it moves.</summary>
        public const float WobbleTime = 0.9f;
        const float MaxSpeed = 13f;
        const float HurtSpeed = 1.5f;

        /// <summary>Every enabled RollingBoulder in the scene.</summary>
        public static readonly List<RollingBoulder> All = new List<RollingBoulder>(48);

        enum Phase { Idle, Wobble, Rolling, Settling, Stopped }

        // Things a rolling boulder goes around instead of through (refuges above all: they must stay safe).
        static readonly List<MapObject> blockers = new List<MapObject>(320);
        static bool blockersReady;

        MapObject map;
        Collider[] colliders = new Collider[0];
        bool[] colliderWasEnabled = new bool[0];
        bool collidersOff, solidPending, calm;

        Vector3 baseLocalPos;
        Quaternion baseLocalRot = Quaternion.identity;
        float baseTopY, baseBaseY;
        float radius = 1f, rollRadius = 0.8f;

        Phase phase = Phase.Idle;
        Phase phaseBeforeWobble = Phase.Idle;
        Vector3 wobbleFrom;
        Quaternion wobbleRot = Quaternion.identity;
        Vector3 vel;
        float timer, strength = 1f, hitCooldown, dustTimer, rolled, seed, sideBias = 1f;

        public MapObject Map { get { return map; } }
        /// <summary>Footprint radius in metres (contact radius is this + ContactMargin).</summary>
        public float Radius { get { return radius; } }
        /// <summary>True from the first wobble until it has come to rest.</summary>
        public bool IsRolling { get { return phase == Phase.Wobble || phase == Phase.Rolling || phase == Phase.Settling; } }
        /// <summary>True once it has left its original spot this run.</summary>
        public bool HasRolled { get { return phase == Phase.Rolling || phase == Phase.Settling || phase == Phase.Stopped; } }
        /// <summary>Current speed in m/s (0 unless rolling).</summary>
        public float Speed { get { return phase == Phase.Rolling || phase == Phase.Settling ? vel.magnitude : 0f; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            blockers.Clear();
            blockersReady = false;
        }

        /// <summary>Collects the solid map objects boulders steer around. Called when a quake begins (and lazily otherwise).</summary>
        public static void RebuildBlockers()
        {
            blockers.Clear();
            List<MapObject> all = MapObject.All;
            for (int i = 0; i < all.Count; i++)
            {
                MapObject m = all[i];
                if (m == null) continue;
                switch (m.kind)
                {
                    case MapObjectKind.LookoutTower:
                    case MapObjectKind.StoneShelter:
                    case MapObjectKind.StoneCircle:
                    case MapObjectKind.Tree:
                    case MapObjectKind.Pine:
                    case MapObjectKind.DeadTree:
                    case MapObjectKind.House:
                    case MapObjectKind.ClockTower:
                    case MapObjectKind.RuinTunnel:
                    case MapObjectKind.RuinArch:
                    case MapObjectKind.RuinWall:
                    case MapObjectKind.RuinPillar:
                        blockers.Add(m);
                        break;
                }
            }
            blockersReady = true;
        }

        void Awake()
        {
            map = GetComponent<MapObject>();
            Transform t = transform;
            baseLocalPos = t.localPosition;
            baseLocalRot = t.localRotation;
            colliders = GetComponentsInChildren<Collider>(true);
            colliderWasEnabled = new bool[colliders.Length];
            radius = map != null ? Mathf.Max(0.5f, map.footprintRadius) : 1.5f;
            rollRadius = radius * 0.72f;        // the rocks are squashed spheres: this keeps them looking like they touch the ground
            baseTopY = map != null ? map.topY : t.position.y + rollRadius;
            baseBaseY = map != null ? map.baseY : t.position.y - rollRadius;
            Vector3 p = t.position;
            seed = Mathf.Repeat(p.x * 12.9898f + p.z * 78.233f, 6.2831f);
            sideBias = seed > 3.1416f ? 1f : -1f;
        }

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            GameEvents.RunReset += ResetState;
        }

        void OnDisable()
        {
            All.Remove(this);
            GameEvents.RunReset -= ResetState;
        }

        // ------------------------------------------------ public API ------------------------------------------------

        /// <summary>Shake loose and roll downhill. intensity scales the contact damage (25 x intensity). Ignored while already moving.</summary>
        public void StartRolling(float intensity)
        {
            if (IsRolling || !isActiveAndEnabled) return;
            if (map != null && map.destroyed) return;
            if (!blockersReady) RebuildBlockers();
            strength = Mathf.Max(0.1f, intensity);
            phaseBeforeWobble = phase;
            wobbleFrom = transform.position;
            wobbleRot = transform.rotation;
            phase = Phase.Wobble;
            timer = 0f;
            dustTimer = 0f;
            hitCooldown = 0f;
            calm = false;
            vel = Vector3.zero;
        }

        /// <summary>The quake is over: a rolling boulder brakes to a stop where it is, one that was still shaking loose stays put.</summary>
        public void Settle()
        {
            if (phase == Phase.Wobble)
            {
                transform.SetPositionAndRotation(wobbleFrom, wobbleRot);
                phase = phaseBeforeWobble;
            }
            else if (phase == Phase.Rolling) phase = Phase.Settling;
            calm = true;        // the disaster is over: whatever is still coasting to a stop no longer hurts
        }

        /// <summary>Back to its original spot, solid and still.</summary>
        public void ResetState()
        {
            Transform t = transform;
            t.localPosition = baseLocalPos;
            t.localRotation = baseLocalRot;
            SetSolid(true);
            solidPending = false;
            if (map != null)
            {
                map.topY = baseTopY;
                map.baseY = baseBaseY;
            }
            phase = Phase.Idle;
            calm = false;
            vel = Vector3.zero;
            timer = 0f;
            rolled = 0f;
            blockersReady = false;      // destroyed flags and poses change with the reset: rebuild on next use
        }

        // ------------------------------------------------ internals ------------------------------------------------

        void SetSolid(bool solid)
        {
            if (solid)
            {
                if (!collidersOff) return;
                for (int i = 0; i < colliders.Length; i++)
                    if (colliders[i] != null && colliderWasEnabled[i]) colliders[i].enabled = true;
                collidersOff = false;
            }
            else
            {
                if (collidersOff) return;
                for (int i = 0; i < colliders.Length; i++)
                {
                    Collider c = colliders[i];
                    colliderWasEnabled[i] = c != null && c.enabled;
                    if (c != null) c.enabled = false;
                }
                collidersOff = true;
            }
        }

        void Update()
        {
            if (phase == Phase.Idle) return;
            if (phase == Phase.Stopped)
            {
                if (solidPending) TrySolidify();
                return;
            }
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (dt > 0.05f) dt = 0.05f;
            timer += dt;
            if (phase == Phase.Wobble) TickWobble(dt);
            else TickRoll(dt);
        }

        void TickWobble(float dt)
        {
            float k = Mathf.Clamp01(timer / WobbleTime);
            float ground = RegionMap.GroundHeight(wobbleFrom.x, wobbleFrom.z);
            float y = Mathf.Lerp(wobbleFrom.y, Mathf.Max(wobbleFrom.y, ground + rollRadius), k * k);
            float tt = timer * 36f + seed;
            float amp = 0.04f + 0.08f * k;
            Quaternion rock = Quaternion.Euler(Mathf.Sin(tt * 0.9f) * 5f * k, 0f, Mathf.Cos(tt * 1.1f) * 5f * k);
            transform.SetPositionAndRotation(
                new Vector3(wobbleFrom.x + Mathf.Sin(tt) * amp, y, wobbleFrom.z + Mathf.Cos(tt * 1.37f) * amp),
                rock * wobbleRot);

            dustTimer -= dt;
            if (dustTimer <= 0f)
            {
                dustTimer = 0.16f;
                EmitDust(new Vector3(wobbleFrom.x, ground, wobbleFrom.z), Vector3.zero, 0.8f);
            }
            if (k >= 1f) BeginRoll();
        }

        void BeginRoll()
        {
            Vector3 p = transform.position;
            float r = RegionMap.Radius(p.x, p.z);
            // Already at the bottom (rolled in an earlier quake): it only rocked in place.
            if (r <= RegionMap.RoadOuter + 2f)
            {
                transform.SetPositionAndRotation(wobbleFrom, wobbleRot);
                phase = phaseBeforeWobble;
                return;
            }
            SetSolid(false);        // while it moves it is a hazard handled by the rules below, not a wall the player can snag on
            phase = Phase.Rolling;
            timer = 0f;
            rolled = 0f;
            vel = new Vector3(-p.x / r, 0f, -p.z / r) * 1.5f;
            G.Audio.PlayAt(Sfx.BoulderRoll, p, 1f);
        }

        void TickRoll(float dt)
        {
            Vector3 p = transform.position;
            float r = RegionMap.Radius(p.x, p.z);
            bool settling = phase == Phase.Settling;
            bool onRoad = r <= RegionMap.RoadOuter + 1.5f;

            // Downhill pull from the height field, plus a nudge towards the island centre so rocks on the flat plateau get going.
            const float h = 1.5f;
            float gx = (RegionMap.GroundHeight(p.x + h, p.z) - RegionMap.GroundHeight(p.x - h, p.z)) / (2f * h);
            float gz = (RegionMap.GroundHeight(p.x, p.z + h) - RegionMap.GroundHeight(p.x, p.z - h)) / (2f * h);
            float pull = 9.81f / (1f + gx * gx + gz * gz);
            Vector3 acc = new Vector3(-gx * pull, 0f, -gz * pull);
            if (!settling && !onRoad && r > 0.01f)
            {
                float push = timer < 2.5f ? 3.2f : 1.4f;
                acc.x -= p.x / r * push;
                acc.z -= p.z / r * push;
            }
            if (settling) acc = Vector3.zero;

            float drag = settling || onRoad ? 2.6f : 0.16f;
            vel += acc * dt;
            vel -= vel * Mathf.Min(1f, drag * dt);
            float speed = vel.magnitude;
            if (speed > MaxSpeed)
            {
                vel *= MaxSpeed / speed;
                speed = MaxSpeed;
            }

            Vector3 step = vel * dt;
            p.x += step.x;
            p.z += step.z;
            AvoidBlockers(ref p, dt);

            // Never into the pit.
            float nr = RegionMap.Radius(p.x, p.z);
            float minR = RegionMap.PitRadius + radius + 1.5f;
            if (nr < minR && nr > 0.01f)
            {
                p.x *= minR / nr;
                p.z *= minR / nr;
                vel = Vector3.zero;
                speed = 0f;
                settling = true;
            }

            float dist = Mathf.Sqrt(step.x * step.x + step.z * step.z);
            rolled += dist;
            float hop = Mathf.Abs(Mathf.Sin(rolled * 0.55f)) * rollRadius * 0.14f * Mathf.Clamp01(speed / 8f);
            p.y = RegionMap.GroundHeight(p.x, p.z) + rollRadius + hop;

            Quaternion rot = transform.rotation;
            if (dist > 1e-5f)
            {
                Vector3 axis = new Vector3(step.z, 0f, -step.x) / dist;      // up x direction of travel
                rot = Quaternion.AngleAxis(dist / rollRadius * Mathf.Rad2Deg, axis) * rot;
            }
            transform.SetPositionAndRotation(p, rot);

            if (speed > 2f)
            {
                dustTimer -= dt;
                if (dustTimer <= 0f)
                {
                    dustTimer = 0.15f;
                    EmitDust(new Vector3(p.x, p.y - rollRadius, p.z), vel * -0.12f, Mathf.Clamp(radius * 0.9f, 0.9f, 2.6f));
                }
            }

            TouchPlayer(p, speed, dt);

            if (settling)
            {
                phase = Phase.Settling;
                if (speed < 0.35f) Stop();
            }
            else if (timer >= MaxRollTime || nr > RegionMap.RegionOuter + 4f || (timer > 3f && speed < 0.5f) || (onRoad && speed < 1.2f))
            {
                phase = Phase.Settling;
            }
        }

        void AvoidBlockers(ref Vector3 p, float dt)
        {
            for (int i = 0; i < blockers.Count; i++)
            {
                MapObject m = blockers[i];
                if (m.destroyed) continue;
                Vector3 c = m.Position;
                float keep;
                switch (m.kind)
                {
                    case MapObjectKind.Tree:
                    case MapObjectKind.Pine:
                    case MapObjectKind.DeadTree:
                        keep = 0.45f + radius * 0.8f;       // the trunk only
                        break;
                    case MapObjectKind.LookoutTower:
                    case MapObjectKind.StoneShelter:
                    case MapObjectKind.StoneCircle:
                        keep = m.footprintRadius + radius + ContactMargin + 0.4f;   // nobody standing in a refuge can be touched
                        break;
                    default:
                        keep = m.footprintRadius * 0.85f + radius * 0.8f;
                        break;
                }
                float dx = p.x - c.x, dz = p.z - c.z;
                float near = keep + 5f;
                float d2 = dx * dx + dz * dz;
                if (d2 >= near * near) continue;
                float d = Mathf.Sqrt(d2);
                float nx, nz;
                if (d > 0.001f) { nx = dx / d; nz = dz / d; }
                else { nx = 1f; nz = 0f; }

                float vn = vel.x * nx + vel.z * nz;
                if (vn < 0f)
                {
                    // Heading for it: swing around on the side it is already leaning to.
                    float tx = -nz, tz = nx;
                    float vt = vel.x * tx + vel.z * tz;
                    float side = Mathf.Abs(vt) > 0.2f ? Mathf.Sign(vt) : sideBias;
                    float steer = 8f * (1f - Mathf.Clamp01((d - keep) / 5f)) * dt * side;
                    vel.x += tx * steer;
                    vel.z += tz * steer;
                }
                if (d < keep)
                {
                    p.x = c.x + nx * keep;
                    p.z = c.z + nz * keep;
                    if (vn < 0f)
                    {
                        vel.x -= nx * vn;
                        vel.z -= nz * vn;
                    }
                }
            }
        }

        void TouchPlayer(Vector3 p, float speed, float dt)
        {
            if (hitCooldown > 0f)
            {
                hitCooldown -= dt;
                return;
            }
            if (calm || speed < HurtSpeed) return;
            IPlayer player = G.Player;
            if (!player.Exists || !player.IsAlive) return;
            Vector3 pp = player.Position;
            float dx = pp.x - p.x, dz = pp.z - p.z;
            float reach = radius + ContactMargin;
            if (dx * dx + dz * dz > reach * reach) return;
            if (pp.y > p.y + rollRadius + 0.3f || pp.y + 1.9f < p.y - rollRadius) return;     // jumped clear over it, or it passed overhead

            hitCooldown = 1.2f;
            player.Damage(new DamageInfo(BaseDamage * strength, DamageKind.Boulder, p));
            IKnockback knock = player as IKnockback;
            if (knock != null)
            {
                Vector3 shove = vel / Mathf.Max(0.01f, speed) * Mathf.Clamp(speed, 5f, 11f);
                // Boulders roll towards the pit. Near its edge the hit throws the player sideways, never in: the rock hurts, the pit would kill.
                float pr = RegionMap.Radius(pp.x, pp.z);
                if (pr < RegionMap.RoadOuter + 8f && pr > 0.01f)
                {
                    float ix = -pp.x / pr, iz = -pp.z / pr;
                    float inward = shove.x * ix + shove.z * iz;
                    if (inward > 0f)
                    {
                        shove.x -= ix * inward;
                        shove.z -= iz * inward;
                        float tx = -iz, tz = ix;
                        float along = shove.x * tx + shove.z * tz;
                        float side = Mathf.Abs(along) > 0.3f ? Mathf.Sign(along) : sideBias;
                        float need = 5f - Mathf.Abs(along);
                        if (need > 0f)
                        {
                            shove.x += tx * side * need;
                            shove.z += tz * side * need;
                        }
                    }
                }
                shove.y = 4.5f;
                knock.AddImpulse(shove);
            }
            player.Shake(2.2f, 0.4f);
        }

        void Stop()
        {
            phase = Phase.Stopped;
            vel = Vector3.zero;
            Vector3 p = transform.position;
            float ground = RegionMap.GroundHeight(p.x, p.z);
            p.y = ground + rollRadius * 0.8f;       // settles a little into the ground
            transform.position = p;
            if (map != null)
            {
                map.baseY = ground;
                map.topY = p.y + rollRadius;
            }
            EmitDust(new Vector3(p.x, ground, p.z), Vector3.zero, Mathf.Clamp(radius, 1f, 2.6f));
            solidPending = true;
        }

        /// <summary>A stopped boulder becomes a solid rock again as soon as the player is not standing where it came to rest.</summary>
        void TrySolidify()
        {
            IPlayer player = G.Player;
            if (player.Exists)
            {
                Vector3 pp = player.Position, p = transform.position;
                float dx = pp.x - p.x, dz = pp.z - p.z;
                float clear = radius + 1.2f;
                if (dx * dx + dz * dz < clear * clear) return;
            }
            SetSolid(true);
            solidPending = false;
        }

        void EmitDust(Vector3 pos, Vector3 velocity, float size)
        {
            QuakeFx fx = QuakeFx.Instance;
            if (fx == null || !fx.InRange(pos)) return;
            Vector2 j = Random.insideUnitCircle * (radius * 0.6f);
            fx.Puff(new Vector3(pos.x + j.x, pos.y + 0.3f, pos.z + j.y),
                velocity + new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(0.5f, 1.3f), Random.Range(-0.5f, 0.5f)),
                size * Random.Range(0.8f, 1.25f), Random.Range(0.8f, 1.3f));
        }
    }
}
