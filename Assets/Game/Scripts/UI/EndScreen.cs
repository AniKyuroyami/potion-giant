using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// The end-of-run screen (Game scene): what killed you and how to avoid it, coins kept and lost, XP bar with level
    /// ups and unlocks, and "Run again" focused by default. Shown a beat after GameEvents.RunEnded, hidden the moment
    /// the next run starts. Everything is usable straight away: the reveal animation never blocks the buttons.
    /// Lives on an always-active object under UI; the panel it drives (Canvas/EndScreen) is inactive until then.
    /// </summary>
    [DisallowMultipleComponent]
    public class EndScreen : MonoBehaviour
    {
        public MenuScreen screen;
        [Tooltip("Seconds (unscaled) between the run ending and the screen appearing.")] public float delay = 1.2f;
        [Tooltip("The buttons ignore input for this long after the screen appears, so mashing jump while dying does not skip it.")] public float inputGuard = 0.4f;

        [Header("Headline")]
        public Text titleText;
        [Tooltip("Full-screen dim behind the panel; tinted by the outcome.")] public Image backdrop;
        public Image killerIcon;
        [Tooltip("Disc in the potion's colour, shown when there is no icon sprite.")] public Image killerSwatch;
        public Text causeText;
        public Text tipText;

        [Header("The run")]
        public Text waveText;
        public Text potionsText;
        public Text timeText;
        [Tooltip("\"NEW BEST WAVE\" badge.")] public RectTransform bestBadge;
        public GameObject dailyRow;
        public Text dailyText;

        [Header("Coins")]
        public Text coinsKeptLabel;
        public Text coinsKeptText;
        public Text coinsLostLabel;
        public Text coinsLostText;
        [Tooltip("All banked coins, this run included.")] public Text walletText;

        [Header("XP")]
        public Text levelText;
        public Text xpGainedText;
        public Image xpFill;
        public Text nextUnlockText;
        [Tooltip("\"LEVEL UP!\" badge.")] public RectTransform levelUpBadge;
        [Tooltip("One row per new unlock, top to bottom. Extra unlocks are summed up in the last row.")] public RectTransform[] unlockRows = new RectTransform[0];
        public Text[] unlockTexts = new Text[0];

        [Header("Buttons")]
        public Button runAgainButton;
        public Button mainMenuButton;

        [Header("Colours")]
        public Color diedColor = new Color(0.95f, 0.30f, 0.28f, 1f);
        public Color bankedColor = new Color(1.00f, 0.80f, 0.25f, 1f);
        public Color diedBackdrop = new Color(0.10f, 0.01f, 0.03f, 0.72f);
        public Color bankedBackdrop = new Color(0.05f, 0.03f, 0.10f, 0.72f);
        public Color quietColor = new Color(0.72f, 0.72f, 0.78f, 1f);
        public Color xpColor = new Color(0.72f, 0.35f, 0.95f, 1f);
        public Color xpFlashColor = new Color(1f, 0.93f, 0.62f, 1f);

        // Reveal timeline, seconds after the screen appears.
        const float BadgeAt = 0.45f;
        const float CoinsAt = 0.35f;
        const float CoinsTime = 0.9f;
        const float CoinTick = 0.11f;
        const float XpAt = 0.75f;
        const float LevelUpHold = 0.45f;
        const float UnlockGap = 0.25f;
        const float PopTime = 0.38f;

        struct Pop
        {
            public RectTransform rt;
            public float t;
            public bool punch;      // true: 1.3 -> 1 on something already visible; false: 0 -> 1 with overshoot
        }

        RunSummary summary;
        bool waiting, shown, modal;
        float waitLeft, acceptAt, clock;

        // progress bar position when the run began (XP only changes when a run is finished)
        float startProgress01;

        bool badgeDone, coinsStarted, coinsDone;
        int shownKept = -1, shownLost = -1;
        float nextCoinTick;

        bool xpDone;
        int xpLevel;
        float xpValue, xpEnd, xpSpeed, xpHold, xpFlash;     // values in levels: 3.25 = level 3, a quarter through

        int unlockCount, unlocksShown;
        float nextUnlockAt;

        readonly Pop[] pops = new Pop[8];

        /// <summary>The end screen is up (after its short delay).</summary>
        public bool IsOpen { get { return shown; } }

        // ------------------------------------------------ lifecycle ------------------------------------------------

        void Awake()
        {
            if (runAgainButton != null) runAgainButton.onClick.AddListener(RunAgain);
            if (mainMenuButton != null) mainMenuButton.onClick.AddListener(ToMenu);
        }

        void OnEnable()
        {
            GameEvents.RunStarted += HandleRunStarted;
            GameEvents.RunEnded += HandleRunEnded;
        }

        void OnDisable()
        {
            GameEvents.RunStarted -= HandleRunStarted;
            GameEvents.RunEnded -= HandleRunEnded;
        }

        void HandleRunStarted()
        {
            Close();
            startProgress01 = Mathf.Clamp01(G.Progress.LevelProgress01);
        }

        void HandleRunEnded(RunSummary s)
        {
            if (s == null) return;
            Close();
            summary = s;
            waiting = true;
            waitLeft = delay;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (waiting)
            {
                waitLeft -= dt;
                if (waitLeft <= 0f) Open();
                return;
            }
            if (!shown) return;

            clock += dt;
            TickPops(dt);
            if (!badgeDone && clock >= BadgeAt)
            {
                badgeDone = true;
                if (summary.newBestWave) PopIn(bestBadge);
            }
            TickCoins();
            TickXp(dt);
            TickUnlocks();
            ReadExtraSubmitKeys();
        }

        // ------------------------------------------------ open / close ------------------------------------------------

        void Open()
        {
            waiting = false;
            shown = true;
            clock = 0f;
            acceptAt = Time.unscaledTime + inputGuard;
            if (!modal)
            {
                modal = true;
                UiState.Push();
            }
            FillIn();
            if (screen != null) screen.Show();
            Punch(titleText != null ? titleText.rectTransform : null);
        }

        void Close()
        {
            waiting = false;
            shown = false;
            summary = null;
            for (int i = 0; i < pops.Length; i++)
            {
                if (pops[i].rt != null) pops[i].rt.localScale = Vector3.one;
                pops[i].rt = null;
            }
            if (screen != null && screen.gameObject.activeSelf) screen.HideInstant();
            if (modal)
            {
                modal = false;
                UiState.Pop();
                EventSystem es = EventSystem.current;
                if (es != null && !es.alreadySelecting) es.SetSelectedGameObject(null);
            }
        }

        void RunAgain()
        {
            if (!shown || Time.unscaledTime < acceptAt) return;
            Close();
            G.Flow.RestartRun();
        }

        void ToMenu()
        {
            if (!shown || Time.unscaledTime < acceptAt) return;
            G.Flow.QuitToMenu();    // the screen stays up until the menu scene replaces it
        }

        /// <summary>The UI input module submits with Enter and gamepad south only; Space and the numpad Enter should work too.</summary>
        void ReadExtraSubmitKeys()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null || !(kb.spaceKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) return;
            EventSystem es = EventSystem.current;
            GameObject target = es != null ? es.currentSelectedGameObject : null;
            if (target != null) ExecuteEvents.Execute(target, new BaseEventData(es), ExecuteEvents.submitHandler);
            else RunAgain();
        }

        // ------------------------------------------------ contents ------------------------------------------------

        void FillIn()
        {
            RunSummary s = summary;
            if (titleText != null)
            {
                titleText.text = s.died ? "YOU DIED" : (s.banked ? "BANKED!" : "RUN OVER");
                titleText.color = s.died ? diedColor : bankedColor;
            }
            if (backdrop != null) backdrop.color = s.died ? diedBackdrop : bankedBackdrop;

            bool killer = s.died && s.hasKiller;
            Sprite icon = killer ? PotionCatalog.Icon(s.killerPotion) : null;
            if (killerIcon != null)
            {
                killerIcon.sprite = icon;
                killerIcon.enabled = icon != null;
            }
            if (killerSwatch != null)
            {
                killerSwatch.enabled = icon == null;
                killerSwatch.color = killer ? PotionCatalog.Color(s.killerPotion) : bankedColor;
            }
            string cause = s.killerText;
            if (string.IsNullOrEmpty(cause))
                cause = killer ? "Killed by: " + PotionCatalog.DisasterName(s.killerPotion) : (s.banked ? "You took the coins and left" : "The run is over");
            Set(causeText, cause);
            string tip = s.tip;
            if (string.IsNullOrEmpty(tip) && killer) tip = PotionCatalog.DeathTip(s.killerPotion);
            Set(tipText, tip);

            Set(waveText, s.waveReached.ToString());
            Set(potionsText, s.potionsSurvived.ToString());
            Set(timeText, FormatTime(s.secondsSurvived));
            Show(bestBadge, false);
            badgeDone = false;
            if (dailyRow != null) dailyRow.SetActive(s.daily);
            if (s.daily) Set(dailyText, "DAILY RUN  -  today's best: wave " + Mathf.Max(s.dailyBest, s.waveReached));

            // coins
            coinsStarted = coinsDone = false;
            shownKept = shownLost = -1;
            nextCoinTick = 0f;
            Set(coinsKeptLabel, s.banked ? "COINS BANKED" : "COINS KEPT");
            Set(coinsLostLabel, s.died && s.coinsLost > 0 ? "LOST HALF" : "COINS LOST");
            if (coinsLostText != null) coinsLostText.color = s.coinsLost > 0 ? diedColor : quietColor;
            ShowCoins(0, 0);
            Set(walletText, G.Progress.Coins.ToString("N0"));

            // xp
            xpLevel = Mathf.Max(1, s.levelBefore);
            int levelAfter = Mathf.Max(xpLevel, s.levelAfter);
            xpValue = xpLevel + startProgress01;
            xpEnd = levelAfter + Mathf.Clamp01(s.levelProgress01);
            if (xpValue > xpEnd) xpValue = xpEnd;
            float distance = xpEnd - xpValue;
            xpSpeed = distance / Mathf.Clamp(0.5f + distance * 0.5f, 0.6f, 2.2f);
            xpHold = 0f;
            xpFlash = 0f;
            xpDone = false;
            Set(levelText, "LEVEL " + xpLevel);
            Set(xpGainedText, s.xpGained > 0 ? "+" + s.xpGained + " XP" : "no XP this time");
            if (xpFill != null)
            {
                xpFill.fillAmount = Mathf.Clamp01(xpValue - xpLevel);
                xpFill.color = xpColor;
            }
            Show(levelUpBadge, false);
            if (s.xpToNextLevel > 0)
            {
                string next = string.IsNullOrEmpty(s.nextUnlock) ? "level " + (levelAfter + 1) : s.nextUnlock;
                Set(nextUnlockText, "Next unlock: " + next + " in " + s.xpToNextLevel + " XP");
            }
            else Set(nextUnlockText, "Top level reached: everything is unlocked");

            // unlocks
            int lines = s.newUnlocks != null ? s.newUnlocks.Count : 0;
            int rows = Mathf.Min(unlockRows.Length, unlockTexts.Length);
            unlockCount = Mathf.Min(lines, rows);
            unlocksShown = 0;
            nextUnlockAt = 0f;
            for (int i = 0; i < unlockRows.Length; i++) Show(unlockRows[i], false);
            for (int i = 0; i < unlockCount; i++)
            {
                bool more = i == rows - 1 && lines > rows;
                Set(unlockTexts[i], more ? "... and " + (lines - rows + 1) + " more unlocks" : s.newUnlocks[i]);
            }
        }

        // ------------------------------------------------ reveal ------------------------------------------------

        void TickCoins()
        {
            if (coinsDone || clock < CoinsAt) return;
            RunSummary s = summary;
            if (!coinsStarted)
            {
                coinsStarted = true;
                nextCoinTick = clock;
            }
            float k = Mathf.Clamp01((clock - CoinsAt) / CoinsTime);
            float eased = 1f - (1f - k) * (1f - k) * (1f - k);
            ShowCoins(Mathf.RoundToInt(s.coinsKept * eased), Mathf.RoundToInt(s.coinsLost * eased));
            if (k < 1f)
            {
                if (s.coinsKept > 0 && clock >= nextCoinTick)
                {
                    nextCoinTick = clock + CoinTick;
                    G.Audio.Play(Sfx.Coin, 0.35f);
                }
                return;
            }
            coinsDone = true;
            ShowCoins(s.coinsKept, s.coinsLost);
            if (s.coinsKept > 0)
            {
                Punch(coinsKeptText != null ? coinsKeptText.rectTransform : null);
                G.Audio.Play(s.banked ? Sfx.Bank : Sfx.Coin);
            }
            if (s.coinsLost > 0) Punch(coinsLostText != null ? coinsLostText.rectTransform : null);
        }

        void ShowCoins(int kept, int lost)
        {
            if (kept != shownKept)
            {
                shownKept = kept;
                Set(coinsKeptText, kept > 0 ? "+" + kept.ToString("N0") : "0");
            }
            if (lost != shownLost)
            {
                shownLost = lost;
                Set(coinsLostText, lost > 0 ? "-" + lost.ToString("N0") : "0");
            }
        }

        void TickXp(float dt)
        {
            if (xpFlash > 0f)
            {
                xpFlash = Mathf.Max(0f, xpFlash - dt * 1.8f);
                if (xpFill != null) xpFill.color = Color.Lerp(xpColor, xpFlashColor, xpFlash);
            }
            if (xpDone || clock < XpAt) return;
            if (xpHold > 0f)
            {
                xpHold -= dt;
                return;
            }

            float next = xpValue + xpSpeed * dt;
            int boundary = xpLevel + 1;
            if (xpLevel < summary.levelAfter && next >= boundary)
            {
                xpLevel = boundary;
                xpValue = boundary;
                xpHold = LevelUpHold;
                xpFlash = 1f;
                if (xpFill != null)
                {
                    xpFill.fillAmount = 1f;
                    xpFill.color = xpFlashColor;
                }
                Set(levelText, "LEVEL " + xpLevel);
                Punch(levelText != null ? levelText.rectTransform : null);
                if (levelUpBadge != null && levelUpBadge.gameObject.activeSelf) Punch(levelUpBadge);
                else PopIn(levelUpBadge);
                G.Audio.Play(Sfx.LevelUp);
                return;
            }
            if (next >= xpEnd - 0.0001f)
            {
                next = xpEnd;
                xpDone = true;
                nextUnlockAt = clock + 0.1f;
            }
            xpValue = next;
            if (xpFill != null) xpFill.fillAmount = Mathf.Clamp01(xpValue - xpLevel);
        }

        void TickUnlocks()
        {
            if (!xpDone || unlocksShown >= unlockCount || clock < nextUnlockAt) return;
            PopIn(unlockRows[unlocksShown]);
            unlocksShown++;
            nextUnlockAt = clock + UnlockGap;
            G.Audio.Play(Sfx.Coin, 0.6f);
        }

        // ------------------------------------------------ pops ------------------------------------------------

        void PopIn(RectTransform rt)
        {
            if (rt == null) return;
            rt.gameObject.SetActive(true);
            AddPop(rt, false);
        }

        void Punch(RectTransform rt) { AddPop(rt, true); }

        void AddPop(RectTransform rt, bool punch)
        {
            if (rt == null) return;
            int slot = -1;
            for (int i = 0; i < pops.Length; i++)
            {
                if (pops[i].rt == rt) { slot = i; break; }
                if (slot < 0 && pops[i].rt == null) slot = i;
            }
            if (slot < 0)
            {
                rt.localScale = Vector3.one;
                return;
            }
            pops[slot].rt = rt;
            pops[slot].t = 0f;
            pops[slot].punch = punch;
            ApplyPop(rt, 0f, punch);
        }

        void TickPops(float dt)
        {
            for (int i = 0; i < pops.Length; i++)
            {
                RectTransform rt = pops[i].rt;
                if (rt == null) continue;
                float t = pops[i].t + dt / PopTime;
                if (t >= 1f)
                {
                    rt.localScale = Vector3.one;
                    pops[i].rt = null;
                    continue;
                }
                pops[i].t = t;
                ApplyPop(rt, t, pops[i].punch);
            }
        }

        static void ApplyPop(RectTransform rt, float t, bool punch)
        {
            float s;
            float u = t - 1f;
            if (punch) s = 1f + 0.3f * u * u;
            else s = 1f + 2.70158f * u * u * u + 1.70158f * u * u;     // ease-out with a small overshoot
            rt.localScale = new Vector3(s, s, 1f);
        }

        // ------------------------------------------------ helpers ------------------------------------------------

        static string FormatTime(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return (total / 60) + ":" + (total % 60).ToString("00");
        }

        static void Set(Text label, string value)
        {
            if (label != null) label.text = value ?? "";
        }

        static void Show(RectTransform rt, bool on)
        {
            if (rt == null) return;
            rt.localScale = Vector3.one;
            if (rt.gameObject.activeSelf != on) rt.gameObject.SetActive(on);
        }
    }
}
