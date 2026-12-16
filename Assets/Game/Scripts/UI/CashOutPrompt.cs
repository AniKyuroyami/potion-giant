using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// The decision at the heart of a run: after every wave a card offers to bank the unbanked coins and leave, or to
    /// keep going for a higher multiplier. Shown on CashOutOffered with a bar that drains over the offer; B or gamepad
    /// north takes the offer through G.Flow.BankAndLeave(). Closes on CashOutClosed.
    /// </summary>
    [DisallowMultipleComponent]
    public class CashOutPrompt : MonoBehaviour
    {
        public CanvasGroup group;
        public RectTransform card;
        [Tooltip("\"B\", or \"B / Y\" when a gamepad is connected.")] public Text keyText;
        public RectTransform keyCap;
        [Tooltip("\"BANK 340 COINS and leave\"")] public Text bankText;
        [Tooltip("\"or keep going: the next wave pays x2.00\"")] public Text keepText;
        public Text riskText;
        public Image drainFill;
        public Color drainColor = new Color(1f, 0.80f, 0.25f, 1f);
        public Color drainLowColor = new Color(0.95f, 0.30f, 0.28f, 1f);

        const string KeyOnly = "B", KeyAndPad = "B / Y";

        bool ready, open;
        float total = 5f, left, openTime = -10f, appliedScale = 1f, appliedKeyScale = 1f;
        int shownMultiplier = -1;

        /// <summary>True while the offer is on screen.</summary>
        public bool IsOpen { get { return open; } }

        void Awake()
        {
            ready = group != null && card != null && keyText != null && keyCap != null && bankText != null && keepText != null
                    && riskText != null && drainFill != null;
            if (!ready)
            {
                Debug.LogWarning("[PG] CashOutPrompt: missing references, component disabled.");
                enabled = false;
                return;
            }
            HideNow();
        }

        void OnEnable()
        {
            GameEvents.CashOutOffered += HandleOffered;
            GameEvents.CashOutClosed += HandleClosed;
            GameEvents.RunReset += HandleReset;
        }

        void OnDisable()
        {
            GameEvents.CashOutOffered -= HandleOffered;
            GameEvents.CashOutClosed -= HandleClosed;
            GameEvents.RunReset -= HandleReset;
        }

        void HandleOffered(int coins, float seconds)
        {
            if (!ready) return;
            open = true;
            total = Mathf.Max(0.1f, seconds);
            left = total;
            openTime = Time.time;
            shownMultiplier = -1;
            keyText.text = Gamepad.current != null ? KeyAndPad : KeyOnly;
            // Built once per offer, never per frame.
            bankText.text = "BANK <color=#FFCC40>" + coins.ToString() + (coins == 1 ? " COIN" : " COINS") + "</color> AND LEAVE";
            int lost = coins - coins / 2;
            riskText.text = "Dying loses half of them (" + lost.ToString() + ")";
            RefreshMultiplier();
            HudUtil.SetActive(card.gameObject, true);
        }

        void HandleClosed(bool banked) { open = false; }

        void HandleReset()
        {
            if (ready) HideNow();
        }

        void HideNow()
        {
            open = false;
            group.alpha = 0f;
            HudUtil.SetActive(card.gameObject, false);
        }

        void RefreshMultiplier()
        {
            int m = Mathf.RoundToInt(G.Progress.Multiplier * 100f);
            if (m == shownMultiplier) return;
            shownMultiplier = m;
            keepText.text = "or keep going: the next wave pays <color=#FFCC40>" + HudText.Multiplier(m) + "</color>";
        }

        void Update()
        {
            if (!open && group.alpha <= 0f) return;
            float dt = Time.deltaTime;
            float now = Time.time;

            if (open)
            {
                left -= dt;
                // The flow normally closes the offer; this covers a missed event.
                if (left < -0.5f || !G.Flow.RunActive) open = false;
                RefreshMultiplier();   // the streak may be updated a moment after the offer
                float k = Mathf.Clamp01(left / total);
                drainFill.fillAmount = k;
                drainFill.color = k < 0.35f ? Color.Lerp(drainLowColor, drainColor, Mathf.PingPong(now * 5f, 1f)) : drainColor;
                if (open && !G.Flow.Paused && !UiState.ModalOpen && now - openTime > 0.1f && BankPressed())
                {
                    G.Flow.BankAndLeave();
                }
            }

            HudUtil.Fade(group, open ? 1f : 0f, open ? 7f : 5f, Time.unscaledDeltaTime);
            HudUtil.SetScale(card, ref appliedScale, 1f + 0.12f * HudUtil.Pop(now - openTime, 0.35f));
            HudUtil.SetScale(keyCap, ref appliedKeyScale, open ? 1f + 0.06f * Mathf.Sin(now * 7f) : 1f);
            if (!open && group.alpha <= 0f) HudUtil.SetActive(card.gameObject, false);
        }

        static bool BankPressed()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.bKey.wasPressedThisFrame) return true;
            Gamepad pad = Gamepad.current;
            return pad != null && pad.buttonNorth.wasPressedThisFrame;
        }
    }
}
