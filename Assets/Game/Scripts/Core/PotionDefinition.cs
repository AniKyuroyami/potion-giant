using UnityEngine;

namespace PotionGiant
{
    // Must stay in a file of its own with this name: Unity cannot link saved assets to the class otherwise.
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
}
