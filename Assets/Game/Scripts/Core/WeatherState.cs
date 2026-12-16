using UnityEngine;

namespace PotionGiant
{
    // Must stay in a file of its own with this name: Unity cannot link saved assets to the class otherwise.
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
}
