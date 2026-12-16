using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Root of the in-run HUD (Canvas/HUD). Owns the CanvasGroup that hides the whole HUD while no run is active
    /// (menu, death, banked, end screen). The HUD is saved visible in the scene so it can be seen in the editor;
    /// it hides itself in Awake and fades in when the run starts.
    /// </summary>
    [DisallowMultipleComponent]
    public class HudController : MonoBehaviour
    {
        public CanvasGroup group;
        [Tooltip("Alpha change per second when the HUD shows or hides.")] public float fadeSpeed = 5f;

        /// <summary>True while a run is active and the HUD is on screen. The other HUD parts skip their work when false.</summary>
        public static bool Visible { get; private set; }

        float alpha;

        void Awake()
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            Visible = false;
            alpha = 0f;
            if (group != null)
            {
                group.alpha = 0f;
                group.interactable = false;
                group.blocksRaycasts = false;
            }
        }

        void OnDisable() { Visible = false; }

        void Update()
        {
            bool want = G.Flow.RunActive;
            Visible = want;
            float target = want ? 1f : 0f;
            if (alpha == target) return;
            alpha = Mathf.MoveTowards(alpha, target, fadeSpeed * Time.unscaledDeltaTime);
            if (group != null) group.alpha = alpha;
        }
    }
}
