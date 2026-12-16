using System;
using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Base of the screens that open on top of another one and return to it (Settings, Shop, Stats). The component sits
    /// on the screen root, which is inactive until Open is called. Whoever opens it passes what to do when it closes.
    /// </summary>
    public abstract class MenuSubScreen : MonoBehaviour
    {
        public MenuScreen screen;
        public Button backButton;

        Action onClosed;

        public bool IsOpen { get { return screen != null && screen.IsOpen; } }

        protected virtual void Awake()
        {
            if (backButton != null) backButton.onClick.AddListener(Back);
        }

        /// <summary>Shows the screen. closed runs once when the player backs out of it (may be null).</summary>
        public void Open(Action closed)
        {
            onClosed = closed;
            if (screen != null) screen.Show();
        }

        /// <summary>Back button, Esc or gamepad east.</summary>
        public virtual void Back()
        {
            if (!IsOpen) return;
            screen.Hide();
            Action cb = onClosed;
            onClosed = null;
            if (cb != null) cb();
        }

        /// <summary>Closes without the fade and without telling the opener (run ended / restarted underneath).</summary>
        public void CloseInstant()
        {
            onClosed = null;
            if (screen != null) screen.HideInstant();
        }
    }
}
