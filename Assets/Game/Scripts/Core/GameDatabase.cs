using UnityEngine;

namespace PotionGiant
{
    // Must stay in a file of its own with this name: Unity cannot link saved assets to the class otherwise.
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
}
