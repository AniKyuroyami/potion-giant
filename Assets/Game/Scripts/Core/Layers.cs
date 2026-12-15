using UnityEngine;

namespace PotionGiant
{
    /// <summary>Runtime access to the game's physics layers (created by the SceneBuilder). Masks are cached on first use.</summary>
    public static class Layers
    {
        public const string TerrainName = "Terrain";
        public const string StructureName = "Structure";
        public const string PlayerName = "Player";
        public const string WaterName = "Water";
        public const string DebrisName = "Debris";

        static bool ready;
        static int terrain, structure, player, water, debris;

        static void Init()
        {
            terrain = LayerMask.NameToLayer(TerrainName);
            structure = LayerMask.NameToLayer(StructureName);
            player = LayerMask.NameToLayer(PlayerName);
            water = LayerMask.NameToLayer(WaterName);
            debris = LayerMask.NameToLayer(DebrisName);
            ready = true;
        }

        public static int Terrain { get { if (!ready) Init(); return terrain; } }
        public static int Structure { get { if (!ready) Init(); return structure; } }
        public static int Player { get { if (!ready) Init(); return player; } }
        public static int Water { get { if (!ready) Init(); return water; } }
        public static int Debris { get { if (!ready) Init(); return debris; } }

        static int Bit(int layer) { return layer >= 0 ? 1 << layer : 0; }

        /// <summary>Ground the player can stand on: terrain + structures (+ ice, which sits on the Water layer with a collider).</summary>
        public static int GroundMask { get { return Bit(Terrain) | Bit(Structure) | Bit(Water); } }
        /// <summary>Things that count as a roof overhead.</summary>
        public static int RoofMask { get { return Bit(Structure); } }
        public static int TerrainMask { get { return Bit(Terrain); } }
        public static int StructureMask { get { return Bit(Structure); } }
        public static int SolidMask { get { return Bit(Terrain) | Bit(Structure); } }
    }
}
