using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>One potion line in the stats table. Pure view: StatsScreen fills it in.</summary>
    public class StatsPotionRow : MonoBehaviour
    {
        public PotionType type;
        [Tooltip("Potion icon. Hidden when there is no sprite: the colour swatch shows instead.")] public Image icon;
        [Tooltip("Disc in the potion's colour, shown when there is no icon sprite.")] public Image swatch;
        public Text nameText;
        public Text survivedText;
        public Text deathsText;
        [Tooltip("Thin bar under the name: this potion's share of the most-survived potion.")] public Image shareFill;
    }
}
