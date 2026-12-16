using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// The giant's voice: one line at the bottom centre with a speaker tag ("GIANT:"), fed by GameEvents.Subtitle.
    /// The backplate fits the text. A new line replaces the current one.
    /// </summary>
    [DisallowMultipleComponent]
    public class SubtitleBar : MonoBehaviour
    {
        public RectTransform plate;
        public CanvasGroup group;
        public Text speaker;
        public Text line;
        public float maxLineWidth = 900f;
        public float padding = 26f;
        public float gap = 12f;
        public float minHeight = 46f;
        public float fadeIn = 0.15f;
        public float fadeOut = 0.4f;

        bool ready, showing;
        float age, duration;

        void Awake()
        {
            ready = plate != null && group != null && speaker != null && line != null;
            if (!ready)
            {
                Debug.LogWarning("[PG] SubtitleBar: missing references, component disabled.");
                enabled = false;
                return;
            }
            HideNow();
        }

        void OnEnable()
        {
            GameEvents.Subtitle += HandleSubtitle;
            GameEvents.RunReset += HandleReset;
        }

        void OnDisable()
        {
            GameEvents.Subtitle -= HandleSubtitle;
            GameEvents.RunReset -= HandleReset;
        }

        void HandleReset()
        {
            if (ready) HideNow();
        }

        void HideNow()
        {
            showing = false;
            group.alpha = 0f;
            HudUtil.SetActive(plate.gameObject, false);
        }

        void HandleSubtitle(string text, float seconds)
        {
            if (!ready) return;
            if (string.IsNullOrEmpty(text)) { HideNow(); return; }
            HudUtil.SetActive(plate.gameObject, true);
            line.text = text;
            Layout();
            showing = true;
            age = 0f;
            duration = Mathf.Max(0.8f, seconds);
        }

        /// <summary>Sizes the plate to "GIANT:  line". Only runs when the text changes.</summary>
        void Layout()
        {
            float tag = Mathf.Ceil(speaker.preferredWidth);
            float width = Mathf.Min(Mathf.Ceil(line.preferredWidth) + 2f, maxLineWidth);
            RectTransform lr = line.rectTransform;
            lr.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            float height = Mathf.Max(minHeight, Mathf.Ceil(line.preferredHeight) + 16f);
            plate.sizeDelta = new Vector2(padding * 2f + tag + gap + width, height);
            RectTransform sr = speaker.rectTransform;
            sr.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, tag + 2f);
            sr.anchoredPosition = new Vector2(padding, 0f);
            lr.anchoredPosition = new Vector2(padding + tag + gap, 0f);
        }

        void Update()
        {
            if (!showing) return;
            age += Time.deltaTime;
            if (age >= duration)
            {
                HideNow();
                return;
            }
            float a = Mathf.Clamp01(Mathf.Min(age / Mathf.Max(0.01f, fadeIn), (duration - age) / Mathf.Max(0.01f, fadeOut)));
            HudUtil.SetAlpha(group, a);
        }
    }
}
