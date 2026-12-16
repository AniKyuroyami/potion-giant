using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Main menu scene logic: Play / Daily Run / Shop / Stats / Settings / Quit, the profile card, the fade to and from
    /// black, and Esc / gamepad east = back. Lives on an always-active object next to the canvas; the screens it
    /// drives are children of the canvas.
    /// </summary>
    public class MenuController : MonoBehaviour
    {
        public GameDatabase database;

        [Header("Screens")]
        public MenuScreen mainScreen;
        public ShopScreen shop;
        public StatsScreen stats;
        public SettingsScreen settings;

        [Header("Main buttons")]
        public Button playButton;
        public Button dailyButton;
        public Button shopButton;
        public Button statsButton;
        public Button settingsButton;
        public Button quitButton;
        [Tooltip("Small line on the Daily Run button: today's best wave.")] public Text dailyBestText;

        [Header("Profile card")]
        public Text coinsText;
        public Text levelText;
        public Text xpText;
        public Image xpFill;
        public Text nextUnlockText;
        public Text bestWaveText;

        [Header("Polish")]
        [Tooltip("Full-screen black image: fades out when the menu opens and in before the game loads.")] public CanvasGroup sceneFade;
        public float fadeInTime = 0.6f;
        public float fadeOutTime = 0.3f;
        public RectTransform title;
        public float titleBob = 5f;

        Action backToMain;
        bool loading;
        int fadeDir;            // -1 clearing, +1 going to black, 0 idle
        float fade;
        Vector2 titleRest;
        bool titleRestKnown;

        void Awake()
        {
            if (database != null) GameDatabase.Active = database;
            backToMain = ReturnToMain;

            if (playButton != null) playButton.onClick.AddListener(Play);
            if (dailyButton != null) dailyButton.onClick.AddListener(PlayDaily);
            if (shopButton != null) shopButton.onClick.AddListener(OpenShop);
            if (statsButton != null) statsButton.onClick.AddListener(OpenStats);
            if (settingsButton != null) settingsButton.onClick.AddListener(OpenSettings);
            if (quitButton != null) quitButton.onClick.AddListener(Quit);
        }

        void OnEnable()
        {
            GameEvents.ProfileChanged += Refresh;
            GameEvents.SettingsChanged += Refresh;
        }

        void OnDisable()
        {
            GameEvents.ProfileChanged -= Refresh;
            GameEvents.SettingsChanged -= Refresh;
        }

        void Start()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            UiState.Clear();

            if (title != null)
            {
                titleRest = title.anchoredPosition;
                titleRestKnown = true;
            }
            Refresh();
            if (mainScreen != null) mainScreen.Show();
            if (sceneFade != null)
            {
                sceneFade.gameObject.SetActive(true);
                sceneFade.blocksRaycasts = false;
                sceneFade.interactable = false;
                fade = 1f;
                sceneFade.alpha = 1f;
                fadeDir = -1;
            }
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (fadeDir != 0 && sceneFade != null)
            {
                fade = Mathf.Clamp01(fade + fadeDir * dt / Mathf.Max(0.01f, fadeDir > 0 ? fadeOutTime : fadeInTime));
                sceneFade.alpha = fade;
                if (fadeDir < 0 && fade <= 0f) fadeDir = 0;
                else if (fadeDir > 0 && fade >= 1f)
                {
                    fadeDir = 0;
                    LoadGame();
                    return;
                }
            }

            if (titleRestKnown && titleBob > 0f)
                title.anchoredPosition = new Vector2(titleRest.x, titleRest.y + Mathf.Sin(Time.unscaledTime * 0.9f) * titleBob);

            if (loading) return;
            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;
            bool back = (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            if (!back) return;
            if (settings != null && settings.IsOpen) settings.Back();
            else if (shop != null && shop.IsOpen) shop.Back();
            else if (stats != null && stats.IsOpen) stats.Back();
        }

        // ------------------------------------------------ buttons ------------------------------------------------

        void Play() { StartGame(false); }
        void PlayDaily() { StartGame(true); }

        void StartGame(bool daily)
        {
            if (loading) return;
            loading = true;
            G.StartDailyRun = daily;
            if (mainScreen != null && mainScreen.group != null) mainScreen.group.interactable = false;
            if (sceneFade != null && fadeOutTime > 0.01f)
            {
                sceneFade.blocksRaycasts = true;
                fadeDir = 1;
            }
            else LoadGame();
        }

        void LoadGame() { SceneManager.LoadScene(G.GameScene); }

        void OpenShop() { OpenSub(shop); }
        void OpenStats() { OpenSub(stats); }
        void OpenSettings() { OpenSub(settings); }

        void OpenSub(MenuSubScreen sub)
        {
            if (loading || sub == null || sub.IsOpen) return;
            if (mainScreen != null) mainScreen.Hide();
            sub.Open(backToMain);
        }

        void ReturnToMain()
        {
            Refresh();
            if (mainScreen != null) mainScreen.Show(true);
        }

        void Quit()
        {
            if (loading) return;
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        // ------------------------------------------------ profile card ------------------------------------------------

        void Refresh()
        {
            IProgression p = G.Progress;
            SaveData d = SaveSystem.Data;
            bool live = !(p is NullProgression);   // no progression system in the scene: show what the save file says

            int coins = live ? p.Coins : d.coins;
            int level = live ? p.Level : d.level;
            bool max = live && (p.Level >= p.MaxLevel || p.XpToNextLevel <= 0);
            string next = live ? p.NextUnlockName : "";

            if (coinsText != null) coinsText.text = coins.ToString("N0");
            if (levelText != null) levelText.text = "LEVEL " + level;
            if (xpFill != null) xpFill.fillAmount = max ? 1f : (live ? Mathf.Clamp01(p.LevelProgress01) : 0f);
            if (xpText != null) xpText.text = max ? "max level" : (live ? p.XpToNextLevel + " XP to next level" : "");
            if (nextUnlockText != null)
            {
                if (!max && !string.IsNullOrEmpty(next)) nextUnlockText.text = "next: " + next;
                else nextUnlockText.text = G.Settings.unlockEverything ? "next: everything is unlocked (testing)" : "next: everything is unlocked";
            }
            if (bestWaveText != null) bestWaveText.text = d.bestWave > 0 ? "Best wave  " + d.bestWave : "Best wave  -";

            if (dailyBestText != null)
            {
                int today = DailyBestToday();
                dailyBestText.text = today > 0 ? "today's best: wave " + today : "not played today";
            }
        }

        /// <summary>Best wave of today's Daily Run, 0 if it has not been played today.</summary>
        public static int DailyBestToday()
        {
            SaveData d = SaveSystem.Data;
            if (d.dailyBest <= 0 || string.IsNullOrEmpty(d.dailyDate)) return 0;
            IProgression p = G.Progress;
            if (!(p is NullProgression))
            {
                int seed = p.DailySeed;   // yyyymmdd
                if (SameDay(d.dailyDate, seed / 10000, seed / 100 % 100, seed % 100)) return d.dailyBest;
            }
            DateTime now = DateTime.Now;
            if (SameDay(d.dailyDate, now.Year, now.Month, now.Day)) return d.dailyBest;
            DateTime utc = DateTime.UtcNow;
            if (SameDay(d.dailyDate, utc.Year, utc.Month, utc.Day)) return d.dailyBest;
            return 0;
        }

        static bool SameDay(string date, int year, int month, int day)
        {
            string s = year.ToString("0000") + "-" + month.ToString("00") + "-" + day.ToString("00");
            return string.Equals(date, s, StringComparison.Ordinal);
        }
    }
}
