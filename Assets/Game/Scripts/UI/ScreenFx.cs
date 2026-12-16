using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Full-screen images under the HUD: blue under water, green haze in the acid fog, frost creeping in from the
    /// edges with the cold meter, a red vignette on damage and a heartbeat vignette at low health.
    /// Each image is switched off completely while it is invisible, so it costs nothing.
    /// </summary>
    [DisallowMultipleComponent]
    public class ScreenFx : MonoBehaviour
    {
        [Header("Tints")]
        public Image waterTint;
        [Tooltip("Dark blue edges on top of the flat tint.")] public Image waterEdge;
        public Image acidTint;
        public Image acidEdge;
        public Image frost;
        [Range(0f, 1f)] public float waterAlpha = 0.34f;
        [Range(0f, 1f)] public float acidAlpha = 0.22f;
        [Range(0f, 1f)] public float frostAlpha = 0.9f;

        [Header("Damage")]
        public Image damageVignette;
        [Range(0f, 1f)] public float damageAlpha = 0.75f;
        [Tooltip("Damage that gives a full-strength flash.")] public float fullFlashDamage = 30f;

        [Header("Low health")]
        public Image lowHealthVignette;
        public float lowHealth = 30f;
        [Range(0f, 1f)] public float lowHealthAlpha = 0.55f;
        [Tooltip("Heartbeats per second at the threshold and just before death.")] public float beatSlow = 1.0f;
        public float beatFast = 1.9f;

        bool ready;
        float water, acid, cold, flash, low, beatPhase;

        void Awake()
        {
            ready = waterTint != null && waterEdge != null && acidTint != null && acidEdge != null && frost != null
                    && damageVignette != null && lowHealthVignette != null;
            if (!ready)
            {
                Debug.LogWarning("[PG] ScreenFx: missing references, component disabled.");
                enabled = false;
                return;
            }
            ClearNow();
        }

        void OnEnable()
        {
            GameEvents.PlayerDamaged += HandleDamaged;
            GameEvents.RunReset += HandleReset;
        }

        void OnDisable()
        {
            GameEvents.PlayerDamaged -= HandleDamaged;
            GameEvents.RunReset -= HandleReset;
        }

        void HandleDamaged(DamageInfo info)
        {
            if (info.amount <= 0f) return;
            // A single hit flashes by its size; damage over time arrives in small steps and settles at a steady glow.
            flash = Mathf.Min(1f, Mathf.Max(flash, 0.22f) + info.amount / Mathf.Max(1f, fullFlashDamage));
        }

        void HandleReset()
        {
            if (ready) ClearNow();
        }

        void ClearNow()
        {
            water = acid = cold = flash = low = beatPhase = 0f;
            Apply(0f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            IPlayer p = G.Player;
            bool live = p.Exists && p.IsAlive;

            // Going under is a hard cut in reality, so the tint snaps in quickly and clears a little slower.
            water = Mathf.MoveTowards(water, p.HeadUnderwater ? 1f : 0f, (p.HeadUnderwater ? 10f : 4f) * dt);
            acid = Mathf.MoveTowards(acid, p.InAcidFog ? 1f : 0f, 2.5f * dt);
            cold = HudUtil.Smooth(cold, Mathf.Clamp01(p.Cold01), 6f, dt);
            if (cold < 0.004f) cold = 0f;
            flash = Mathf.Max(0f, flash - (0.35f + flash * 1.9f) * dt);

            float max = p.MaxHealth > 0.01f ? p.MaxHealth : 100f;
            float threshold = lowHealth / 100f * max;
            float danger = live && p.Health < threshold ? 1f - Mathf.Clamp01(p.Health / threshold) : 0f;
            bool isLow = live && p.Health < threshold;
            low = Mathf.MoveTowards(low, isLow ? 1f : 0f, 2f * dt);
            if (low > 0f) beatPhase = Mathf.Repeat(beatPhase + Mathf.Lerp(beatSlow, beatFast, danger) * dt, 1f);
            Apply(Mathf.Lerp(0.55f, 1f, danger));
        }

        void Apply(float lowStrength)
        {
            float t = Time.time;
            HudUtil.SetGraphicAlpha(waterTint, water * waterAlpha);
            HudUtil.SetGraphicAlpha(waterEdge, water * (0.75f + 0.10f * Mathf.Sin(t * 1.7f)));
            HudUtil.SetGraphicAlpha(acidTint, acid * (acidAlpha + 0.04f * Mathf.Sin(t * 2.3f)));
            HudUtil.SetGraphicAlpha(acidEdge, acid * (0.70f + 0.15f * Mathf.Sin(t * 1.3f)));
            float f = cold * cold * (3f - 2f * cold);
            HudUtil.SetGraphicAlpha(frost, f * frostAlpha);
            HudUtil.SetGraphicAlpha(damageVignette, flash * damageAlpha);
            HudUtil.SetGraphicAlpha(lowHealthVignette, low * lowHealthAlpha * lowStrength * (0.35f + 0.65f * Heartbeat(beatPhase)));
        }

        /// <summary>Two quick thumps, then a pause. phase 0..1, result 0..1.</summary>
        static float Heartbeat(float phase)
        {
            return Mathf.Max(Thump(phase, 0.00f), 0.75f * Thump(phase, 0.24f));
        }

        static float Thump(float phase, float start)
        {
            float x = phase - start;
            if (x < 0f) return 0f;
            float rise = x / 0.06f;
            return rise < 1f ? rise : Mathf.Exp(-(x - 0.06f) * 9f);
        }
    }
}
