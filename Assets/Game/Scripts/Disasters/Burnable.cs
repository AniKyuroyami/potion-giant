using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// A map object that can catch fire: trees, houses, boardwalks. Added by the scene builder next to the MapObject.
    /// Fresh -> Burning (12 s x weather) -> Charred. It runs its own burn clock, so anything may set it alight
    /// (the fire potion, a meteor through FireDisaster.IgniteAround) and it still burns out by itself.
    /// While burning it registers harmful FireSources; flames and smoke come from the FireDisaster's pooled emitters,
    /// and objects beyond the pool glow orange through a MaterialPropertyBlock instead.
    /// </summary>
    [RequireComponent(typeof(MapObject))]
    public class Burnable : MonoBehaviour
    {
        public enum BurnState { Fresh, Burning, Charred }

        public const float BaseBurnSeconds = 12f;
        const float TickInterval = 0.125f;
        const float IgniteSfxGap = 0.15f;

        /// <summary>Every enabled burnable in the scene.</summary>
        public static readonly List<Burnable> All = new List<Burnable>(256);
        /// <summary>The ones on fire right now.</summary>
        public static readonly List<Burnable> Burning = new List<Burnable>(256);
        /// <summary>Raised right after an object catches fire.</summary>
        public static event System.Action<Burnable> Ignited;
        /// <summary>Raised when a burning object is put out early (water, steam). Not raised when it simply burns out.</summary>
        public static event System.Action<Burnable> Extinguished;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly Color GlowAlbedo = new Color(1.70f, 0.62f, 0.10f, 1f);
        static readonly Color GlowEmission = new Color(2.20f, 0.70f, 0.08f, 1f);
        static readonly List<MeshRenderer> rendererScratch = new List<MeshRenderer>(8);
        static readonly List<Material> materialScratch = new List<Material>(8);
        static MaterialPropertyBlock block;
        static float lastIgniteSfx = -10f;

        [Header("Fire volume in local space. Baked by the scene builder (DisastersAPart); zero = derive from the MapObject.")]
        public bool shapeBaked;
        public Vector3 shapeCentreLocal;
        public Vector3 shapeAxisLocal = Vector3.forward;
        [Tooltip("Half extent along the long horizontal axis, metres.")] public float shapeHalfLength;
        [Tooltip("Half extent along the short horizontal axis, metres.")] public float shapeHalfWidth;
        [Tooltip("Full height, metres.")] public float shapeHeight;

        public BurnState State { get; private set; }
        public bool IsFresh { get { return State == BurnState.Fresh; } }
        public bool IsBurning { get { return State == BurnState.Burning; } }
        public bool IsCharred { get { return State == BurnState.Charred; } }
        /// <summary>0 when it caught fire, 1 when it is burnt out.</summary>
        public float BurnProgress01 { get { return burnDuration > 0f ? Mathf.Clamp01(burnTimer / burnDuration) : 0f; } }
        /// <summary>True while one of the FireDisaster's pooled flame emitters is attached (set by the emitter).</summary>
        public bool HasEmitter { get; internal set; }

        public MapObject Map
        {
            get
            {
                if (!mapCached) { map = GetComponent<MapObject>(); mapCached = true; }
                return map;
            }
        }

        /// <summary>Radius of the flames around each fire point (the player burns within 3 m of that).</summary>
        public float FlameRadius { get { EnsureShape(); return flameRadius; } }
        /// <summary>How far the object itself reaches for ignition and spread distances.</summary>
        public float SpreadPad { get { EnsureShape(); return spreadPad; } }
        /// <summary>Distance of the object from the island centre.</summary>
        public float IslandRadius { get { EnsureShape(); return islandRadius; } }
        /// <summary>Middle of the visible flames (world space).</summary>
        public Vector3 FlameCentre { get { EnsureShape(); return flameCentre; } }
        /// <summary>1 for compact objects, 3 for long ones (boardwalks).</summary>
        public int FirePointCount { get { EnsureShape(); return pointCount; } }
        /// <summary>Under water: cannot catch fire, and goes out if it is burning.</summary>
        public bool IsSubmerged { get { EnsureShape(); return Hazards.WaterLevel > submergeY; } }
        /// <summary>Would Ignite() succeed right now?</summary>
        public bool CanIgnite
        {
            get
            {
                if (State != BurnState.Fresh || !enabled || !gameObject.activeInHierarchy) return false;
                if (IsSubmerged) return false;
                MapObject m = Map;
                return m == null || !m.destroyed;      // an uprooted tree or a collapsed house is no longer there to burn
            }
        }

        // The MapObject is fetched lazily so the component also works when Awake has not run (edit-mode tests).
        MapObject map;
        bool mapCached;

        // Renderers and their original colours, for the char / glow tint.
        MeshRenderer[] renderers;
        int[] slotStart;
        Color[] baseColors;
        bool tinted;

        // Resolved fire shape (world space; map objects do not move).
        bool shapeResolved;
        Vector3 shapeCentre, shapeAxis, flameCentre, p0, p1, p2;
        float halfLength, halfWidth, bottomY, topY, flameRadius, spreadPad, islandRadius, submergeY;
        int pointCount = 1;

        readonly FireSource source0 = new FireSource();
        FireSource source1, source2;

        float burnTimer, burnDuration, tickTimer, scorch, pulsePhase;
        bool markedDestroyed;

        // Scratch used by the FireDisaster when it hands out flame emitters.
        internal float sortKey;
        internal int selectStamp;

        // ------------------------------------------------ lifecycle ------------------------------------------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            GameEvents.RunReset -= ResetAll;
            All.Clear();
            Burning.Clear();
            Ignited = null;
            Extinguished = null;
            lastIgniteSfx = -10f;
        }

        void Awake()
        {
            // Everything that allocates happens here, once, so igniting during play is allocation-free.
            CacheRenderers();
            ResolveShape();
            if (pointCount > 1 && source1 == null) { source1 = new FireSource(); source2 = new FireSource(); }
        }

        void OnEnable()
        {
            if (All.Count == 0)
            {
                GameEvents.RunReset -= ResetAll;
                GameEvents.RunReset += ResetAll;
            }
            if (!All.Contains(this)) All.Add(this);
        }

        void OnDisable()
        {
            if (State == BurnState.Burning)
            {
                StopFire();
                State = BurnProgress01 >= 0.5f ? BurnState.Charred : BurnState.Fresh;
            }
            All.Remove(this);
            if (All.Count == 0) GameEvents.RunReset -= ResetAll;
        }

        static void ResetAll()
        {
            for (int i = 0; i < All.Count; i++) All[i].ResetState();
            Burning.Clear();
        }

        void Update()
        {
            if (State != BurnState.Burning) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            burnTimer += dt;
            if (burnTimer >= burnDuration) { FinishBurning(); return; }
            tickTimer -= dt;
            if (tickTimer > 0f) return;
            tickTimer = TickInterval;
            if (IsSubmerged) { Extinguish(); return; }
            MapObject m = Map;
            if (m != null && m.destroyed && !markedDestroyed) { FinishBurning(); return; }    // torn away while burning
            RefreshBurnTint();
        }

        // ------------------------------------------------ public API ------------------------------------------------

        /// <summary>Sets a Fresh object alight. False if it is not Fresh, under water or already rubble.</summary>
        public bool Ignite()
        {
            if (!CanIgnite) return false;
            ResolveShape();
            float mul = G.Weather.Mods.fireBurnTimeMul;
            if (mul < 0.05f) mul = 1f;
            burnDuration = BaseBurnSeconds * mul;
            burnTimer = 0f;
            tickTimer = TickInterval;
            pulsePhase = Random.value * 6.2832f;
            State = BurnState.Burning;

            SetSource(source0, p0);
            if (pointCount > 1)
            {
                if (source1 == null) { source1 = new FireSource(); source2 = new FireSource(); }
                SetSource(source1, p1);
                SetSource(source2, p2);
            }
            if (!Burning.Contains(this)) Burning.Add(this);
            RefreshBurnTint();

            float now = Time.time;
            if (now - lastIgniteSfx >= IgniteSfxGap || now < lastIgniteSfx)
            {
                lastIgniteSfx = now;
                G.Audio.PlayAt(Sfx.Ignite, flameCentre, 0.9f);
            }
            System.Action<Burnable> h = Ignited;
            if (h != null) h(this);
            return true;
        }

        /// <summary>
        /// Puts a burning object out now (flood water reaching it, the steam combo). It stays as it is:
        /// charred if more than half of it had burnt, otherwise scorched but standing and able to burn again.
        /// </summary>
        public void Extinguish()
        {
            if (State != BurnState.Burning) return;
            float progress = BurnProgress01;
            StopFire();
            if (progress >= 0.5f)
            {
                BecomeCharred();
            }
            else
            {
                State = BurnState.Fresh;
                scorch = Mathf.Max(scorch, progress * 0.9f);
                if (scorch > 0.02f) ApplyTint(scorch, 0f); else ClearTint();
            }
            System.Action<Burnable> h = Extinguished;
            if (h != null) h(this);
        }

        /// <summary>A burning object finishes within this many seconds (used when the fire disaster ends).</summary>
        public void BurnOutWithin(float seconds)
        {
            if (State != BurnState.Burning) return;
            float end = burnTimer + Mathf.Max(0.05f, seconds);
            if (end < burnDuration) burnDuration = end;
        }

        /// <summary>New run: back to Fresh, tint cleared, MapObject.destroyed undone (if the fire set it).</summary>
        public void ResetState()
        {
            if (State == BurnState.Burning) StopFire();
            State = BurnState.Fresh;
            burnTimer = 0f;
            burnDuration = 0f;
            scorch = 0f;
            HasEmitter = false;
            if (tinted) ClearTint();
            if (markedDestroyed)
            {
                markedDestroyed = false;
                MapObject m = Map;
                if (m != null) m.destroyed = false;
            }
        }

        /// <summary>World position of fire point i (0 .. FirePointCount - 1).</summary>
        public Vector3 FirePoint(int i)
        {
            EnsureShape();
            return i == 1 ? p1 : i == 2 ? p2 : p0;
        }

        /// <summary>Flat (XZ) distance from a point to the nearest fire point of this object.</summary>
        public float FlatDistanceTo(Vector3 p)
        {
            EnsureShape();
            float best = FlatSqr(p0, p);
            if (pointCount > 1)
            {
                float d = FlatSqr(p1, p); if (d < best) best = d;
                d = FlatSqr(p2, p); if (d < best) best = d;
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>Flat distance between the nearest fire points of two burnables.</summary>
        public float FlatDistanceTo(Burnable other)
        {
            EnsureShape();
            float best = other.FlatDistanceTo(p0);
            if (pointCount > 1)
            {
                float d = other.FlatDistanceTo(p1); if (d < best) best = d;
                d = other.FlatDistanceTo(p2); if (d < best) best = d;
            }
            return best;
        }

        /// <summary>The oriented box the flames fill: centre, rotation (local Z = long axis) and size in metres.</summary>
        public void GetFlameVolume(out Vector3 centre, out Quaternion rotation, out Vector3 size)
        {
            EnsureShape();
            MapObject m = Map;
            float h = Mathf.Max(0.5f, topY - bottomY);
            float sy, k;
            if (m != null && m.kind == MapObjectKind.Boardwalk) { sy = 0.5f; k = 0.95f; }
            else if (m != null && m.IsTreeLike) { sy = h * 0.6f; k = 0.7f; }
            else { sy = h * 0.75f; k = 0.9f; }
            centre = flameCentre;
            rotation = Quaternion.LookRotation(shapeAxis, Vector3.up);
            size = new Vector3(Mathf.Max(1f, halfWidth * 2f * k), sy, Mathf.Max(1f, halfLength * 2f * k));
        }

        /// <summary>
        /// Editor-time bake (called by DisastersAPart): measures the object's meshes and stores an oriented box so the
        /// flames follow long objects such as boardwalks. Safe to call again after the map changes.
        /// </summary>
        public void BakeShape()
        {
            shapeBaked = false;
            shapeResolved = false;
            Transform t = transform;
            MeshFilter[] filters = GetComponentsInChildren<MeshFilter>(true);
            bool has = false;
            Bounds lb = new Bounds();
            for (int f = 0; f < filters.Length; f++)
            {
                Mesh mesh = filters[f].sharedMesh;
                if (mesh == null) continue;
                Bounds mb = mesh.bounds;
                Transform ft = filters[f].transform;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = mb.center + new Vector3(
                        (c & 1) == 0 ? -mb.extents.x : mb.extents.x,
                        (c & 2) == 0 ? -mb.extents.y : mb.extents.y,
                        (c & 4) == 0 ? -mb.extents.z : mb.extents.z);
                    Vector3 local = t.InverseTransformPoint(ft.TransformPoint(corner));
                    if (!has) { lb = new Bounds(local, Vector3.zero); has = true; }
                    else lb.Encapsulate(local);
                }
            }
            if (!has) return;

            Vector3 ls = t.lossyScale;
            Vector3 e = new Vector3(lb.extents.x * Mathf.Abs(ls.x), lb.extents.y * Mathf.Abs(ls.y), lb.extents.z * Mathf.Abs(ls.z));
            float ux = Mathf.Abs(t.right.y), uy = Mathf.Abs(t.up.y), uz = Mathf.Abs(t.forward.y);
            int v = (ux > uy && ux > uz) ? 0 : (uy >= uz ? 1 : 2);     // the local axis that points up in the world
            int a = (v + 1) % 3, b = (v + 2) % 3;
            int major = e[a] >= e[b] ? a : b;
            int minor = major == a ? b : a;
            Vector3 axis = Vector3.zero;
            axis[major] = 1f;

            shapeCentreLocal = lb.center;
            shapeAxisLocal = axis;
            shapeHalfLength = e[major];
            shapeHalfWidth = e[minor];
            shapeHeight = e[v] * 2f;
            shapeBaked = shapeHalfLength > 0.01f;
        }

        // ------------------------------------------------ burning ------------------------------------------------

        void SetSource(FireSource s, Vector3 p)
        {
            s.position = p;
            s.radius = flameRadius;
            s.harmful = true;
            FireSources.Add(s);
        }

        void StopFire()
        {
            FireSources.Remove(source0);
            if (source1 != null) { FireSources.Remove(source1); FireSources.Remove(source2); }
            Burning.Remove(this);
        }

        void FinishBurning()
        {
            StopFire();
            BecomeCharred();
        }

        void BecomeCharred()
        {
            State = BurnState.Charred;
            scorch = 1f;
            ApplyTint(1f, 0f);
            MapObject m = Map;
            if (m != null && m.IsTreeLike && !m.destroyed)
            {
                m.destroyed = true;      // a burnt tree is no longer tall: lightning ignores it
                markedDestroyed = true;
            }
        }

        void RefreshBurnTint()
        {
            float p = BurnProgress01;
            float charred = Mathf.Max(scorch, p * p * (3f - 2f * p) * 0.92f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 7f + pulsePhase);
            // With flames attached the object only smoulders; without (beyond the pool) the glow has to sell the fire.
            float glow = HasEmitter ? 0.22f + 0.10f * pulse : 0.55f + 0.35f * pulse;
            ApplyTint(charred, glow);
        }

        // ------------------------------------------------ shape ------------------------------------------------

        void EnsureShape()
        {
            if (!shapeResolved) ResolveShape();
        }

        void ResolveShape()
        {
            shapeResolved = true;
            MapObject m = Map;
            Transform t = transform;
            Vector3 pos = t.position;
            float mapBase = m != null ? m.baseY : pos.y;
            float mapTop = m != null ? m.topY : pos.y;
            float h;
            if (shapeBaked && shapeHalfLength > 0.01f)
            {
                shapeCentre = t.TransformPoint(shapeCentreLocal);
                shapeAxis = t.TransformDirection(shapeAxisLocal);
                halfLength = shapeHalfLength;
                halfWidth = Mathf.Max(0.25f, shapeHalfWidth);
                h = Mathf.Max(0.5f, shapeHeight);
            }
            else
            {
                float r = Mathf.Max(0.5f, m != null ? m.footprintRadius : 1f);
                h = Mathf.Max(1f, mapTop - mapBase);
                shapeCentre = new Vector3(pos.x, mapBase + h * 0.5f, pos.z);
                shapeAxis = t.forward;
                halfLength = r;
                halfWidth = r;
            }
            shapeAxis.y = 0f;
            float mag = shapeAxis.magnitude;
            shapeAxis = mag > 1e-4f ? shapeAxis / mag : Vector3.forward;

            if (mapTop - mapBase > 0.2f) { bottomY = mapBase; topY = mapTop; }
            else { bottomY = shapeCentre.y - h * 0.5f; topY = shapeCentre.y + h * 0.5f; }
            float height = topY - bottomY;

            bool walk = m != null && m.kind == MapObjectKind.Boardwalk;
            bool treeLike = m != null && m.IsTreeLike;
            // Boardwalk posts stand in the ponds, so only a drowned deck counts as under water.
            submergeY = walk ? topY - 0.3f : bottomY + Mathf.Min(0.5f, height * 0.5f);
            // Fire points sit low so "near the fire" tests work for someone standing at the base.
            float fireY = walk ? topY : bottomY + Mathf.Min(height * 0.5f, 3f);
            float flameY = walk ? topY - 0.05f : treeLike ? bottomY + height * 0.62f : bottomY + height * 0.5f;
            flameCentre = new Vector3(shapeCentre.x, flameY, shapeCentre.z);
            islandRadius = RegionMap.Radius(shapeCentre.x, shapeCentre.z);

            p0 = new Vector3(shapeCentre.x, fireY, shapeCentre.z);
            if (halfLength > halfWidth * 2.2f && halfLength > 6f)
            {
                pointCount = 3;
                float off = halfLength * 0.62f;
                p1 = p0 + shapeAxis * off;
                p2 = p0 - shapeAxis * off;
                flameRadius = Mathf.Clamp(halfWidth + 0.5f, 1f, 6f);
                spreadPad = Mathf.Min(halfWidth, 4f);
            }
            else
            {
                pointCount = 1;
                p1 = p0;
                p2 = p0;
                flameRadius = Mathf.Clamp(0.375f * (halfLength + halfWidth), 1f, 6f);
                spreadPad = treeLike ? Mathf.Min(1f, halfWidth) : Mathf.Min(halfWidth, 4f);
            }
        }

        static float FlatSqr(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        // ------------------------------------------------ tint ------------------------------------------------

        void CacheRenderers()
        {
            if (renderers != null) return;
            GetComponentsInChildren(true, rendererScratch);
            int n = rendererScratch.Count;
            renderers = new MeshRenderer[n];
            slotStart = new int[n + 1];
            int total = 0;
            for (int i = 0; i < n; i++)
            {
                renderers[i] = rendererScratch[i];
                slotStart[i] = total;
                renderers[i].GetSharedMaterials(materialScratch);
                total += materialScratch.Count;
            }
            slotStart[n] = total;
            baseColors = new Color[total];
            for (int i = 0; i < n; i++)
            {
                renderers[i].GetSharedMaterials(materialScratch);
                for (int s = 0; s < materialScratch.Count; s++)
                {
                    Material mat = materialScratch[s];
                    Color c = Color.white;
                    if (mat != null)
                    {
                        if (mat.HasProperty(BaseColorId)) c = mat.GetColor(BaseColorId);
                        else if (mat.HasProperty(ColorId)) c = mat.GetColor(ColorId);
                    }
                    baseColors[slotStart[i] + s] = c;
                }
            }
            rendererScratch.Clear();
            materialScratch.Clear();
        }

        /// <summary>charred 0..1 blends every material towards soot; glow 0..1 adds the orange burn tint.</summary>
        void ApplyTint(float charred, float glow)
        {
            CacheRenderers();
            if (block == null) block = new MaterialPropertyBlock();
            Color emission = GlowEmission * glow;
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer r = renderers[i];
                if (r == null) continue;
                int start = slotStart[i], count = slotStart[i + 1] - start;
                for (int s = 0; s < count; s++)
                {
                    Color b = baseColors[start + s];
                    Color soot = new Color(b.r * 0.10f + 0.032f, b.g * 0.09f + 0.028f, b.b * 0.08f + 0.026f, b.a);
                    Color c = Color.Lerp(b, soot, charred);
                    c = Color.Lerp(c, GlowAlbedo, glow * 0.85f);
                    c.a = b.a;
                    block.SetColor(BaseColorId, c);
                    block.SetColor(ColorId, c);
                    block.SetColor(EmissionColorId, emission);
                    r.SetPropertyBlock(block, s);
                }
            }
            tinted = true;
        }

        void ClearTint()
        {
            tinted = false;
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer r = renderers[i];
                if (r == null) continue;
                int count = slotStart[i + 1] - slotStart[i];
                for (int s = 0; s < count; s++) r.SetPropertyBlock(null, s);
            }
        }
    }
}
