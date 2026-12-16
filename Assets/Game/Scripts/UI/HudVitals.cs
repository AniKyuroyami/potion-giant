using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Bottom-left health and stamina bars, plus the breath and cold meters near the bottom centre that only appear
    /// while relevant. Reads G.Player every frame; text changes only when the shown integer changes.
    /// </summary>
    [DisallowMultipleComponent]
    public class HudVitals : MonoBehaviour
    {
        [Header("Health")]
        public RectTransform healthRoot;
        public Image healthFill;
        [Tooltip("Pale bar behind the fill that drains a moment after a hit, showing how much was lost.")] public Image healthGhost;
        [Tooltip("White overlay that flashes when damage lands.")] public Image healthFlash;
        public RectTransform heartIcon;
        public Text healthText;
        public Color healthHigh = new Color(0.35f, 0.85f, 0.45f, 1f);
        public Color healthMid = new Color(1f, 0.80f, 0.25f, 1f);
        public Color healthLow = new Color(0.95f, 0.30f, 0.28f, 1f);
        public float lowHealth = 30f;

        [Header("Stamina (fades out when full)")]
        public CanvasGroup staminaGroup;
        public Image staminaFill;
        public Color staminaColor = new Color(1f, 0.86f, 0.35f, 1f);
        public Color staminaEmptyColor = new Color(0.95f, 0.30f, 0.28f, 1f);

        [Header("Breath (only under water or while recovering)")]
        public RectTransform breathRoot;
        public CanvasGroup breathGroup;
        public Image breathFill;
        public Text breathLabel;
        public Color breathColor = new Color(0.30f, 0.62f, 0.98f, 1f);

        [Header("Cold (only while the cold meter is above zero)")]
        public RectTransform coldRoot;
        public CanvasGroup coldGroup;
        public Image coldFill;
        public Text coldLabel;
        public Color coldColor = new Color(0.72f, 0.90f, 1f, 1f);

        [Tooltip("Half the distance between the two meters when both are showing.")] public float meterSpacing = 155f;
        public Color dangerColor = new Color(0.95f, 0.30f, 0.28f, 1f);

        const string BreathText = "BREATH", DrowningText = "DROWNING", ColdText = "COLD", FreezingText = "FREEZING";

        bool ready;
        float ghost01 = 1f, ghostHold, flash, hitTime = -10f, staminaFullTime = 10f;
        int shownHp = -1, breathState = -1, coldState = -1;
        float appliedHealthScale = 1f, appliedHeartScale = 1f;
        float breathX, coldX, appliedBreathX = 99999f, appliedColdX = 99999f;

        void Awake()
        {
            ready = healthRoot != null && healthFill != null && healthGhost != null && healthFlash != null && heartIcon != null
                    && healthText != null && staminaGroup != null && staminaFill != null
                    && breathRoot != null && breathGroup != null && breathFill != null && breathLabel != null
                    && coldRoot != null && coldGroup != null && coldFill != null && coldLabel != null;
            if (!ready)
            {
                Debug.LogWarning("[PG] HudVitals: missing references, component disabled.");
                enabled = false;
                return;
            }
            breathGroup.alpha = 0f;
            coldGroup.alpha = 0f;
            staminaGroup.alpha = 0f;
            HudUtil.SetGraphicAlpha(healthFlash, 0f);
        }

        void OnEnable()
        {
            GameEvents.PlayerDamaged += HandleDamaged;
            GameEvents.RunStarted += HandleRunStarted;
        }

        void OnDisable()
        {
            GameEvents.PlayerDamaged -= HandleDamaged;
            GameEvents.RunStarted -= HandleRunStarted;
        }

        void HandleDamaged(DamageInfo info)
        {
            if (info.amount <= 0f) return;
            flash = Mathf.Min(1f, flash + info.amount / 12f);
            ghostHold = 0.45f;
            if (info.amount >= 3f) hitTime = Time.time;
        }

        void HandleRunStarted()
        {
            ghost01 = 1f;
            ghostHold = 0f;
            flash = 0f;
            hitTime = -10f;
            staminaFullTime = 10f;
            shownHp = -1;
        }

        void Update()
        {
            if (!HudController.Visible) return;
            IPlayer p = G.Player;
            float dt = Time.deltaTime;
            float now = Time.time;

            // ---------------- health ----------------
            float max = p.MaxHealth > 0.01f ? p.MaxHealth : 100f;
            float hp = Mathf.Max(0f, p.Health);
            float h01 = Mathf.Clamp01(hp / max);
            healthFill.fillAmount = h01;
            healthFill.color = h01 > 0.5f
                ? Color.Lerp(healthMid, healthHigh, (h01 - 0.5f) * 2f)
                : Color.Lerp(healthLow, healthMid, h01 * 2f);

            if (h01 < ghost01)
            {
                ghostHold -= dt;
                if (ghostHold <= 0f) ghost01 = Mathf.MoveTowards(ghost01, h01, 0.6f * dt);
            }
            else ghost01 = h01;
            healthGhost.fillAmount = ghost01;

            int hpInt = Mathf.CeilToInt(hp);
            if (hpInt != shownHp)
            {
                shownHp = hpInt;
                healthText.text = HudText.Int(hpInt);
            }

            if (flash > 0f)
            {
                flash -= flash * Mathf.Min(1f, 5f * dt);
                if (flash < 0.004f) flash = 0f;
            }
            HudUtil.SetGraphicAlpha(healthFlash, flash * 0.85f);
            HudUtil.SetScale(healthRoot, ref appliedHealthScale, 1f + 0.07f * HudUtil.Pop(now - hitTime, 0.25f));
            bool low = hp < lowHealth && hp > 0f;
            HudUtil.SetScale(heartIcon, ref appliedHeartScale, low ? 1f + 0.22f * Mathf.Max(0f, Mathf.Sin(now * 8f)) : 1f);

            // ---------------- stamina ----------------
            float s = Mathf.Clamp01(p.Stamina01);
            staminaFill.fillAmount = s;
            if (s >= 0.995f) staminaFullTime += dt; else staminaFullTime = 0f;
            HudUtil.Fade(staminaGroup, staminaFullTime > 0.8f ? 0f : 1f, 4f, dt);
            staminaFill.color = s < 0.2f ? Color.Lerp(staminaEmptyColor, staminaColor, Mathf.PingPong(now * 4f, 1f)) : staminaColor;

            // ---------------- breath ----------------
            float breath = Mathf.Clamp01(p.Breath01);
            bool under = p.HeadUnderwater;
            bool showBreath = under || breath < 0.995f;
            if (showBreath || breathGroup.alpha > 0f)
            {
                breathFill.fillAmount = breath;
                bool drowning = under && breath <= 0.001f;
                int state = drowning ? 1 : 0;
                if (state != breathState)
                {
                    breathState = state;
                    breathLabel.text = drowning ? DrowningText : BreathText;
                }
                bool blink = breath < 0.3f && Mathf.Repeat(now * 4f, 1f) < 0.5f;
                Color bc = blink ? dangerColor : breathColor;
                breathFill.color = bc;
                breathLabel.color = drowning ? dangerColor : breathColor;
            }
            HudUtil.Fade(breathGroup, showBreath ? 1f : 0f, 6f, dt);

            // ---------------- cold ----------------
            float cold = Mathf.Clamp01(p.Cold01);
            bool showCold = cold > 0.005f;
            if (showCold || coldGroup.alpha > 0f)
            {
                coldFill.fillAmount = cold;
                bool freezing = cold >= 0.995f;
                int state = freezing ? 1 : 0;
                if (state != coldState)
                {
                    coldState = state;
                    coldLabel.text = freezing ? FreezingText : ColdText;
                }
                bool blink = cold > 0.7f && Mathf.Repeat(now * 4f, 1f) < 0.5f;
                coldFill.color = blink ? Color.white : coldColor;
                coldLabel.color = freezing ? dangerColor : coldColor;
            }
            HudUtil.Fade(coldGroup, showCold ? 1f : 0f, 6f, dt);

            // The two meters sit side by side when both show, and centre when only one does.
            breathX = HudUtil.Smooth(breathX, showCold ? -meterSpacing : 0f, 12f, dt);
            coldX = HudUtil.Smooth(coldX, showBreath ? meterSpacing : 0f, 12f, dt);
            SetX(breathRoot, ref appliedBreathX, breathX);
            SetX(coldRoot, ref appliedColdX, coldX);
        }

        static void SetX(RectTransform rt, ref float applied, float x)
        {
            if (Mathf.Abs(x - applied) < 0.1f) return;
            applied = x;
            Vector2 p = rt.anchoredPosition;
            p.x = x;
            rt.anchoredPosition = p;
        }
    }
}
