using UnityEngine;

namespace PotionGiant
{
    /// <summary>Shared colour rules for bottles, trails and rings.</summary>
    public static class PotionLook
    {
        /// <summary>The unreadable "?" bottle in fog.</summary>
        public static readonly Color Hidden = new Color(0.62f, 0.62f, 0.68f, 1f);
        /// <summary>An empty bottle in the giant's hand between throws. Deliberately not a potion colour.</summary>
        public static readonly Color Empty = new Color(0.14f, 0.13f, 0.18f, 1f);

        /// <summary>The potion's colour: its definition asset when a database is loaded, else the catalogue default.</summary>
        public static Color Of(PotionType type)
        {
            PotionDefinition d = PotionCatalog.Definition(type);
            Color c = d != null ? d.color : PotionCatalog.Color(type);
            c.a = 1f;
            return c;
        }

        /// <summary>What the player may see of a throw right now: grey while its colour is hidden and it has not landed.</summary>
        public static Color Shown(PotionThrow t)
        {
            if (t == null) return Hidden;
            return t.colourHidden && !t.landed ? Hidden : Of(t.type);
        }
    }

    /// <summary>
    /// The thrown bottle. Flies a ballistic-looking arc from the giant's hand to the target, spinning, with a trail and a
    /// landing ring on the ground. On impact: smash sound, a burst of toon puffs in the potion's colour, camera shake
    /// scaled by distance, then the GameManager is called back to start the disaster.
    /// Pooled: four instances live under Systems/Pools, inactive.
    /// </summary>
    [DisallowMultipleComponent]
    public class PotionProjectile : MonoBehaviour
    {
        [Header("Parts (assigned by FlowPart)")]
        public Transform bottle;
        public MeshRenderer bottleRenderer;
        public TrailRenderer trail;
        [Tooltip("Toon cloud puffs. Its children (shards) play with it.")] public ParticleSystem burst;
        public ParticleSystem shards;

        [Header("Flight")]
        [Tooltip("Height of the arc above the straight line to the target.")] public float apexHeight = WaveMath.ArcApex;
        public float spinDegreesPerSecond = 400f;
        [Tooltip("The bottle grows slightly as it comes down, so the hit feels heavy.")] public float endScale = 1.15f;
        [Tooltip("Seconds the instance stays busy after impact while the burst plays.")] public float burstSeconds = 2.4f;

        [Header("Impact shake")]
        public float shakeNear = 3f;
        public float shakeFar = 0.3f;
        public float shakeRange = 150f;

        enum State { Idle, Flying, Bursting }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        MaterialPropertyBlock block;
        bool prepared;
        State state = State.Idle;
        PotionThrow current;
        LandingRing ring;
        System.Action<PotionThrow> onLanded;
        Vector3 from, to, spinAxis;
        float duration, elapsed, burstTimer, glowPhase;
        Color color;
        Vector3 bottleBaseScale = Vector3.one;

        /// <summary>Flying or still playing its impact burst.</summary>
        public bool InUse { get { return state != State.Idle; } }
        public bool Flying { get { return state == State.Flying; } }
        public PotionThrow Throw { get { return current; } }

        /// <summary>One-off setup. Safe to call while the object is inactive (pooled objects never ran Awake).</summary>
        public void Prepare()
        {
            if (prepared) return;
            prepared = true;
            block = new MaterialPropertyBlock();
            if (bottle != null) bottleBaseScale = bottle.localScale;
        }

        /// <summary>Starts the flight. <paramref name="landingRing"/> may be null; <paramref name="landed"/> is called once on impact.</summary>
        public void Launch(PotionThrow t, Vector3 start, LandingRing landingRing, System.Action<PotionThrow> landed)
        {
            Prepare();
            if (state != State.Idle) Cancel();
            if (t == null) return;

            current = t;
            ring = landingRing;
            onLanded = landed;
            from = start;
            to = t.target;
            duration = Mathf.Max(0.05f, t.flightDuration);
            elapsed = 0f;
            glowPhase = 0f;
            color = PotionLook.Shown(t);
            // A different tumble for every throw, but never a spin around the bottle's own neck (it would look static).
            float a = t.id * 2.399963f;
            spinAxis = new Vector3(Mathf.Cos(a), 0.25f, Mathf.Sin(a)).normalized;

            transform.SetPositionAndRotation(from, Quaternion.identity);
            if (bottle != null)
            {
                bottle.localPosition = Vector3.zero;
                bottle.localRotation = Quaternion.identity;
                bottle.localScale = bottleBaseScale;
                bottle.gameObject.SetActive(true);
            }
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (burst != null) burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (trail != null)
            {
                trail.Clear();
                trail.startColor = new Color(color.r, color.g, color.b, 0.9f);
                trail.endColor = new Color(color.r, color.g, color.b, 0f);
                trail.emitting = true;
            }
            ApplyBottleColor(1.2f);
            if (ring != null) ring.Show(to, t.colourHidden ? Color.white : color);
            state = State.Flying;
        }

        /// <summary>Stops everything at once and returns to the pool without calling back (run reset).</summary>
        public void Cancel()
        {
            onLanded = null;
            current = null;
            state = State.Idle;
            if (ring != null) { ring.Hide(); ring = null; }
            if (trail != null) { trail.emitting = false; trail.Clear(); }
            if (burst != null) burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (state == State.Flying)
            {
                elapsed += dt;
                float u = elapsed / duration;
                if (u >= 1f) { Impact(); return; }
                transform.position = WaveMath.ArcPoint(from, to, apexHeight, u);
                if (bottle != null)
                {
                    bottle.Rotate(spinAxis, spinDegreesPerSecond * dt, Space.Self);
                    bottle.localScale = bottleBaseScale * Mathf.Lerp(1f, endScale, u * u);
                }
                glowPhase += dt * Mathf.Lerp(8f, 26f, u);
                ApplyBottleColor(1.1f + 0.5f * Mathf.Sin(glowPhase) + 0.8f * u);
                if (ring != null) ring.SetProgress(u);
            }
            else if (state == State.Bursting)
            {
                burstTimer -= dt;
                if (burstTimer <= 0f)
                {
                    state = State.Idle;
                    current = null;
                    gameObject.SetActive(false);
                }
            }
        }

        void Impact()
        {
            PotionThrow t = current;
            System.Action<PotionThrow> callback = onLanded;
            onLanded = null;
            state = State.Bursting;
            burstTimer = burstSeconds;

            transform.position = to;
            if (bottle != null) bottle.gameObject.SetActive(false);
            if (trail != null) trail.emitting = false;

            // The colour is no secret any more once it lands.
            Color real = PotionLook.Of(t.type);
            Color pale = Color.Lerp(real, Color.white, 0.45f);
            if (burst != null)
            {
                ParticleSystem.MainModule main = burst.main;
                main.startColor = new ParticleSystem.MinMaxGradient(real, pale);
                if (shards != null)
                {
                    ParticleSystem.MainModule shardMain = shards.main;
                    shardMain.startColor = new ParticleSystem.MinMaxGradient(pale, Color.white);
                }
                burst.Play(true);
            }
            if (ring != null)
            {
                ring.SetColor(real);
                ring.Impact();
                ring = null;    // it fades out and pools itself
            }

            G.Audio.PlayAt(Sfx.PotionSmash, to);
            float near = 1f - Mathf.Clamp01(Vector3.Distance(G.Player.Position, to) / Mathf.Max(1f, shakeRange));
            G.Player.Shake(Mathf.Lerp(shakeFar, shakeNear, near * near), 0.35f + 0.4f * near);

            if (callback != null) callback(t);
        }

        void ApplyBottleColor(float glow)
        {
            if (bottleRenderer == null) return;
            block.SetColor(BaseColorId, color);
            block.SetColor(EmissionColorId, new Color(color.r * glow, color.g * glow, color.b * glow, 1f));
            bottleRenderer.SetPropertyBlock(block, 0);
        }
    }
}
