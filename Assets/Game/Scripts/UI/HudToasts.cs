using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Small stack of short messages under the potion cards, fed by GameEvents.Toast. Each toast stays for
    /// 2.5 s. The entries are pooled objects saved in the scene; when all are busy the oldest is reused.
    /// </summary>
    [DisallowMultipleComponent]
    public class HudToasts : MonoBehaviour
    {
        [System.Serializable]
        public class Entry
        {
            public RectTransform rect;
            public CanvasGroup group;
            public Text text;
        }

        public Entry[] entries = new Entry[0];
        public float seconds = 2.5f;
        public float rowHeight = 40f;
        public float minWidth = 180f;
        public float maxWidth = 760f;
        [Tooltip("Space left and right of the text inside the pill.")] public float padding = 24f;

        bool ready;
        int liveCount;
        float[] age;
        float[] y;
        float[] appliedY;
        float[] appliedAlpha;
        bool[] live;

        void Awake()
        {
            ready = entries != null && entries.Length > 0;
            for (int i = 0; ready && i < entries.Length; i++)
                if (entries[i] == null || entries[i].rect == null || entries[i].group == null || entries[i].text == null) ready = false;
            if (!ready)
            {
                Debug.LogWarning("[PG] HudToasts: missing references, component disabled.");
                enabled = false;
                return;
            }
            int n = entries.Length;
            age = new float[n];
            y = new float[n];
            appliedY = new float[n];
            appliedAlpha = new float[n];
            live = new bool[n];
            ClearAll();
        }

        void OnEnable()
        {
            GameEvents.Toast += HandleToast;
            GameEvents.RunReset += HandleReset;
        }

        void OnDisable()
        {
            GameEvents.Toast -= HandleToast;
            GameEvents.RunReset -= HandleReset;
        }

        void HandleReset()
        {
            if (ready) ClearAll();
        }

        void ClearAll()
        {
            for (int i = 0; i < entries.Length; i++)
            {
                live[i] = false;
                entries[i].group.alpha = 0f;
                HudUtil.SetActive(entries[i].rect.gameObject, false);
            }
            liveCount = 0;
        }

        void HandleToast(string message)
        {
            if (!ready || string.IsNullOrEmpty(message)) return;

            int slot = -1;
            for (int i = 0; i < entries.Length; i++)
                if (!live[i]) { slot = i; break; }
            if (slot < 0)
            {
                float oldest = -1f;
                for (int i = 0; i < entries.Length; i++)
                    if (age[i] > oldest) { oldest = age[i]; slot = i; }
            }
            else liveCount++;

            Entry e = entries[slot];
            HudUtil.SetActive(e.rect.gameObject, true);
            e.text.text = message;
            float width = Mathf.Clamp(e.text.preferredWidth + padding * 2f, minWidth, maxWidth);
            Vector2 size = e.rect.sizeDelta;
            size.x = width;
            e.rect.sizeDelta = size;

            live[slot] = true;
            age[slot] = 0f;
            y[slot] = -(liveCount - 1) * rowHeight;   // starts at the bottom of the stack
            appliedY[slot] = 99999f;
            appliedAlpha[slot] = -1f;
            e.group.alpha = 0f;
        }

        void Update()
        {
            if (liveCount == 0) return;
            float dt = Time.deltaTime;
            for (int i = 0; i < entries.Length; i++)
            {
                if (!live[i]) continue;
                Entry e = entries[i];
                age[i] += dt;
                if (age[i] >= seconds)
                {
                    live[i] = false;
                    liveCount--;
                    e.group.alpha = 0f;
                    HudUtil.SetActive(e.rect.gameObject, false);
                    continue;
                }

                // Oldest toast on top, newer ones below it.
                int rank = 0;
                for (int k = 0; k < entries.Length; k++)
                    if (k != i && live[k] && (age[k] > age[i] || (age[k] == age[i] && k < i))) rank++;
                y[i] = HudUtil.Smooth(y[i], -rank * rowHeight, 14f, dt);
                if (Mathf.Abs(y[i] - appliedY[i]) > 0.1f)
                {
                    appliedY[i] = y[i];
                    Vector2 p = e.rect.anchoredPosition;
                    p.y = y[i];
                    e.rect.anchoredPosition = p;
                }

                float a = Mathf.Clamp01(Mathf.Min(age[i] / 0.15f, (seconds - age[i]) / 0.4f));
                if (Mathf.Abs(a - appliedAlpha[i]) > 0.01f || (a == 1f && appliedAlpha[i] != 1f))
                {
                    appliedAlpha[i] = a;
                    e.group.alpha = a;
                }
            }
        }
    }
}
