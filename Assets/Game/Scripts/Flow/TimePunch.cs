using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// A blink of slow motion that makes a close call land. It only ever touches Time.timeScale when the game runs at
    /// normal speed and is not paused, and it only puts the scale back while it still reads the value it wrote itself.
    /// Whoever else sets the scale in between (pause menu, restart, the automated playtest) therefore always wins.
    /// </summary>
    [DisallowMultipleComponent]
    public class TimePunch : MonoBehaviour
    {
        [Range(0.2f, 1f)] public float slowScale = 0.35f;
        [Tooltip("Real seconds. Longer than 0.15 s feels like a hitch.")] [Range(0.02f, 0.15f)] public float seconds = 0.13f;
        [Tooltip("Real seconds until the next one may start.")] public float cooldown = 1.2f;

        bool active;
        float endsAt, nextAt;

        public bool Active { get { return active; } }

        /// <summary>Starts the slow motion if it may. Returns true when it did.</summary>
        public bool Punch()
        {
            float now = Time.unscaledTime;
            if (active || now < nextAt || !isActiveAndEnabled) return false;
            if (G.Flow.Paused || !G.Flow.RunActive || !Mathf.Approximately(Time.timeScale, 1f)) return false;
            active = true;
            endsAt = now + seconds;
            nextAt = now + cooldown;
            Time.timeScale = slowScale;
            return true;
        }

        /// <summary>Somebody else has just taken over the time scale: forget about restoring it.</summary>
        public void Forget() { active = false; }

        void Update()
        {
            if (!active) return;
            if (!Mathf.Approximately(Time.timeScale, slowScale)) { active = false; return; }    // taken over
            if (Time.unscaledTime < endsAt) return;
            active = false;
            Time.timeScale = 1f;
        }

        void OnDisable()
        {
            if (active && Mathf.Approximately(Time.timeScale, slowScale)) Time.timeScale = 1f;
            active = false;
        }
    }
}
