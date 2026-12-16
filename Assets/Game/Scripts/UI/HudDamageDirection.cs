using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Red arcs around the middle of the screen that point at where damage came from. Each arc stays locked to the
    /// world position of its source, so it turns as the player turns, and fades after a second. Repeated hits from the
    /// same direction refresh one arc instead of stacking.
    /// </summary>
    [DisallowMultipleComponent]
    public class HudDamageDirection : MonoBehaviour
    {
        [Tooltip("Pivots at the screen centre; the arc graphic is a child placed above the pivot.")] public RectTransform[] pivots = new RectTransform[0];
        public Image[] arcs = new Image[0];
        public float seconds = 1f;
        [Range(0f, 1f)] public float maxAlpha = 0.9f;
        [Tooltip("A hit within this many degrees of a live arc refreshes it.")] public float mergeDegrees = 28f;

        bool ready;
        int live;
        Vector3[] source;
        float[] age;
        float[] strength;
        float[] scale;
        bool[] on;

        void Awake()
        {
            ready = pivots != null && arcs != null && pivots.Length > 0 && pivots.Length == arcs.Length;
            for (int i = 0; ready && i < pivots.Length; i++) if (pivots[i] == null || arcs[i] == null) ready = false;
            if (!ready)
            {
                Debug.LogWarning("[PG] HudDamageDirection: missing references, component disabled.");
                enabled = false;
                return;
            }
            int n = pivots.Length;
            source = new Vector3[n];
            age = new float[n];
            strength = new float[n];
            scale = new float[n];
            on = new bool[n];
            for (int i = 0; i < n; i++) scale[i] = 1f;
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

        void HandleReset()
        {
            if (ready) ClearNow();
        }

        void ClearNow()
        {
            for (int i = 0; i < pivots.Length; i++)
            {
                on[i] = false;
                HudUtil.SetActive(pivots[i].gameObject, false);
            }
            live = 0;
        }

        void HandleDamaged(DamageInfo info)
        {
            if (!ready || !info.hasSource || info.amount <= 0f) return;
            Vector3 pos = G.Player.Position;
            // Directly on top of the player: no meaningful direction, the vignette says enough.
            if (HudUtil.FlatDistance(pos, info.source) < 0.4f) return;
            float bearing = HudUtil.Bearing(pos, info.source);

            int slot = -1;
            float oldest = -1f;
            for (int i = 0; i < pivots.Length; i++)
            {
                if (on[i] && Mathf.Abs(Mathf.DeltaAngle(bearing, HudUtil.Bearing(pos, source[i]))) < mergeDegrees) { slot = i; break; }
            }
            if (slot < 0)
            {
                for (int i = 0; i < pivots.Length; i++)
                {
                    float a = on[i] ? age[i] : 1000f;
                    if (a > oldest) { oldest = a; slot = i; }
                }
                strength[slot] = 0f;
            }
            if (!on[slot])
            {
                on[slot] = true;
                live++;
                HudUtil.SetActive(pivots[slot].gameObject, true);
            }
            source[slot] = info.source;
            age[slot] = 0f;
            strength[slot] = Mathf.Clamp(Mathf.Max(strength[slot], 0.55f + info.amount / 40f), 0f, 1f);
            Apply(slot, pos, G.Player.YawDeg);
        }

        void Update()
        {
            if (live == 0) return;
            float dt = Time.deltaTime;
            Vector3 pos = G.Player.Position;
            float yaw = G.Player.YawDeg;
            for (int i = 0; i < pivots.Length; i++)
            {
                if (!on[i]) continue;
                age[i] += dt;
                if (age[i] >= seconds)
                {
                    on[i] = false;
                    live--;
                    HudUtil.SetActive(pivots[i].gameObject, false);
                    continue;
                }
                Apply(i, pos, yaw);
            }
        }

        void Apply(int i, Vector3 pos, float yaw)
        {
            float k = Mathf.Clamp01(age[i] / seconds);
            float angle = Mathf.DeltaAngle(yaw, HudUtil.Bearing(pos, source[i]));
            pivots[i].localRotation = Quaternion.Euler(0f, 0f, -angle);
            HudUtil.SetScale(pivots[i], ref scale[i], 1f + 0.15f * HudUtil.Pop(age[i], 0.2f));
            float fade = k < 0.35f ? 1f : 1f - (k - 0.35f) / 0.65f;
            HudUtil.SetGraphicAlpha(arcs[i], fade * strength[i] * maxAlpha);
        }
    }
}
