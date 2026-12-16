using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Records screen (main menu): best wave, totals, today's Daily Run best and one row per potion with how often it
    /// was survived and how often it killed. Reads the save file; redraws on GameEvents.ProfileChanged.
    /// </summary>
    public class StatsScreen : MenuSubScreen
    {
        [Header("Records")]
        public Text bestWaveText;
        public Text potionsText;
        public Text runsText;
        public Text deathsText;
        public Text coinsBankedText;
        public Text dailyBestText;
        [Tooltip("One line under the records: the deadliest potion so far.")] public Text summaryText;

        [Header("Per potion")]
        [Tooltip("One row per potion, indexed by (int)PotionType.")] public StatsPotionRow[] rows = new StatsPotionRow[0];
        public Color nameColor = new Color(0.96f, 0.95f, 0.92f, 1f);
        public Color survivedColor = new Color(0.35f, 0.85f, 0.45f, 1f);
        public Color deathsColor = new Color(0.95f, 0.30f, 0.28f, 1f);
        public Color zeroColor = new Color(0.72f, 0.72f, 0.78f, 0.55f);

        void OnEnable()
        {
            GameEvents.ProfileChanged += Refresh;
            GameEvents.SettingsChanged += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            GameEvents.ProfileChanged -= Refresh;
            GameEvents.SettingsChanged -= Refresh;
        }

        void Refresh()
        {
            SaveData d = SaveSystem.Data;
            IProgression p = G.Progress;

            Set(bestWaveText, d.bestWave > 0 ? d.bestWave.ToString() : "-");
            Set(potionsText, d.totalPotionsSurvived.ToString("N0"));
            Set(runsText, d.totalRuns.ToString("N0"));
            Set(deathsText, d.totalDeaths.ToString("N0"));
            Set(coinsBankedText, d.totalCoinsBanked.ToString("N0"));
            int daily = MenuController.DailyBestToday();
            Set(dailyBestText, daily > 0 ? "wave " + daily : "-");

            int most = 0, deadliest = -1, deadliestCount = 0;
            for (int i = 0; i < PotionCatalog.Count; i++)
            {
                int s = Count(d.survivedPerPotion, i), k = Count(d.deathsPerPotion, i);
                if (s > most) most = s;
                if (k > deadliestCount)
                {
                    deadliestCount = k;
                    deadliest = i;
                }
            }

            for (int i = 0; i < rows.Length; i++)
            {
                StatsPotionRow row = rows[i];
                if (row == null) continue;
                PotionType type = row.type;
                int index = (int)type;
                bool unlocked = p.IsUnlocked(type);
                int survived = Count(d.survivedPerPotion, index), deaths = Count(d.deathsPerPotion, index);
                Color potionColor = PotionCatalog.Color(type);

                Sprite sprite = row.icon != null && row.icon.sprite != null ? row.icon.sprite : PotionCatalog.Icon(type);
                if (row.icon != null)
                {
                    row.icon.sprite = sprite;
                    row.icon.enabled = sprite != null;
                    row.icon.color = unlocked ? Color.white : new Color(1f, 1f, 1f, 0.35f);
                }
                if (row.swatch != null)
                {
                    row.swatch.enabled = sprite == null;
                    row.swatch.color = unlocked ? potionColor : new Color(potionColor.r, potionColor.g, potionColor.b, 0.3f);
                }
                if (row.nameText != null)
                {
                    row.nameText.text = unlocked
                        ? PotionCatalog.Name(type) + "  -  " + PotionCatalog.DisasterName(type)
                        : PotionCatalog.Name(type) + "  -  unlocks at level " + PotionCatalog.UnlockLevel(type);
                    row.nameText.color = unlocked ? nameColor : zeroColor;
                }
                if (row.survivedText != null)
                {
                    row.survivedText.text = survived.ToString("N0");
                    row.survivedText.color = survived > 0 ? survivedColor : zeroColor;
                }
                if (row.deathsText != null)
                {
                    row.deathsText.text = deaths.ToString("N0");
                    row.deathsText.color = deaths > 0 ? deathsColor : zeroColor;
                }
                if (row.shareFill != null)
                {
                    row.shareFill.fillAmount = most > 0 ? survived / (float)most : 0f;
                    row.shareFill.color = potionColor;
                }
            }

            if (summaryText != null)
            {
                if (d.totalRuns <= 0) summaryText.text = "No runs yet. The giant is waiting.";
                else if (deadliest < 0) summaryText.text = "No deaths yet. The giant is taking it personally.";
                else
                {
                    PotionType worst = (PotionType)deadliest;
                    summaryText.text = "Deadliest so far: " + PotionCatalog.DisasterName(worst) + " (" + deadliestCount + (deadliestCount == 1 ? " death" : " deaths")
                        + ").\n" + PotionCatalog.DeathTip(worst);
                }
            }
        }

        static int Count(int[] table, int index)
        {
            return table != null && index >= 0 && index < table.Length ? table[index] : 0;
        }

        static void Set(Text label, string value)
        {
            if (label != null) label.text = value;
        }
    }
}
