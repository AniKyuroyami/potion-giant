using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Top-left panel: wave number, unbanked coins (counts up, pops when coins are awarded) with the streak
    /// multiplier, and the banked total underneath.
    /// </summary>
    [DisallowMultipleComponent]
    public class HudRunPanel : MonoBehaviour
    {
        public Text waveText;
        public RectTransform wavePop;
        public Text coinsText;
        public RectTransform coinsPop;
        public Text multiplierText;
        public RectTransform multiplierPop;
        public Text bankedText;

        [Header("Floating +N when coins are awarded")]
        public RectTransform gainRect;
        public CanvasGroup gainGroup;
        public Text gainText;
        public float gainRise = 30f;
        public float gainSeconds = 1.2f;

        const string BeforeFirstWave = "GET READY";

        bool ready;
        int shownWave = -1, shownCoins = -1, shownMult = -1, shownBanked = -1, gainAmount;
        float coinsAnim, coinPopTime = -10f, multPopTime = -10f, wavePopTime = -10f, gainTime = -10f;
        float appliedCoinScale = 1f, appliedMultScale = 1f, appliedWaveScale = 1f;
        Vector2 gainBase;

        void Awake()
        {
            ready = waveText != null && wavePop != null && coinsText != null && coinsPop != null && multiplierText != null
                    && multiplierPop != null && bankedText != null && gainRect != null && gainGroup != null && gainText != null;
            if (!ready)
            {
                Debug.LogWarning("[PG] HudRunPanel: missing references, component disabled.");
                enabled = false;
                return;
            }
            gainBase = gainRect.anchoredPosition;
            gainGroup.alpha = 0f;
        }

        void OnEnable()
        {
            GameEvents.CoinsAwarded += HandleCoins;
            GameEvents.RunStarted += HandleRunStarted;
        }

        void OnDisable()
        {
            GameEvents.CoinsAwarded -= HandleCoins;
            GameEvents.RunStarted -= HandleRunStarted;
        }

        void HandleCoins(int amount)
        {
            if (!ready || amount <= 0) return;
            float now = Time.time;
            gainAmount = now - gainTime < 0.6f ? gainAmount + amount : amount;
            gainTime = now;
            coinPopTime = now;
            gainText.text = "+" + gainAmount.ToString();   // only when coins are awarded, never per frame
        }

        void HandleRunStarted()
        {
            coinsAnim = 0f;
            shownWave = -1;
            shownCoins = -1;
            shownMult = -1;
            shownBanked = -1;
            gainTime = -10f;
            coinPopTime = multPopTime = wavePopTime = -10f;
        }

        void Update()
        {
            if (!HudController.Visible) return;
            float dt = Time.deltaTime;
            float now = Time.time;

            int wave = G.Flow.Wave;
            if (wave != shownWave)
            {
                if (shownWave >= 0 && wave > shownWave) wavePopTime = now;
                shownWave = wave;
                waveText.text = wave > 0 ? HudText.Wave(wave) : BeforeFirstWave;
            }

            IProgression prog = G.Progress;
            float target = prog.UnbankedCoins;
            if (target <= coinsAnim) coinsAnim = target;
            else coinsAnim = Mathf.MoveTowards(coinsAnim, target, Mathf.Max(40f, (target - coinsAnim) * 4f) * dt);
            int coins = Mathf.RoundToInt(coinsAnim);
            if (coins != shownCoins)
            {
                shownCoins = coins;
                coinsText.text = HudText.Int(coins);
            }

            int mult = Mathf.RoundToInt(prog.Multiplier * 100f);
            if (mult != shownMult)
            {
                if (shownMult > 0 && mult > shownMult) multPopTime = now;
                shownMult = mult;
                multiplierText.text = HudText.Multiplier(mult);
            }

            int banked = prog.Coins;
            if (banked != shownBanked)
            {
                shownBanked = banked;
                bankedText.text = "banked  " + banked.ToString();
            }

            HudUtil.SetScale(coinsPop, ref appliedCoinScale, 1f + 0.35f * HudUtil.Pop(now - coinPopTime, 0.3f));
            HudUtil.SetScale(multiplierPop, ref appliedMultScale, 1f + 0.40f * HudUtil.Pop(now - multPopTime, 0.4f));
            HudUtil.SetScale(wavePop, ref appliedWaveScale, 1f + 0.25f * HudUtil.Pop(now - wavePopTime, 0.4f));

            float age = now - gainTime;
            if (age >= 0f && age < gainSeconds)
            {
                float k = age / gainSeconds;
                gainRect.anchoredPosition = new Vector2(gainBase.x, gainBase.y + gainRise * k);
                HudUtil.SetAlpha(gainGroup, k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f);
            }
            else HudUtil.SetAlpha(gainGroup, 0f);
        }
    }
}
