using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Settings screen, the same build in the main menu and in the pause menu. Every change is written to
    /// SaveSystem.Data.settings and announced with GameEvents.SettingsChanged straight away, so it applies live.
    /// Toggles and buttons save to disk at once; slider drags save 0.3 s after the last movement (and on close),
    /// so dragging a slider does not write the file sixty times a second.
    /// </summary>
    public class SettingsScreen : MenuSubScreen
    {
        [Header("Sliders")]
        public Slider sensitivitySlider;
        public Text sensitivityValue;
        public Slider fovSlider;
        public Text fovValue;
        public Slider volumeSlider;
        public Text volumeValue;

        [Header("Toggles")]
        public Toggle invertYToggle;
        public Toggle unlockToggle;

        [Header("Quality: Low, Medium, High")]
        public Button[] qualityButtons = new Button[0];
        public Image[] qualityImages = new Image[0];
        public Color qualityOnColor = new Color(0.46f, 0.20f, 0.66f, 1f);
        public Color qualityOffColor = new Color(0.20f, 0.17f, 0.28f, 0.96f);

        [Header("Reset progress (main menu only; all optional)")]
        public GameObject resetNormal;
        public Button resetButton;
        public GameObject confirmRoot;
        public Button confirmYesButton;
        public Button confirmNoButton;
        public Text statusText;

        const float SaveDelay = 0.3f;

        bool dirty;
        float saveAt;
        bool confirming;
        int shownSensitivity = -1, shownFov = -1, shownVolume = -1;

        protected override void Awake()
        {
            base.Awake();
            if (sensitivitySlider != null) sensitivitySlider.onValueChanged.AddListener(OnSensitivity);
            if (fovSlider != null) fovSlider.onValueChanged.AddListener(OnFov);
            if (volumeSlider != null) volumeSlider.onValueChanged.AddListener(OnVolume);
            if (invertYToggle != null) invertYToggle.onValueChanged.AddListener(OnInvertY);
            if (unlockToggle != null) unlockToggle.onValueChanged.AddListener(OnUnlockEverything);
            for (int i = 0; i < qualityButtons.Length; i++)
            {
                int index = i;
                if (qualityButtons[i] != null) qualityButtons[i].onClick.AddListener(() => SetQuality(index));
            }
            if (resetButton != null) resetButton.onClick.AddListener(AskReset);
            if (confirmYesButton != null) confirmYesButton.onClick.AddListener(ConfirmReset);
            if (confirmNoButton != null) confirmNoButton.onClick.AddListener(CancelReset);
        }

        void OnEnable()
        {
            LoadFromSave();
            SetConfirm(false, false);
            if (statusText != null) statusText.text = "";
        }

        void OnDisable() { Flush(); }

        void Update()
        {
            if (dirty && Time.unscaledTime >= saveAt) Flush();
        }

        public override void Back()
        {
            if (confirming)
            {
                SetConfirm(false, true);
                return;
            }
            Flush();
            base.Back();
        }

        // ------------------------------------------------ load ------------------------------------------------

        void LoadFromSave()
        {
            GameSettings s = G.Settings;
            shownSensitivity = shownFov = shownVolume = -1;
            if (sensitivitySlider != null) sensitivitySlider.SetValueWithoutNotify(s.mouseSensitivity);
            if (fovSlider != null) fovSlider.SetValueWithoutNotify(s.fov);
            if (volumeSlider != null) volumeSlider.SetValueWithoutNotify(s.masterVolume);
            if (invertYToggle != null) invertYToggle.SetIsOnWithoutNotify(s.invertY);
            if (unlockToggle != null) unlockToggle.SetIsOnWithoutNotify(s.unlockEverything);
            ShowSensitivity(s.mouseSensitivity);
            ShowFov(s.fov);
            ShowVolume(s.masterVolume);
            ShowQuality(s.quality);
        }

        void ShowSensitivity(float v)
        {
            int k = Mathf.RoundToInt(v * 20f);
            if (k == shownSensitivity) return;
            shownSensitivity = k;
            if (sensitivityValue != null) sensitivityValue.text = (k / 20f).ToString("0.00", CultureInfo.InvariantCulture);
        }

        void ShowFov(float v)
        {
            int k = Mathf.RoundToInt(v);
            if (k == shownFov) return;
            shownFov = k;
            if (fovValue != null) fovValue.text = k.ToString(CultureInfo.InvariantCulture);
        }

        void ShowVolume(float v)
        {
            int k = Mathf.RoundToInt(v * 100f);
            if (k == shownVolume) return;
            shownVolume = k;
            if (volumeValue != null) volumeValue.text = k.ToString(CultureInfo.InvariantCulture) + "%";
        }

        void ShowQuality(int quality)
        {
            for (int i = 0; i < qualityImages.Length; i++)
                if (qualityImages[i] != null) qualityImages[i].color = i == quality ? qualityOnColor : qualityOffColor;
        }

        // ------------------------------------------------ changes ------------------------------------------------

        void OnSensitivity(float v)
        {
            float r = Mathf.Clamp(Mathf.Round(v * 20f) / 20f, 0.2f, 3f);
            G.Settings.mouseSensitivity = r;
            ShowSensitivity(r);
            Changed(false);
        }

        void OnFov(float v)
        {
            float r = Mathf.Clamp(Mathf.Round(v), 60f, 100f);
            G.Settings.fov = r;
            ShowFov(r);
            Changed(false);
        }

        void OnVolume(float v)
        {
            float r = Mathf.Clamp01(v);
            G.Settings.masterVolume = r;
            ShowVolume(r);
            Changed(false);
        }

        void OnInvertY(bool on)
        {
            G.Settings.invertY = on;
            Changed(true);
        }

        void OnUnlockEverything(bool on)
        {
            G.Settings.unlockEverything = on;
            Changed(true);
        }

        void SetQuality(int quality)
        {
            quality = Mathf.Clamp(quality, 0, 2);
            ShowQuality(quality);
            if (G.Settings.quality == quality) return;
            G.Settings.quality = quality;
            Changed(true);
        }

        void Changed(bool saveNow)
        {
            if (saveNow)
            {
                dirty = false;
                SaveSystem.Save();
            }
            else
            {
                dirty = true;
                saveAt = Time.unscaledTime + SaveDelay;
            }
            GameEvents.RaiseSettingsChanged();
        }

        void Flush()
        {
            if (!dirty) return;
            dirty = false;
            SaveSystem.Save();
        }

        // ------------------------------------------------ reset progress ------------------------------------------------

        void AskReset()
        {
            if (statusText != null) statusText.text = "";
            SetConfirm(true, true);
        }

        void CancelReset() { SetConfirm(false, true); }

        void ConfirmReset()
        {
            Flush();
            SaveSystem.ResetProgress();          // keeps the settings
            SetConfirm(false, true);
            if (statusText != null) statusText.text = "Progress erased. Your settings were kept.";
            GameEvents.RaiseProfileChanged();    // the save data object was replaced: everyone showing the profile must re-read it
            GameEvents.RaiseSettingsChanged();
            LoadFromSave();
        }

        void SetConfirm(bool on, bool moveFocus)
        {
            if (confirmRoot == null) on = false;   // no reset row in this scene
            confirming = on;
            if (confirmRoot != null) confirmRoot.SetActive(on);
            if (resetNormal != null) resetNormal.SetActive(!on);
            if (!moveFocus) return;
            if (on && confirmNoButton != null) UiButtonFx.SelectSilently(confirmNoButton.gameObject);   // the safe answer is focused
            else if (!on && resetButton != null) UiButtonFx.SelectSilently(resetButton.gameObject);
        }
    }
}
