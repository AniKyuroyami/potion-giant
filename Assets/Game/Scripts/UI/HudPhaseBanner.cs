using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Centre-bottom phase banner: "GET READY 5" during the countdown, "WAVE 4" for a moment when a wave starts and
    /// "CALM 6 s" between waves. The number is its own Text so it can pop each second without rebuilding the title.
    /// </summary>
    [DisallowMultipleComponent]
    public class HudPhaseBanner : MonoBehaviour
    {
        public CanvasGroup group;
        public Text title;
        public Text number;
        public Text subtitle;
        [Tooltip("Gap between the title and the number.")] public float gap = 18f;
        [Tooltip("How long the WAVE N banner stays when a wave starts.")] public float waveBannerSeconds = 2.6f;
        public Color countdownColor = new Color(1f, 0.80f, 0.25f, 1f);
        public Color calmColor = new Color(0.35f, 0.85f, 0.45f, 1f);
        public Color waveColor = new Color(0.96f, 0.95f, 0.92f, 1f);

        const string GetReady = "GET READY", Calm = "CALM";
        const string CountdownSub = "The giant is choosing a potion...";
        const string WaveSub = "Watch the bottle, then follow the refuge marker";
        const string CalmSubDefault = "Catch your breath";
        const int Hidden = 0, Countdown = 1, CalmMode = 2, WaveMode = 3;

        bool ready;
        int mode = -1, shownNumber = -1;
        float waveTime = -100f, popTime = -10f, appliedNumberScale = 1f;
        string waveTitle = "WAVE 1";
        string calmSub = CalmSubDefault;

        void Awake()
        {
            ready = group != null && title != null && number != null && subtitle != null;
            if (!ready)
            {
                Debug.LogWarning("[PG] HudPhaseBanner: missing references, component disabled.");
                enabled = false;
                return;
            }
            group.alpha = 0f;
        }

        void OnEnable()
        {
            GameEvents.WaveStarted += HandleWaveStarted;
            GameEvents.WaveSurvived += HandleWaveSurvived;
            GameEvents.RunStarted += HandleRunStarted;
        }

        void OnDisable()
        {
            GameEvents.WaveStarted -= HandleWaveStarted;
            GameEvents.WaveSurvived -= HandleWaveSurvived;
            GameEvents.RunStarted -= HandleRunStarted;
        }

        void HandleWaveStarted(int wave)
        {
            waveTime = Time.time;
            waveTitle = HudText.Wave(wave);
            if (mode == WaveMode) mode = -1;   // refresh the title if a banner is already up
        }

        void HandleWaveSurvived(int wave)
        {
            calmSub = "Wave " + wave.ToString() + " survived. Catch your breath.";   // once per wave
            if (mode == CalmMode) mode = -1;
        }

        void HandleRunStarted()
        {
            waveTime = -100f;
            calmSub = CalmSubDefault;
            mode = -1;
        }

        void Update()
        {
            if (!HudController.Visible)
            {
                mode = -1;
                HudUtil.SetAlpha(group, 0f);
                return;
            }
            float now = Time.time;
            RunPhase phase = G.Flow.Phase;
            int want = Hidden;
            if (phase == RunPhase.Countdown) want = Countdown;
            else if (phase == RunPhase.Calm) want = CalmMode;
            else if (phase == RunPhase.Wave && now - waveTime < waveBannerSeconds) want = WaveMode;

            if (want != mode)
            {
                mode = want;
                shownNumber = -1;
                EnterMode(now);
            }

            if (mode == Countdown || mode == CalmMode)
            {
                int n = Mathf.Max(0, Mathf.CeilToInt(G.Flow.PhaseTimeLeft));
                if (n != shownNumber)
                {
                    shownNumber = n;
                    number.text = mode == Countdown ? HudText.Int(n) : HudText.Seconds(n);
                    popTime = now;
                    Layout();
                    // Last three seconds before something happens: an audible tick.
                    if (n > 0 && n <= 3 && !G.Flow.Paused) G.Audio.Play(Sfx.Countdown, mode == Countdown ? 0.9f : 0.5f);
                }
            }

            HudUtil.Fade(group, mode != Hidden ? 1f : 0f, 5f, Time.unscaledDeltaTime);
            float pop = mode == Countdown ? 0.45f : 0.2f;
            HudUtil.SetScale(number.rectTransform, ref appliedNumberScale, 1f + pop * HudUtil.Pop(now - popTime, 0.3f));
        }

        void EnterMode(float now)
        {
            if (mode == Countdown)
            {
                title.text = GetReady;
                title.color = countdownColor;
                subtitle.text = CountdownSub;
            }
            else if (mode == CalmMode)
            {
                title.text = Calm;
                title.color = calmColor;
                subtitle.text = calmSub;
            }
            else if (mode == WaveMode)
            {
                title.text = waveTitle;
                title.color = waveColor;
                subtitle.text = WaveSub;
                number.text = "";
                popTime = now;
                Layout();
            }
            // Hidden keeps the last text while it fades out.
        }

        /// <summary>Centres "TITLE  number" as one line. Called only when either text changes.</summary>
        void Layout()
        {
            float tw = title.preferredWidth;
            bool hasNumber = number.text.Length > 0;
            float nw = hasNumber ? number.preferredWidth : 0f;
            float g = hasNumber ? gap : 0f;
            float left = -(tw + g + nw) * 0.5f;
            RectTransform tr = title.rectTransform;
            Vector2 tp = tr.anchoredPosition;
            tp.x = left + tw * 0.5f;
            tr.anchoredPosition = tp;
            RectTransform nr = number.rectTransform;
            Vector2 np = nr.anchoredPosition;
            np.x = left + tw + g + nw * 0.5f;
            nr.anchoredPosition = np;
        }
    }
}
