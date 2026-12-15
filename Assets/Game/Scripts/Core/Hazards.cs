using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// World hazard state. WRITTEN by disasters (and weather), READ by the player, the HUD and other disasters.
    /// The player turns these into meters and damage: drowning, cold and acid are applied by the player itself from
    /// the values here; fire, lightning, quake and the combo effects are applied by their disasters via G.Player.Damage.
    /// </summary>
    public static class Hazards
    {
        // ---- water ----
        /// <summary>Absolute Y of the water surface over the whole island. Sea level (0) when there is no flood.</summary>
        public static float WaterLevel = RegionMap.SeaLevel;
        public static bool FloodActive;
        /// <summary>Acid + flood combo: touching the water does this many HP/s (0 = normal water).</summary>
        public static float WaterContactDps;
        /// <summary>Swamp ponds and flood water are walkable, slippery ice (blizzard or snow weather). Set by Blizzard / weather.</summary>
        public static bool WaterFrozen;

        // ---- acid fog ----
        /// <summary>Absolute Y of the acid fog surface, float.NegativeInfinity when there is none.</summary>
        public static float AcidLevel = float.NegativeInfinity;
        /// <summary>The fog spreads out from its impact point: only positions within AcidRadius of AcidOrigin are inside it.</summary>
        public static Vector3 AcidOrigin;
        public static float AcidRadius;
        public static float AcidDps;        // already scaled by intensity

        // ---- cold ----
        public static bool BlizzardActive;
        public static float ColdDps;        // damage per second once the cold meter is full (already scaled by intensity)

        // ---- visibility ----
        /// <summary>Disasters can cap visibility below the weather's (blizzard 25 m, steam 8 m). float.MaxValue = no cap.</summary>
        public static float VisibilityCap = float.MaxValue;

        public static bool AcidAt(Vector3 eye)
        {
            if (float.IsNegativeInfinity(AcidLevel) || eye.y >= AcidLevel) return false;
            float dx = eye.x - AcidOrigin.x, dz = eye.z - AcidOrigin.z;
            return dx * dx + dz * dz <= AcidRadius * AcidRadius;
        }

        /// <summary>Depth of water above a point (0 if dry). Water only counts where the ground or point is below the surface.</summary>
        public static float WaterDepthAt(Vector3 feet)
        {
            float d = WaterLevel - feet.y;
            return d > 0f ? d : 0f;
        }

        public static void Reset()
        {
            WaterLevel = RegionMap.SeaLevel;
            FloodActive = false;
            WaterContactDps = 0f;
            WaterFrozen = false;
            AcidLevel = float.NegativeInfinity;
            AcidOrigin = Vector3.zero;
            AcidRadius = 0f;
            AcidDps = 0f;
            BlizzardActive = false;
            ColdDps = 0f;
            VisibilityCap = float.MaxValue;
        }
    }
}
