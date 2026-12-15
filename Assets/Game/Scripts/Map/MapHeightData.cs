using UnityEngine;

namespace PotionGiant
{
    /// <summary>Baked ground heights of the island on a regular XZ grid (made by the SceneBuilder from the terrain mesh).</summary>
    public class MapHeightData : ScriptableObject
    {
        public float originX = -172f;
        public float originZ = -172f;
        public float cell = 2f;
        public int size = 173;          // samples per side
        public float[] heights;         // size * size, index = z * size + x

        public bool IsValid { get { return heights != null && size > 1 && heights.Length == size * size; } }

        public float Sample(float x, float z)
        {
            float fx = Mathf.Clamp((x - originX) / cell, 0f, size - 1.001f);
            float fz = Mathf.Clamp((z - originZ) / cell, 0f, size - 1.001f);
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            int i = iz * size + ix;
            float a = Mathf.Lerp(heights[i], heights[i + 1], tx);
            float b = Mathf.Lerp(heights[i + size], heights[i + size + 1], tx);
            return Mathf.Lerp(a, b, tz);
        }
    }
}
