using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Pause menu (Game scene). Esc or gamepad start opens it while a run is active; Esc, start or gamepad east close it.
    /// Lives on an always-active object under UI; the panel it drives (Canvas/Pause) is inactive until it opens.
    /// </summary>
    [DisallowMultipleComponent]
    public class PauseMenu : MonoBehaviour
    {
        public MenuScreen screen;
        [Tooltip("The shared settings screen. Opens on top of the pause panel and returns to it.")] public SettingsScreen settings;

        public Button resumeButton;
        public Button settingsButton;
        public Button quitButton;
        [Tooltip("One line under the title: wave and how many coins are at stake.")] public Text infoText;
        [Tooltip("Small line on the quit button: what quitting costs right now.")] public Text quitWarningText;

        bool open;
        Action backToPause;

        /// <summary>The pause menu (or the settings opened from it) is up.</summary>
        public bool IsOpen { get { return open; } }

        void Awake()
        {
            backToPause = ReturnToPause;
            if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
            if (settingsButton != null) settingsButton.onClick.AddListener(OpenSettings);
            if (quitButton != null) quitButton.onClick.AddListener(Quit);
        }

        void OnEnable()
        {
            GameEvents.RunStarted += CloseInstant;
            GameEvents.RunEnded += HandleRunEnded;
        }

        void OnDisable()
        {
            GameEvents.RunStarted -= CloseInstant;
            GameEvents.RunEnded -= HandleRunEnded;
        }

        void Update()
        {
            // Something else ended the pause (restart, automated test): do not stay on screen over a running game.
            if (open && !G.Flow.Paused)
            {
                CloseInstant();
                return;
            }

            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;
            bool esc = kb != null && kb.escapeKey.wasPressedThisFrame;
            bool start = pad != null && pad.startButton.wasPressedThisFrame;
            bool east = pad != null && pad.buttonEast.wasPressedThisFrame;

            if (!open)
            {
                if ((esc || start) && G.Flow.RunActive) Pause();
                return;
            }
            if (settings != null && settings.IsOpen)
            {
                if (start) Resume();
                else if (esc || east) settings.Back();
                return;
            }
            if (esc || start || east) Resume();
        }

        // ------------------------------------------------ open / close ------------------------------------------------

        public void Pause()
        {
            if (open || !G.Flow.RunActive) return;
            G.Flow.SetPaused(true);
            if (!G.Flow.Paused) return;
            open = true;
            UiState.Push();
            FillIn();
            if (screen != null) screen.Show();
        }

        public void Resume()
        {
            if (!open) return;
            if (settings != null && settings.IsOpen) settings.CloseInstant();
            if (screen != null) screen.Hide();
            Release();
            G.Flow.SetPaused(false);
        }

        void OpenSettings()
        {
            if (!open || settings == null || settings.IsOpen) return;
            if (screen != null) screen.Hide();
            settings.Open(backToPause);
        }

        void ReturnToPause()
        {
            if (open && screen != null) screen.Show(true);
        }

        void Quit()
        {
            if (!open) return;
            CloseInstant();
            G.Flow.QuitToMenu();
        }

        void HandleRunEnded(RunSummary summary) { CloseInstant(); }

        void CloseInstant()
        {
            if (settings != null && settings.gameObject.activeSelf) settings.CloseInstant();
            if (screen != null && screen.gameObject.activeSelf) screen.HideInstant();
            Release();
        }

        void Release()
        {
            if (!open) return;
            open = false;
            UiState.Pop();
            EventSystem es = EventSystem.current;
            if (es != null && !es.alreadySelecting) es.SetSelectedGameObject(null);
        }

        // ------------------------------------------------ text ------------------------------------------------

        void FillIn()
        {
            int coins = G.Progress.UnbankedCoins;
            int wave = G.Flow.Wave;
            if (infoText != null)
            {
                string where = wave > 0 ? "Wave " + wave : "Get ready";
                if (G.Flow.IsDailyRun) where = "Daily Run  -  " + where;
                infoText.text = coins > 0 ? where + "  -  " + coins.ToString("N0") + " coins not banked" : where;
            }
            if (quitWarningText != null)
                quitWarningText.text = coins > 0 ? "your " + coins.ToString("N0") + " unbanked coins are lost" : "unbanked coins are lost";
        }
    }
}
