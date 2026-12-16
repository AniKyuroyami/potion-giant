using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Top-right panel: the weather now (icon + name), the forecast line while G.Weather.ForecastVisible
    /// ("next: Storm in 12 s") and the wave's bonus objective with its state (active / tick / cross + progress).
    /// Polled five times a second; text is rebuilt only when what it shows changes.
    /// </summary>
    [DisallowMultipleComponent]
    public class HudWeatherPanel : MonoBehaviour
    {
        [Header("Weather now")]
        public Image weatherIcon;
        public Text weatherName;
        public RectTransform weatherPop;
        [Tooltip("Indexed by WeatherKind: Clear, Overcast, Rain, Fog, Storm, Snow.")] public Sprite[] weatherIcons = new Sprite[6];

        [Header("Forecast (last seconds before a change)")]
        public CanvasGroup forecastGroup;
        public Image forecastIcon;
        public Text forecastText;

        [Header("Bonus objective")]
        public CanvasGroup objectiveGroup;
        public Image objectiveIcon;
        public RectTransform objectivePop;
        public Text objectiveText;
        public GameObject objectiveProgressRoot;
        public Image objectiveProgressFill;
        public Sprite activeSprite;
        public Sprite completedSprite;
        public Sprite failedSprite;
        public Color activeColor = new Color(1f, 0.80f, 0.25f, 1f);
        public Color completedColor = new Color(0.35f, 0.85f, 0.45f, 1f);
        public Color failedColor = new Color(0.95f, 0.30f, 0.28f, 1f);
        public Color textColor = new Color(0.96f, 0.95f, 0.92f, 1f);
        public Color textFailedColor = new Color(0.72f, 0.72f, 0.78f, 1f);

        const int WeatherCount = 6;
        static readonly string[] fallbackNames = { "Clear", "Overcast", "Rain", "Fog", "Storm", "Snow" };

        readonly string[] names = new string[WeatherCount];
        bool ready, forecastOn, objectiveOn;
        float poll, weatherPopTime = -10f, objectivePopTime = -10f;
        float appliedWeatherScale = 1f, appliedObjectiveScale = 1f;
        int shownWeather = -1, shownNext = -1, shownNextSecs = -1, shownState = -1, shownProgress = -1;
        BonusObjective shownObjective;
        string shownObjectiveText;

        void Awake()
        {
            ready = weatherIcon != null && weatherName != null && weatherPop != null && forecastGroup != null && forecastIcon != null
                    && forecastText != null && objectiveGroup != null && objectiveIcon != null && objectivePop != null
                    && objectiveText != null && objectiveProgressRoot != null && objectiveProgressFill != null;
            if (!ready)
            {
                Debug.LogWarning("[PG] HudWeatherPanel: missing references, component disabled.");
                enabled = false;
                return;
            }
            for (int i = 0; i < WeatherCount; i++) names[i] = fallbackNames[i];
            forecastGroup.alpha = 0f;
            objectiveGroup.alpha = 0f;
        }

        void Start()
        {
            // The database is assigned in another object's Awake, so read the display names here.
            GameDatabase db = GameDatabase.Active;
            if (db == null) return;
            for (int i = 0; i < WeatherCount; i++)
            {
                WeatherState state = db.Weather((WeatherKind)i);
                if (state != null && !string.IsNullOrEmpty(state.displayName)) names[i] = state.displayName;
            }
        }

        void OnEnable()
        {
            GameEvents.ObjectiveChanged += HandleObjective;
            GameEvents.WeatherChanged += HandleWeatherChanged;
            GameEvents.RunStarted += HandleRunStarted;
        }

        void OnDisable()
        {
            GameEvents.ObjectiveChanged -= HandleObjective;
            GameEvents.WeatherChanged -= HandleWeatherChanged;
            GameEvents.RunStarted -= HandleRunStarted;
        }

        void HandleObjective(BonusObjective o) { poll = 0f; }
        void HandleWeatherChanged(WeatherKind from, WeatherKind to) { poll = 0f; }

        void HandleRunStarted()
        {
            poll = 0f;
            shownWeather = -1;
            shownNext = -1;
            shownNextSecs = -1;
            shownObjective = null;
            shownObjectiveText = null;
            shownState = -1;
            shownProgress = -1;
        }

        void Update()
        {
            if (!HudController.Visible) return;
            float dt = Time.deltaTime;
            float now = Time.time;
            poll -= Time.unscaledDeltaTime;
            if (poll <= 0f)
            {
                poll = 0.2f;
                RefreshWeather(now);
                RefreshObjective(G.Progress.Objective, now);
            }
            HudUtil.Fade(forecastGroup, forecastOn ? 1f : 0f, 4f, dt);
            HudUtil.Fade(objectiveGroup, objectiveOn ? 1f : 0f, 4f, dt);
            HudUtil.SetScale(weatherPop, ref appliedWeatherScale, 1f + 0.18f * HudUtil.Pop(now - weatherPopTime, 0.4f));
            HudUtil.SetScale(objectivePop, ref appliedObjectiveScale, 1f + 0.6f * HudUtil.Pop(now - objectivePopTime, 0.4f));
        }

        Sprite IconFor(int kind)
        {
            if (weatherIcons != null && kind < weatherIcons.Length && weatherIcons[kind] != null) return weatherIcons[kind];
            GameDatabase db = GameDatabase.Active;
            if (db == null) return null;
            WeatherState state = db.Weather((WeatherKind)kind);
            return state != null ? state.icon : null;
        }

        void RefreshWeather(float now)
        {
            IWeather w = G.Weather;
            int cur = Mathf.Clamp((int)w.Current, 0, WeatherCount - 1);
            if (cur != shownWeather)
            {
                if (shownWeather >= 0) weatherPopTime = now;
                shownWeather = cur;
                weatherName.text = names[cur];
                Sprite s = IconFor(cur);
                weatherIcon.sprite = s;
                weatherIcon.enabled = s != null;
            }

            int next = Mathf.Clamp((int)w.Next, 0, WeatherCount - 1);
            forecastOn = w.ForecastVisible && next != cur;
            if (!forecastOn) return;
            int secs = Mathf.Max(0, Mathf.CeilToInt(w.TimeToNext));
            if (next == shownNext && secs == shownNextSecs) return;
            if (next != shownNext)
            {
                Sprite s = IconFor(next);
                forecastIcon.sprite = s;
                forecastIcon.enabled = s != null;
            }
            shownNext = next;
            shownNextSecs = secs;
            forecastText.text = "next: " + names[next] + " in " + HudText.Seconds(secs);   // once a second while the forecast shows
        }

        void RefreshObjective(BonusObjective o, float now)
        {
            if (o == null || string.IsNullOrEmpty(o.text))
            {
                objectiveOn = false;
                shownObjective = null;
                shownObjectiveText = null;
                return;
            }
            objectiveOn = true;
            if (!ReferenceEquals(o, shownObjective) || !ReferenceEquals(o.text, shownObjectiveText))
            {
                shownObjective = o;
                shownObjectiveText = o.text;
                objectiveText.text = o.text;
                shownState = -1;
                shownProgress = -1;
            }

            int state = (int)o.state;
            if (state != shownState)
            {
                if (shownState >= 0) objectivePopTime = now;
                shownState = state;
                if (o.state == ObjectiveState.Completed)
                {
                    objectiveIcon.sprite = completedSprite;
                    objectiveIcon.color = completedColor;
                    objectiveText.color = completedColor;
                    objectiveProgressFill.color = completedColor;
                }
                else if (o.state == ObjectiveState.Failed)
                {
                    objectiveIcon.sprite = failedSprite;
                    objectiveIcon.color = failedColor;
                    objectiveText.color = textFailedColor;
                    objectiveProgressFill.color = failedColor;
                }
                else
                {
                    objectiveIcon.sprite = activeSprite;
                    objectiveIcon.color = activeColor;
                    objectiveText.color = textColor;
                    objectiveProgressFill.color = activeColor;
                }
            }

            int progress = o.state == ObjectiveState.Completed ? 100
                : o.state == ObjectiveState.Failed ? 0
                : Mathf.RoundToInt(Mathf.Clamp01(o.progress01) * 100f);
            if (progress != shownProgress)
            {
                shownProgress = progress;
                objectiveProgressFill.fillAmount = progress * 0.01f;
                HudUtil.SetActive(objectiveProgressRoot, progress > 0);
            }
        }
    }
}
