using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    public enum CollapseState { Standing, Warning, Fallen }

    /// <summary>
    /// A structure a quake (or a direct meteor hit) can bring down. Added to houses, the clock tower and the ruins by
    /// the scene builder. Collapse() telegraphs for 1.2 s (the structure shudders, dust trickles down, a red ring
    /// marks footprint + 2 m), then the structure sinks into the ground while tilting, without any physics cost.
    /// Whoever is still inside the ring when the mass comes down takes 50 x intensity crush damage - including a
    /// player sheltering indoors. Afterwards it is a rubble heap: its colliders (roof included) are off, so it
    /// neither blocks nor shelters, and MapObject.destroyed is set. GameEvents.RunReset puts it back up.
    /// </summary>
    [RequireComponent(typeof(MapObject))]
    [DisallowMultipleComponent]
    public class Collapsible : MonoBehaviour
    {
        /// <summary>Seconds of telegraph before the structure starts to fall.</summary>
        public const float WarningTime = 1.2f;
        /// <summary>Seconds the sink-and-tilt animation takes.</summary>
        public const float FallTime = 1.2f;
        /// <summary>Seconds into the fall at which the mass lands: damage, dust, debris.</summary>
        public const float ImpactDelay = 0.35f;
        public const float BaseDamage = 50f;
        /// <summary>The danger zone is the footprint grown by this many metres.</summary>
        public const float DangerMargin = 2f;

        /// <summary>Every enabled Collapsible in the scene.</summary>
        public static readonly List<Collapsible> All = new List<Collapsible>(96);

        static float lastAlarmTime = -10f;
        static readonly Material[] currentLook = new Material[1];

        MapObject map;
        Renderer mainRenderer;
        Material[] materials = new Material[0];
        Collider[] colliders = new Collider[0];
        bool[] colliderWasEnabled = new bool[0];

        // Standing pose.
        Vector3 baseLocalPos, baseWorldPos;
        Quaternion baseLocalRot = Quaternion.identity, baseWorldRot = Quaternion.identity;
        float standTopY, standBaseY, height = 1f;

        // Footprint: an oriented rectangle on the ground (plus footRound for the circular fallback).
        Vector3 footCentre, footAxisX = Vector3.right, footAxisZ = Vector3.forward;
        float footHalfX, footHalfZ, footRound;

        CollapseState state = CollapseState.Standing;
        bool falling, impactDone, collidersOff, markedDestroyed;
        float timer, strength = 1f, dustTimer, seed;
        float sinkDepth, tiltDeg;
        Vector3 tiltAxis = Vector3.right;
        int ring = -1, rubble = -1;

        public CollapseState State { get { return state; } }
        /// <summary>True until the structure actually starts to fall (so also while it is shuddering in its warning).</summary>
        public bool Standing { get { return state != CollapseState.Fallen; } }
        /// <summary>True while the sink-and-tilt animation plays.</summary>
        public bool Falling { get { return falling; } }
        public MapObject Map { get { return map; } }
        /// <summary>Middle of the footprint on the ground (world space).</summary>
        public Vector3 FootprintCentre { get { return footCentre; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            lastAlarmTime = -10f;
            currentLook[0] = null;
        }

        void Awake()
        {
            map = GetComponent<MapObject>();
            Transform t = transform;
            baseLocalPos = t.localPosition;
            baseLocalRot = t.localRotation;
            baseWorldPos = t.position;
            baseWorldRot = t.rotation;
            colliders = GetComponentsInChildren<Collider>(true);
            colliderWasEnabled = new bool[colliders.Length];
            mainRenderer = GetComponent<Renderer>();
            if (mainRenderer == null) mainRenderer = GetComponentInChildren<Renderer>(true);
            if (mainRenderer != null) materials = mainRenderer.sharedMaterials;
            seed = Mathf.Repeat(baseWorldPos.x * 12.9898f + baseWorldPos.z * 78.233f, 6.2831f);
            CacheFootprint();
        }

        void CacheFootprint()
        {
            Transform t = transform;
            standTopY = map != null ? map.topY : t.position.y + 4f;
            standBaseY = map != null ? map.baseY : t.position.y;
            height = Mathf.Max(1f, standTopY - standBaseY);

            MeshFilter mf = GetComponent<MeshFilter>();
            Vector3 ax = t.right, az = t.forward;
            ax.y = 0f;
            az.y = 0f;
            if (mf != null && mf.sharedMesh != null && ax.sqrMagnitude > 1e-4f && az.sqrMagnitude > 1e-4f)
            {
                // The mesh's own box, so long thin things (walls, tunnels) get a long thin danger zone, not a huge circle.
                Bounds lb = mf.sharedMesh.bounds;
                Vector3 s = t.lossyScale;
                footHalfX = Mathf.Max(0.3f, lb.extents.x * Mathf.Abs(s.x));
                footHalfZ = Mathf.Max(0.3f, lb.extents.z * Mathf.Abs(s.z));
                footRound = 0f;
                footAxisX = ax.normalized;
                footAxisZ = az.normalized;
                footCentre = t.TransformPoint(lb.center);
            }
            else
            {
                footHalfX = 0f;
                footHalfZ = 0f;
                footRound = map != null ? map.footprintRadius : 3f;
                footAxisX = Vector3.right;
                footAxisZ = Vector3.forward;
                footCentre = t.position;
            }
            footCentre.y = standBaseY;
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

        /// <summary>
        /// Telegraphed collapse: 1.2 s of warning, then it falls. Does nothing if it is already warning, fallen or
        /// burnt down. intensity scales the crush damage (50 x intensity).
        /// </summary>
        public void Collapse(float intensity)
        {
            if (state != CollapseState.Standing || !isActiveAndEnabled) return;
            if (map != null && map.destroyed) return;
            strength = Mathf.Max(0.1f, intensity);
            state = CollapseState.Warning;
            timer = 0f;
            dustTimer = 0f;

            QuakeFx fx = QuakeFx.Instance;
            if (fx != null)
                ring = fx.ShowRing(footCentre, footAxisX, footAxisZ, footHalfX, footHalfZ, footRound + DangerMargin, WarningTime + ImpactDelay);

            IPlayer p = G.Player;
            if (p.Exists && p.IsAlive && Time.time - lastAlarmTime > 0.5f && InDangerZone(p.Position, DangerMargin + 1.5f))
            {
                lastAlarmTime = Time.time;
                G.Audio.Play(Sfx.Warning, 0.9f);
            }
        }

        /// <summary>Collapse with no warning (a direct meteor hit). Also cuts a running warning short.</summary>
        public void CollapseNow(float intensity)
        {
            if (state == CollapseState.Fallen || !isActiveAndEnabled) return;
            if (state == CollapseState.Standing && map != null && map.destroyed) return;
            strength = Mathf.Max(0.1f, intensity);
            if (ring < 0)
            {
                QuakeFx fx = QuakeFx.Instance;
                if (fx != null)
                    ring = fx.ShowRing(footCentre, footAxisX, footAxisZ, footHalfX, footHalfZ, footRound + DangerMargin, ImpactDelay);
            }
            BeginFall();
        }

        /// <summary>Calls off a warning that has not turned into a fall yet (the quake ended early).</summary>
        public void CancelWarning()
        {
            if (state != CollapseState.Warning) return;
            ReleaseRing();
            RestorePose();
            state = CollapseState.Standing;
            timer = 0f;
        }

        /// <summary>
        /// True if a point (feet, world space) is inside the footprint grown by margin metres and within the structure's
        /// height - the zone the red ring marks when margin is DangerMargin. Uses the standing pose.
        /// </summary>
        public bool InDangerZone(Vector3 feet, float margin)
        {
            if (feet.y > standTopY + 1f || feet.y < standBaseY - 3f) return false;
            float dx = feet.x - footCentre.x, dz = feet.z - footCentre.z;
            float lx = Mathf.Abs(dx * footAxisX.x + dz * footAxisX.z) - footHalfX;
            float lz = Mathf.Abs(dx * footAxisZ.x + dz * footAxisZ.z) - footHalfZ;
            if (lx < 0f) lx = 0f;
            if (lz < 0f) lz = 0f;
            float m = margin + footRound;
            return lx * lx + lz * lz <= m * m;
        }

        /// <summary>Back to standing: pose, colliders and MapObject.destroyed restored (only what this component changed).</summary>
        public void ResetState()
        {
            ReleaseRing();
            if (rubble >= 0)
            {
                QuakeFx fx = QuakeFx.Instance;
                if (fx != null) fx.ReleaseRubble(rubble);
                rubble = -1;
            }
            if (state != CollapseState.Standing) RestorePose();
            if (collidersOff)
            {
                for (int i = 0; i < colliders.Length; i++)
                    if (colliders[i] != null && colliderWasEnabled[i]) colliders[i].enabled = true;
                collidersOff = false;
            }
            if (markedDestroyed)
            {
                if (map != null) map.destroyed = false;
                markedDestroyed = false;
            }
            state = CollapseState.Standing;
            falling = false;
            impactDone = false;
            timer = 0f;
        }

        // ------------------------------------------------ internals ------------------------------------------------

        void Update()
        {
            if (state == CollapseState.Standing || (state == CollapseState.Fallen && !falling)) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            timer += dt;
            if (state == CollapseState.Warning) TickWarning(dt);
            else TickFall();
        }

        void TickWarning(float dt)
        {
            float k = Mathf.Clamp01(timer / WarningTime);
            float tt = timer * 41f + seed;
            float amp = Mathf.Lerp(0.03f, 0.10f, k);
            Vector3 off = new Vector3(Mathf.Sin(tt) * amp, 0f, Mathf.Cos(tt * 1.31f) * amp);
            Quaternion wobble = Quaternion.Euler(Mathf.Sin(tt * 0.83f) * 0.8f * k, 0f, Mathf.Cos(tt * 1.17f) * 0.8f * k);
            transform.SetPositionAndRotation(baseWorldPos + off, wobble * baseWorldRot);

            dustTimer -= dt;
            if (dustTimer <= 0f)
            {
                dustTimer = 0.085f;
                QuakeFx fx = QuakeFx.Instance;
                if (fx != null && fx.InRange(footCentre))
                {
                    Vector3 p = footCentre + footAxisX * (Random.Range(-1f, 1f) * (footHalfX + footRound))
                                           + footAxisZ * (Random.Range(-1f, 1f) * (footHalfZ + footRound));
                    p.y = standTopY - Random.Range(0f, 0.35f) * height;
                    fx.Trickle(p);
                }
            }

            if (timer >= WarningTime) BeginFall();
        }

        void BeginFall()
        {
            state = CollapseState.Fallen;
            falling = true;
            impactDone = false;
            timer = 0f;

            for (int i = 0; i < colliders.Length; i++)
            {
                Collider c = colliders[i];
                colliderWasEnabled[i] = c != null && c.enabled;
                if (c != null) c.enabled = false;
            }
            collidersOff = true;
            if (map != null && !map.destroyed)
            {
                map.destroyed = true;
                markedDestroyed = true;
            }

            // Long thin things (walls) topple sideways over their long edge; pillars and arches any way; big blocks just slump.
            float sign = Random.value < 0.5f ? -1f : 1f;
            if (footHalfX > footHalfZ * 1.8f) tiltAxis = footAxisX * sign;
            else if (footHalfZ > footHalfX * 1.8f) tiltAxis = footAxisZ * sign;
            else
            {
                float a = Random.Range(0f, Mathf.PI * 2f);
                tiltAxis = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            }
            bool slender = Mathf.Min(footHalfX, footHalfZ) + footRound < 1.8f;
            tiltDeg = slender ? Random.Range(16f, 30f) : Random.Range(6f, 13f);
            sinkDepth = Mathf.Max(0f, height - Mathf.Min(height * 0.3f, 1.5f));     // at least 70 % into the ground; what is left stays below eye level, since it can be walked through
        }

        void TickFall()
        {
            float k = Mathf.Clamp01(timer / FallTime);
            float drop = Mathf.Clamp01(k / 0.85f);
            drop *= drop;                                           // accelerates like something falling, then thuds
            float shake = (1f - k) * 0.14f;
            float tt = timer * 53f + seed;
            Quaternion tilt = Quaternion.AngleAxis(tiltDeg * drop, tiltAxis);
            Vector3 pos = baseWorldPos - (tilt * Vector3.up) * (sinkDepth * drop);
            pos.x += Mathf.Sin(tt) * shake;
            pos.z += Mathf.Cos(tt * 1.27f) * shake;
            transform.SetPositionAndRotation(pos, tilt * baseWorldRot);

            if (!impactDone && timer >= ImpactDelay)
            {
                impactDone = true;
                Impact();
            }
            if (k >= 1f) falling = false;
        }

        void Impact()
        {
            ReleaseRing();
            Vector3 ground = footCentre;
            IPlayer p = G.Player;
            float dist = 9999f;
            if (p.Exists)
            {
                Vector3 pp = p.Position;
                float dx = pp.x - ground.x, dz = pp.z - ground.z;
                dist = Mathf.Sqrt(dx * dx + dz * dz);
                if (p.IsAlive && InDangerZone(pp, DangerMargin))
                    p.Damage(new DamageInfo(BaseDamage * strength, DamageKind.Crush, new Vector3(ground.x, standBaseY + Mathf.Min(height, 3f), ground.z)));
                float amp = 2.6f * Mathf.Clamp01(1f - dist / 60f);
                if (amp > 0.2f) p.Shake(amp, 0.45f);
            }
            G.Audio.PlayAt(Sfx.Collapse, ground, 1f);

            QuakeFx fx = QuakeFx.Instance;
            if (fx == null) return;
            float hx = footHalfX + footRound, hz = footHalfZ + footRound;
            int puffs = Mathf.Clamp(Mathf.RoundToInt(8f + (hx + hz) * 1.6f), 10, 26);
            fx.DustBurst(ground, footAxisX, footAxisZ, hx + 0.5f, hz + 0.5f, Mathf.Min(height, 9f), puffs, Mathf.Clamp(1.6f + (hx + hz) * 0.22f, 2f, 4.2f));
            if (dist < 90f)
            {
                int pieces = Mathf.Clamp(Mathf.RoundToInt(3f + (hx + hz) * 0.6f), 4, 8);
                // Chunks in the structure's own colours; if something recoloured it since (burnt), use what it looks like now.
                Material current = mainRenderer != null ? mainRenderer.sharedMaterial : null;
                Material[] look = materials;
                if (materials.Length == 0 || current != materials[0])
                {
                    currentLook[0] = current;
                    look = currentLook;
                }
                fx.SpawnDebris(ground, footAxisX, footAxisZ, hx, hz, Mathf.Min(height * 0.6f, 5f), pieces, look, 1f);
            }
            if (rubble < 0)
                rubble = fx.ShowRubble(ground, footAxisX, footAxisZ, hx, hz, height, mainRenderer != null ? mainRenderer.sharedMaterial : null);
        }

        void ReleaseRing()
        {
            if (ring < 0) return;
            QuakeFx fx = QuakeFx.Instance;
            if (fx != null) fx.ReleaseRing(ring);
            ring = -1;
        }

        void RestorePose()
        {
            Transform t = transform;
            t.localPosition = baseLocalPos;
            t.localRotation = baseLocalRot;
        }
    }
}
