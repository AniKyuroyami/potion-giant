using UnityEngine;

namespace PotionGiant
{
    /// <summary>One potion: how it looks and what the UI says about it. Assets live in Assets/Game/ScriptableObjects/Potions.</summary>
    [CreateAssetMenu(menuName = "Potion Giant/Potion Definition", fileName = "Potion")]
    public class PotionDefinition : ScriptableObject
    {
        public PotionType type;
        public string displayName = "Potion";
        public string disasterName = "Disaster";
        public Color color = Color.white;
        public Sprite icon;
        [Tooltip("Player level at which this potion starts appearing.")] public int unlockLevel = 1;
        [TextArea] public string safeHint = "";
        [TextArea] public string deadlyHint = "";
        [TextArea] public string deathTip = "";
    }

    /// <summary>One ambient weather state. Assets live in Assets/Game/ScriptableObjects/Weather.</summary>
    [CreateAssetMenu(menuName = "Potion Giant/Weather State", fileName = "Weather")]
    public class WeatherState : ScriptableObject
    {
        public WeatherKind kind;
        public string displayName = "Clear";
        public Sprite icon;
        [Tooltip("Player level at which this weather can appear (Storm and Snow unlock late).")] public int unlockLevel = 1;
        [Header("Look")]
        public Color fogColor = new Color(0.70f, 0.80f, 0.90f);
        public Color lightColor = Color.white;
        public float lightIntensity = 1.2f;
        public Color ambientColor = new Color(0.55f, 0.60f, 0.68f);
        public Color skyColor = new Color(0.45f, 0.65f, 0.90f);   // camera background / sky tint
        [Range(0f, 1f)] public float rain;     // particle emission 0..1
        [Range(0f, 1f)] public float snow;
        [Header("Rules")]
        public WeatherModifiers modifiers = WeatherModifiers.Neutral;
    }

    /// <summary>Lookup table for the data assets. One asset: Assets/Game/ScriptableObjects/GameDatabase.asset.</summary>
    [CreateAssetMenu(menuName = "Potion Giant/Game Database", fileName = "GameDatabase")]
    public class GameDatabase : ScriptableObject
    {
        public PotionDefinition[] potions = new PotionDefinition[0];   // indexed by (int)PotionType
        public WeatherState[] weather = new WeatherState[0];           // indexed by (int)WeatherKind

        /// <summary>Set in Awake by whichever scene object holds the reference (GameManager, MenuController).</summary>
        public static GameDatabase Active;

        public PotionDefinition Potion(PotionType type)
        {
            int i = (int)type;
            return potions != null && i < potions.Length ? potions[i] : null;
        }

        public WeatherState Weather(WeatherKind kind)
        {
            int i = (int)kind;
            return weather != null && i < weather.Length ? weather[i] : null;
        }
    }

    /// <summary>Hard defaults for the eight potions. Used to create the PotionDefinition assets and as a fallback when no database is loaded.</summary>
    public static class PotionCatalog
    {
        public const int Count = 8;

        static readonly string[] names = { "Red Potion", "Blue Potion", "Yellow Potion", "Green Potion", "White Potion", "Purple Potion", "Orange Potion", "Teal Potion" };
        static readonly string[] disasters = { "Fire", "Flood", "Lightning", "Acid Fog", "Blizzard", "Quake", "Meteor Shower", "Tornado" };
        static readonly Color[] colors =
        {
            new Color(0.90f, 0.10f, 0.08f), new Color(0.10f, 0.35f, 0.95f), new Color(0.98f, 0.82f, 0.10f),
            new Color(0.20f, 0.80f, 0.15f), new Color(0.90f, 0.95f, 1.00f), new Color(0.60f, 0.15f, 0.85f),
            new Color(1.00f, 0.50f, 0.10f), new Color(0.10f, 0.80f, 0.75f),
        };
        static readonly int[] unlockLevels = { 1, 1, 2, 3, 4, 5, 6, 7 };
        static readonly string[] safe =
        {
            "Swamp, cliffs, stone circles", "Cliff plateau, lookout towers", "Shelters, tunnels, houses",
            "Cliffs, lookout towers", "Houses, tunnels, shelters, braziers", "Forest, open ground, stone circles",
            "Shelters, tunnels, under any roof", "Shelters, tunnels, low ground",
        };
        static readonly string[] deadly =
        {
            "Forest, village", "Swamp, ruin tunnels", "Cliffs, treetops, towers",
            "Swamp, tunnels", "Open cliffs", "Village, ruins",
            "Open ground, lookout towers", "Open plateau, towers, anywhere exposed",
        };
        static readonly string[] tips =
        {
            "Fire spreads through wood. Run for rock, water or a stone circle.",
            "The flood tops out at 12 m. Climb a lookout tower or the cliff plateau.",
            "Lightning hits the highest point. Get under a roof and off the towers.",
            "Acid fog pools on low ground. Get above 6 m.",
            "The cold kills in the open. Get under a roof or stand by a fire.",
            "Buildings collapse in a quake. Stand in the open.",
            "Meteors hit the marked circles. Watch the ground and get under a stone roof.",
            "The tornado throws whatever it catches. Break line of sight and get inside a shelter.",
        };

        public static string Name(PotionType t) { return names[(int)t]; }
        public static string DisasterName(PotionType t) { return disasters[(int)t]; }
        public static Color Color(PotionType t) { return colors[(int)t]; }
        public static int UnlockLevel(PotionType t) { return unlockLevels[(int)t]; }
        public static string SafeHint(PotionType t) { return safe[(int)t]; }
        public static string DeadlyHint(PotionType t) { return deadly[(int)t]; }
        public static string DeathTip(PotionType t) { return tips[(int)t]; }

        /// <summary>The definition asset if a database is loaded, else null (callers fall back to the static getters above).</summary>
        public static PotionDefinition Definition(PotionType t)
        {
            return GameDatabase.Active != null ? GameDatabase.Active.Potion(t) : null;
        }

        public static Sprite Icon(PotionType t)
        {
            PotionDefinition d = Definition(t);
            return d != null ? d.icon : null;
        }
    }
}
