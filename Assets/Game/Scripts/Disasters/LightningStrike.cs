using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// One pooled lightning strike. The pool is pre-built in the scene under
    /// Systems/Disasters/LightningDisaster/Strikes and every strike is inactive while idle.
    /// This component only owns the visuals: the pulsing warning circle, the jagged bolt and the electrified-water
    /// rings. LightningDisaster drives it (Arm -> TickWarning -> Fire -> TickBolt -> Hide) and applies the damage,
    /// sound and camera shake.
    /// </summary>
    public class LightningStrike : MonoBehaviour
    {
        public enum Phase { Idle, Warning, Bolt }

        public const int BoltPoints = 14;
        public const int BranchPoints = 6;

        const float BoltFlicker = 0.15f;    // seconds the bolt keeps re-randomising its shape
        const float BoltFade = 0.22f;       // then it thins out
        const float GlowFade = 0.35f;       // afterglow of the warning circle
        const float ShockTime = 0.45f;      // electrified ring racing out over the water
        const float ShockFade = 0.55f;
        const float RerollEvery = 0.045f;
        const float WaterLift = 0.08f;

        [Header("Warning circle (unit-radius meshes, scaled at runtime)")]
        public Transform ring;
        public Transform fill;
        public Transform fence;
        public Renderer ringRenderer;
        public Renderer fillRenderer;
        public Renderer fenceRenderer;

        [Header("Electrified water (flood + lightning combo)")]
        public Transform waterRing;
        public Transform waterShock;
        public Renderer waterRingRenderer;
        public Renderer waterShockRenderer;

        [Header("Bolt")]
        public LineRenderer bolt;
        public LineRenderer branch;
        public float boltWidth = 0.6f;
        public float branchWidth = 0.28f;

        [Header("Colours (additive, HDR)")]
        [ColorUsage(true, true)] public Color warnColor = new Color(1.00f, 0.78f, 0.08f, 1f);
        [ColorUsage(true, true)] public Color hotColor = new Color(1.70f, 1.55f, 1.10f, 1f);
        [ColorUsage(true, true)] public Color waterColor = new Color(0.30f, 0.95f, 1.30f, 1f);

        public Phase CurrentPhase { get; private set; }
        /// <summary>Where the bolt lands (world space).</summary>
        public Vector3 Point { get; private set; }
        public float Intensity { get; private set; }
        /// <summary>The warning is also telegraphing electrified water around the strike.</summary>
        public bool Electrify { get; private set; }
        public bool Stray { get; private set; }

        float radius = 4f, warnTime = 1f, waterRadius = 25f;
        float timer, pulse, rerollTimer;
        bool shock;
        Vector3 skyOffset;
        Vector3[] boltPts, branchPts;

        static MaterialPropertyBlock block;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        // ------------------------------------------------ warning ------------------------------------------------

        /// <summary>Starts the telegraph. ringY is the height the warning circle is drawn at (ground, deck or water).</summary>
        public void Arm(Vector3 point, float ringY, float strikeRadius, float warnSeconds, float intensity,
            bool electrify, float electrifyRadius, bool stray)
        {
            Point = point;
            Intensity = intensity;
            Electrify = electrify;
            Stray = stray;
            radius = Mathf.Max(0.5f, strikeRadius);
            warnTime = Mathf.Max(0.05f, warnSeconds);
            waterRadius = electrifyRadius;
            timer = 0f;
            pulse = 0f;
            shock = false;
            skyOffset = new Vector3(Random.Range(-28f, 28f), Random.Range(120f, 150f), Random.Range(-28f, 28f));
            if (boltPts == null)
            {
                boltPts = new Vector3[BoltPoints];
                branchPts = new Vector3[BranchPoints];
            }

            transform.SetPositionAndRotation(new Vector3(point.x, ringY, point.z), Quaternion.identity);
            if (ring != null) ring.localScale = new Vector3(radius, 1f, radius);
            Show(ring, true);
            Show(fill, true);
            Show(fence, true);
            Show(waterRing, electrify);
            Show(waterShock, false);
            if (bolt != null) bolt.enabled = false;
            if (branch != null) branch.enabled = false;

            CurrentPhase = Phase.Warning;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            ApplyWarning(0f);
        }

        /// <summary>Advances the telegraph. Returns true when the warning has run out and the bolt must land.</summary>
        public bool TickWarning(float dt)
        {
            timer += dt;
            float k = Mathf.Clamp01(timer / warnTime);
            pulse += dt * Mathf.Lerp(3.5f, 11f, k) * (Mathf.PI * 2f);   // the beat speeds up as the strike gets close
            ApplyWarning(k);
            return timer >= warnTime;
        }

        void ApplyWarning(float k)
        {
            float beat = 0.5f + 0.5f * Mathf.Sin(pulse);
            Color c = Color.Lerp(warnColor, hotColor, k * k);

            Tint(ringRenderer, c, Mathf.Lerp(0.55f, 1f, beat));

            // The fill grows from the centre and touches the ring exactly when the bolt lands: a readable countdown.
            if (fill != null)
            {
                float s = radius * Mathf.Max(0.03f, k);
                fill.localScale = new Vector3(s, 1f, s);
            }
            Tint(fillRenderer, c, 0.20f + 0.40f * k);

            // A low wall of light on the circle so it still reads on slopes, in grass and from a distance.
            if (fence != null) fence.localScale = new Vector3(radius, Mathf.Lerp(1.2f, 2.4f, k), radius);
            Tint(fenceRenderer, c, Mathf.Lerp(0.22f, 0.60f, beat));

            if (Electrify && waterRing != null)
            {
                waterRing.position = new Vector3(Point.x, Hazards.WaterLevel + WaterLift, Point.z);
                waterRing.localScale = new Vector3(waterRadius, 1f, waterRadius);
                Tint(waterRingRenderer, waterColor, Mathf.Lerp(0.30f, 0.90f, beat));
            }
        }

        // ------------------------------------------------ bolt ------------------------------------------------

        /// <summary>The bolt lands now. electrified = the water around the strike is live (shows the shock ring).</summary>
        public void Fire(bool electrified)
        {
            CurrentPhase = Phase.Bolt;
            timer = 0f;
            shock = electrified;
            if (boltPts == null)
            {
                boltPts = new Vector3[BoltPoints];
                branchPts = new Vector3[BranchPoints];
            }
            if (fill != null) fill.localScale = new Vector3(radius, 1f, radius);
            if (bolt != null) { bolt.positionCount = BoltPoints; bolt.enabled = true; }
            if (branch != null) { branch.positionCount = BranchPoints; branch.enabled = true; }
            Reroll();
            Show(waterRing, shock);
            Show(waterShock, shock);
            ApplyBolt();
        }

        /// <summary>Advances the bolt and its afterglow. Returns true when the strike is over and can go back to the pool.</summary>
        public bool TickBolt(float dt)
        {
            timer += dt;
            if (timer < BoltFlicker)
            {
                rerollTimer -= dt;
                if (rerollTimer <= 0f) Reroll();
            }
            ApplyBolt();
            float total = shock ? ShockTime + ShockFade : Mathf.Max(BoltFlicker + BoltFade, GlowFade);
            return timer >= total;
        }

        void ApplyBolt()
        {
            float w = timer < BoltFlicker
                ? Random.Range(0.75f, 1.15f)
                : Mathf.Clamp01(1f - (timer - BoltFlicker) / BoltFade);
            bool on = w > 0.01f;
            if (bolt != null)
            {
                if (bolt.enabled != on) bolt.enabled = on;
                if (on) bolt.widthMultiplier = boltWidth * w;
            }
            if (branch != null)
            {
                if (branch.enabled != on) branch.enabled = on;
                if (on) branch.widthMultiplier = branchWidth * w;
            }

            // The circle flashes white-hot and the wall of light shoots upward as it fades.
            float g = Mathf.Clamp01(1f - timer / GlowFade);
            Tint(ringRenderer, hotColor, g);
            Tint(fillRenderer, hotColor, 0.85f * g * g);
            Tint(fenceRenderer, hotColor, 0.75f * g);
            if (fence != null) fence.localScale = new Vector3(radius, 2.4f + 5f * (1f - g), radius);

            if (!shock) return;
            float y = Hazards.WaterLevel + WaterLift;
            float e = Mathf.Clamp01(timer / ShockTime);
            float eased = 1f - (1f - e) * (1f - e);
            float fade = timer <= ShockTime ? 1f : Mathf.Clamp01(1f - (timer - ShockTime) / ShockFade);
            if (waterShock != null)
            {
                float s = Mathf.Max(0.05f, waterRadius * eased);
                waterShock.position = new Vector3(Point.x, y, Point.z);
                waterShock.localScale = new Vector3(s, 1f, s);
            }
            Tint(waterShockRenderer, waterColor, fade);
            if (waterRing != null) waterRing.position = new Vector3(Point.x, y, Point.z);
            Tint(waterRingRenderer, waterColor, fade * Random.Range(0.45f, 1f));   // crackle
        }

        void Reroll()
        {
            rerollTimer = RerollEvery;
            Vector3 end = Point;
            Vector3 start = end + skyOffset;
            int last = BoltPoints - 1;
            for (int i = 0; i <= last; i++)
            {
                float t = i / (float)last;                      // 0 = sky, 1 = ground
                Vector3 p = Vector3.LerpUnclamped(start, end, t);
                if (i > 0 && i < last)
                {
                    float amp = 2f + 7f * Mathf.Sin(t * Mathf.PI);
                    p.x += Random.Range(-amp, amp);
                    p.z += Random.Range(-amp, amp);
                    p.y += Random.Range(-3f, 3f);
                }
                boltPts[i] = p;
            }
            if (bolt != null) bolt.SetPositions(boltPts);

            // A short fork peeling off the main channel.
            int k = Random.Range(5, last - 3);
            Vector3 b = boltPts[k];
            Vector3 dir = new Vector3(Random.Range(-1f, 1f), Random.Range(-0.9f, -0.3f), Random.Range(-1f, 1f)).normalized;
            for (int j = 0; j < BranchPoints; j++)
            {
                branchPts[j] = b;
                b += dir * Random.Range(5f, 9f);
                b.x += Random.Range(-2f, 2f);
                b.y += Random.Range(-1.5f, 1.5f);
                b.z += Random.Range(-2f, 2f);
            }
            if (branch != null) branch.SetPositions(branchPts);
        }

        // ------------------------------------------------ pool ------------------------------------------------

        /// <summary>Back to the pool.</summary>
        public void Hide()
        {
            CurrentPhase = Phase.Idle;
            if (bolt != null) bolt.enabled = false;
            if (branch != null) branch.enabled = false;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        static void Show(Transform t, bool on)
        {
            if (t == null) return;
            GameObject go = t.gameObject;
            if (go.activeSelf != on) go.SetActive(on);
        }

        static void Tint(Renderer r, Color c, float alpha)
        {
            if (r == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            c.a = alpha;
            block.SetColor(BaseColorId, c);
            r.SetPropertyBlock(block);
        }
    }
}
