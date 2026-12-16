using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// The quake's effect pools: ground warning rings, fissure cracks, flying debris, rubble heaps and the toon dust
    /// particle systems. Sits on the QuakeDisaster object; every pooled object is a child made by DisastersCPart, so
    /// it is all visible in the Hierarchy (only the rubble heaps are instantiated at start, from a prefab asset,
    /// because there is one per collapsible structure). Collapsible, RollingBoulder and QuakeDisaster reach it
    /// through QuakeFx.Instance and keep working, without visuals, when it is missing.
    /// </summary>
    public class QuakeFx : MonoBehaviour
    {
        public static QuakeFx Instance { get; private set; }

        [Header("Pools (children created by DisastersCPart)")]
        public QuakeWarningRing[] rings = new QuakeWarningRing[0];
        public FissureCrack[] cracks = new FissureCrack[0];
        public Rigidbody[] debrisBodies = new Rigidbody[0];
        public MeshRenderer[] debrisRenderers = new MeshRenderer[0];
        [Tooltip("Rubble heaps are instantiated under this at start, one per collapsible structure.")] public Transform rubbleRoot;
        public GameObject rubblePrefab;

        [Header("Dust (toon cloud particles)")]
        public ParticleSystem dustPuffs;
        public ParticleSystem dustTrickle;
        public Color dustColor = new Color(0.82f, 0.74f, 0.62f, 0.92f);
        public Color dustColorDark = new Color(0.64f, 0.56f, 0.47f, 0.92f);

        [Header("Look")]
        public Material stoneMaterial;
        public Color warningColor = new Color(1f, 0.16f, 0.10f, 1f);
        [Tooltip("Seconds a debris piece lives before it shrinks away.")] public float debrisLifetime = 4f;
        [Tooltip("Dust and debris further than this from the player are skipped.")] public float effectRange = 150f;

        const float DebrisShrinkTime = 0.4f;
        const int MaxRubble = 128;

        int[] ringGeneration = new int[0];
        int ringsActive;
        int crackNext;
        int cracksOpening;
        float[] debrisTimer = new float[0];
        Vector3[] debrisBaseScale = new Vector3[0];
        Vector3[] debrisSpawnScale = new Vector3[0];
        int debrisNext;
        int debrisLive;
        Transform[] rubble = new Transform[0];
        MeshRenderer[] rubbleRenderers = new MeshRenderer[0];
        bool[] rubbleUsed = new bool[0];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Instance = null; }

        void Awake()
        {
            Instance = this;
            ringGeneration = new int[rings.Length];
            int n = debrisBodies.Length;
            debrisTimer = new float[n];
            debrisBaseScale = new Vector3[n];
            debrisSpawnScale = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 s = debrisBodies[i] != null ? debrisBodies[i].transform.localScale : Vector3.one;
                debrisBaseScale[i] = s;
                debrisSpawnScale[i] = s;
            }
            // Flying rubble must never block or shove the player: it is decoration, the damage comes from the rules.
            int debris = Layers.Debris, player = Layers.Player;
            if (debris >= 0 && player >= 0) Physics.IgnoreLayerCollision(debris, player, true);
        }

        void Start()
        {
            BuildRubblePool();
        }

        void OnEnable() { GameEvents.RunReset += ResetAll; }
        void OnDisable() { GameEvents.RunReset -= ResetAll; }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void BuildRubblePool()
        {
            if (rubblePrefab == null || rubbleRoot == null) return;
            int n = Mathf.Clamp(Collapsible.All.Count, 8, MaxRubble);
            rubble = new Transform[n];
            rubbleRenderers = new MeshRenderer[n];
            rubbleUsed = new bool[n];
            for (int i = 0; i < n; i++)
            {
                GameObject go = Instantiate(rubblePrefab, rubbleRoot);
                go.SetActive(false);
                rubble[i] = go.transform;
                rubbleRenderers[i] = go.GetComponent<MeshRenderer>();
            }
        }

        void Update()
        {
            if (ringsActive == 0 && debrisLive == 0 && cracksOpening == 0) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (ringsActive > 0)
            {
                int live = 0;
                for (int i = 0; i < rings.Length; i++)
                {
                    QuakeWarningRing r = rings[i];
                    if (r == null || !r.Active) continue;
                    if (r.Tick(dt)) live++;
                    else r.Hide();
                }
                ringsActive = live;
            }

            if (cracksOpening > 0)
            {
                int opening = 0;
                for (int i = 0; i < cracks.Length; i++)
                {
                    FissureCrack c = cracks[i];
                    if (c == null || !c.Opening) continue;
                    c.Tick(dt);
                    if (c.Opening) opening++;
                }
                cracksOpening = opening;
            }

            if (debrisLive > 0)
            {
                int live = 0;
                for (int i = 0; i < debrisTimer.Length; i++)
                {
                    if (debrisTimer[i] <= 0f) continue;
                    debrisTimer[i] -= dt;
                    Rigidbody rb = debrisBodies[i];
                    if (rb == null) { debrisTimer[i] = 0f; continue; }
                    if (debrisTimer[i] <= 0f)
                    {
                        debrisTimer[i] = 0f;
                        rb.gameObject.SetActive(false);
                        rb.transform.localScale = debrisBaseScale[i];
                        continue;
                    }
                    if (debrisTimer[i] < DebrisShrinkTime) rb.transform.localScale = debrisSpawnScale[i] * (debrisTimer[i] / DebrisShrinkTime);
                    live++;
                }
                debrisLive = live;
            }
        }

        // ------------------------------------------------ helpers ------------------------------------------------

        /// <summary>Flat distance from a point to the player's eyes (for effect culling and shake falloff).</summary>
        public static float PlayerDistance(Vector3 pos)
        {
            Vector3 e = G.Player.EyePosition;
            float dx = e.x - pos.x, dz = e.z - pos.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public bool InRange(Vector3 pos)
        {
            Vector3 e = G.Player.EyePosition;
            float dx = e.x - pos.x, dz = e.z - pos.z;
            return dx * dx + dz * dz <= effectRange * effectRange;
        }

        // ------------------------------------------------ warning rings ------------------------------------------------

        /// <summary>
        /// Shows a ground telegraph around a footprint (flat unit axes, half extents, margin added all around; pass
        /// halfX = halfZ = 0 for a circle of radius round). Returns a handle for ReleaseRing, or -1 if there is no pool.
        /// The holder releases it when the danger is over; a forgotten ring puts itself back shortly after duration.
        /// </summary>
        public int ShowRing(Vector3 centre, Vector3 axisX, Vector3 axisZ, float halfX, float halfZ, float round, float duration)
        {
            int idx = -1, oldest = -1;
            float oldestAge = -1f;
            for (int i = 0; i < rings.Length; i++)
            {
                QuakeWarningRing r = rings[i];
                if (r == null) continue;
                if (!r.Active) { idx = i; break; }
                if (r.Elapsed > oldestAge) { oldestAge = r.Elapsed; oldest = i; }
            }
            if (idx < 0) idx = oldest;      // pool exhausted: the ring closest to done gives way
            if (idx < 0) return -1;
            ringGeneration[idx] = (ringGeneration[idx] + 1) & 0x7FFF;
            rings[idx].Show(centre, axisX, axisZ, halfX, halfZ, round, duration, warningColor);
            ringsActive++;
            return (ringGeneration[idx] << 8) | idx;
        }

        public void ReleaseRing(int handle)
        {
            if (handle < 0) return;
            int idx = handle & 0xFF;
            if (idx >= rings.Length || ringGeneration[idx] != (handle >> 8)) return;
            QuakeWarningRing r = rings[idx];
            if (r != null && r.Active) r.Hide();
        }

        // ------------------------------------------------ fissure cracks ------------------------------------------------

        /// <summary>Leaves a crack on the ground (stays until the run resets; the oldest one is reused when the pool is full).</summary>
        public void OpenCrack(Vector3 centre, float radius)
        {
            if (cracks.Length == 0) return;
            FissureCrack c = cracks[crackNext];
            crackNext = (crackNext + 1) % cracks.Length;
            if (c == null) return;
            c.Open(centre, radius, Random.Range(0f, 360f));
            cracksOpening++;
        }

        // ------------------------------------------------ dust ------------------------------------------------

        /// <summary>One toon dust cloud puff.</summary>
        public void Puff(Vector3 pos, Vector3 velocity, float size, float life)
        {
            if (dustPuffs == null) return;
            var ep = new ParticleSystem.EmitParams();
            ep.position = pos;
            ep.velocity = velocity;
            ep.startSize = size;
            ep.startLifetime = life;
            ep.startColor = Color.Lerp(dustColorDark, dustColor, Random.value);
            dustPuffs.Emit(ep, 1);
        }

        /// <summary>A small clump of dust that falls (shaken loose from a structure about to come down).</summary>
        public void Trickle(Vector3 pos)
        {
            if (dustTrickle == null) return;
            var ep = new ParticleSystem.EmitParams();
            ep.position = pos;
            ep.velocity = new Vector3(Random.Range(-0.4f, 0.4f), Random.Range(-1.2f, -0.2f), Random.Range(-0.4f, 0.4f));
            ep.startSize = Random.Range(0.45f, 0.9f);
            ep.startLifetime = Random.Range(0.8f, 1.3f);
            ep.startColor = Color.Lerp(dustColorDark, dustColor, Random.value);
            dustTrickle.Emit(ep, 1);
        }

        /// <summary>A billowing cloud over a footprint: puffs start inside it and roll outwards and up.</summary>
        public void DustBurst(Vector3 centre, Vector3 axisX, Vector3 axisZ, float halfX, float halfZ, float height, int count, float size)
        {
            if (dustPuffs == null || count <= 0) return;
            float d = PlayerDistance(centre);
            if (d > effectRange) return;
            if (d > effectRange * 0.6f) count = (count + 1) / 2;
            for (int i = 0; i < count; i++)
            {
                Vector2 u = Random.insideUnitCircle;
                Vector3 off = axisX * (u.x * halfX) + axisZ * (u.y * halfZ);
                Vector3 pos = centre + off;
                pos.y += Random.Range(0.3f, Mathf.Max(0.6f, height));
                Vector3 dir = new Vector3(off.x, 0f, off.z);
                float m = dir.magnitude;
                dir = m > 0.05f ? dir / m : new Vector3(u.x, 0f, u.y);
                Vector3 vel = dir * Random.Range(1.2f, 4.2f) + Vector3.up * Random.Range(0.4f, 2.2f);
                Puff(pos, vel, size * Random.Range(0.7f, 1.35f), Random.Range(1.5f, 2.6f));
            }
        }

        // ------------------------------------------------ debris ------------------------------------------------

        /// <summary>
        /// Throws count pooled chunks out of a footprint. They take their look from mats (cycled; null entries and a
        /// null array fall back to plain stone), bounce on the ground for debrisLifetime seconds and shrink away.
        /// </summary>
        public void SpawnDebris(Vector3 centre, Vector3 axisX, Vector3 axisZ, float halfX, float halfZ, float height, int count, Material[] mats, float size)
        {
            int n = debrisBodies.Length;
            if (n == 0 || count <= 0 || !InRange(centre)) return;
            for (int k = 0; k < count; k++)
            {
                int i = debrisNext;
                debrisNext = (debrisNext + 1) % n;
                Rigidbody rb = debrisBodies[i];
                if (rb == null) continue;

                Vector2 u = Random.insideUnitCircle;
                Vector3 off = axisX * (u.x * halfX) + axisZ * (u.y * halfZ);
                Vector3 pos = centre + off;
                pos.y += Random.Range(0.5f, Mathf.Max(0.9f, height));

                GameObject go = rb.gameObject;
                if (go.activeSelf) go.SetActive(false);
                Transform t = rb.transform;
                t.SetPositionAndRotation(pos, Random.rotation);
                Vector3 scale = debrisBaseScale[i] * (size * Random.Range(0.75f, 1.3f));
                debrisSpawnScale[i] = scale;
                t.localScale = scale;

                if (i < debrisRenderers.Length && debrisRenderers[i] != null)
                {
                    Material m = mats != null && mats.Length > 0 ? mats[k % mats.Length] : null;
                    if (m == null) m = stoneMaterial;
                    if (m != null) debrisRenderers[i].sharedMaterial = m;
                }

                go.SetActive(true);
                Vector3 dir = new Vector3(off.x, 0f, off.z);
                float mag = dir.magnitude;
                dir = mag > 0.05f ? dir / mag : new Vector3(u.x, 0f, u.y);
                rb.linearVelocity = dir * Random.Range(2f, 6f) + Vector3.up * Random.Range(3f, 7.5f);
                rb.angularVelocity = Random.insideUnitSphere * 9f;

                if (debrisTimer[i] <= 0f) debrisLive++;
                debrisTimer[i] = debrisLifetime * Random.Range(0.85f, 1.1f);
            }
        }

        // ------------------------------------------------ rubble ------------------------------------------------

        /// <summary>Puts a low rubble heap over a fallen structure's footprint. Returns a handle for ReleaseRubble (-1 = none free).</summary>
        public int ShowRubble(Vector3 centre, Vector3 axisX, Vector3 axisZ, float halfX, float halfZ, float height, Material mat)
        {
            for (int i = 0; i < rubble.Length; i++)
            {
                if (rubbleUsed[i] || rubble[i] == null) continue;
                rubbleUsed[i] = true;
                Transform t = rubble[i];
                Vector3 fwd = new Vector3(axisZ.x, 0f, axisZ.z);
                Quaternion rot = fwd.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(fwd, Vector3.up) : Quaternion.identity;
                float y = RegionMap.GroundHeight(centre.x, centre.z) - 0.08f;
                t.SetPositionAndRotation(new Vector3(centre.x, y, centre.z), rot);
                t.localScale = new Vector3(Mathf.Max(0.9f, halfX) * 1.08f, Mathf.Clamp(height * 0.16f, 0.6f, 1.6f), Mathf.Max(0.9f, halfZ) * 1.08f);
                if (rubbleRenderers[i] != null)
                {
                    Material m = mat != null ? mat : stoneMaterial;
                    if (m != null) rubbleRenderers[i].sharedMaterial = m;
                }
                t.gameObject.SetActive(true);
                return i;
            }
            return -1;
        }

        public void ReleaseRubble(int handle)
        {
            if (handle < 0 || handle >= rubble.Length) return;
            rubbleUsed[handle] = false;
            if (rubble[handle] != null) rubble[handle].gameObject.SetActive(false);
        }

        // ------------------------------------------------ reset ------------------------------------------------

        /// <summary>New run: everything back in the pools, cracks and rubble gone.</summary>
        public void ResetAll()
        {
            for (int i = 0; i < rings.Length; i++)
                if (rings[i] != null && rings[i].Active) rings[i].Hide();
            ringsActive = 0;

            for (int i = 0; i < cracks.Length; i++)
                if (cracks[i] != null && cracks[i].InUse) cracks[i].Hide();
            crackNext = 0;
            cracksOpening = 0;

            for (int i = 0; i < debrisTimer.Length; i++)
            {
                debrisTimer[i] = 0f;
                Rigidbody rb = debrisBodies[i];
                if (rb == null) continue;
                if (rb.gameObject.activeSelf) rb.gameObject.SetActive(false);
                rb.transform.localScale = debrisBaseScale[i];
            }
            debrisLive = 0;

            for (int i = 0; i < rubble.Length; i++)
            {
                rubbleUsed[i] = false;
                if (rubble[i] != null && rubble[i].gameObject.activeSelf) rubble[i].gameObject.SetActive(false);
            }

            if (dustPuffs != null) dustPuffs.Clear();
            if (dustTrickle != null) dustTrickle.Clear();
        }
    }
}
