using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// One potion card in the column on the left: icon inside a countdown ring, disaster name, target region, time left and
    /// one line of advice. A view only: HudPotionCards binds a PotionThrow to it and drives everything.
    /// </summary>
    [DisallowMultipleComponent]
    public class HudPotionCard : MonoBehaviour
    {
        public RectTransform root;
        public CanvasGroup group;
        [Tooltip("Thin strip in the potion colour.")] public Image accent;
        [Tooltip("Radial fill: drains until impact, then over the disaster's remaining time.")] public Image ring;
        public Image icon;
        public Text title;
        public Text target;
        public Text phase;
        public Text timer;
        public Text advice;

        // ---- runtime state, owned by HudPotionCards ----
        [System.NonSerialized] public PotionThrow bound;
        [System.NonSerialized] public bool seen;
        [System.NonSerialized] public bool snap;
        [System.NonSerialized] public float boundTime;
        [System.NonSerialized] public float startTime;
        [System.NonSerialized] public float popTime = -10f;
        [System.NonSerialized] public float alpha;
        [System.NonSerialized] public float y;       // distance down the column, eases towards slot
        [System.NonSerialized] public float slot;
        [System.NonSerialized] public int stateKey = -1;
        [System.NonSerialized] public int shownSeconds = -1;
        [System.NonSerialized] public Color ringColor = Color.white;
        [System.NonSerialized] public Vector2 appliedPosition = new Vector2(99999f, 99999f);
        [System.NonSerialized] public float appliedScale = 1f;

        public bool HasAllReferences
        {
            get
            {
                return root != null && group != null && accent != null && ring != null && icon != null && title != null
                       && target != null && phase != null && timer != null && advice != null;
            }
        }
    }
}
