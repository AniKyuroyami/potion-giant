using UnityEngine;

namespace PotionGiant
{
    /// <summary>Sits on Environment. Hands the baked height field to RegionMap before anything else wakes up.</summary>
    [DefaultExecutionOrder(-1000)]
    public class MapRoot : MonoBehaviour
    {
        public MapHeightData heightData;

        void Awake()
        {
            // Hazards are static: a run that was quit in the middle of a blizzard must not leave ice and fog behind.
            Hazards.Reset();
            RegionMap.SetHeightData(heightData);
        }
        void OnEnable() { RegionMap.SetHeightData(heightData); }
    }
}
