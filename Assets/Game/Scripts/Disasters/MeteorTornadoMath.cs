using UnityEngine;

namespace PotionGiant
{
    /// <summary>Small allocation-free helpers shared by the meteor shower and the tornado.</summary>
    public static class MeteorTornadoMath
    {
        /// <summary>Signed angle in degrees between a position and a region's centre line (0 = on the line, +-36 = wedge edge).</summary>
        public static float OffsetDeg(Vector3 p, Region region)
        {
            return Mathf.DeltaAngle(RegionMap.CentreAngleDeg(region), RegionMap.BlenderAngleDeg(p.x, p.z));
        }

        /// <summary>Flat distance in metres from a position to a region's wedge band (0 when inside it).</summary>
        public static float DistanceToRegion(Vector3 p, Region region, float rMin, float rMax, float halfAngleDeg = 36f)
        {
            float r = RegionMap.Radius(p.x, p.z);
            float off = Mathf.Abs(OffsetDeg(p, region));
            float lateral = 0f;
            if (off > halfAngleDeg)
            {
                float over = Mathf.Min(off - halfAngleDeg, 90f) * Mathf.Deg2Rad;
                lateral = r * Mathf.Sin(over);
            }
            float radial = r < rMin ? rMin - r : (r > rMax ? r - rMax : 0f);
            return Mathf.Sqrt(lateral * lateral + radial * radial);
        }

        /// <summary>Terrain normal from the height field (no physics).</summary>
        public static Vector3 GroundNormal(float x, float z)
        {
            const float e = 1.5f;
            float hx = RegionMap.GroundHeight(x + e, z) - RegionMap.GroundHeight(x - e, z);
            float hz = RegionMap.GroundHeight(x, z + e) - RegionMap.GroundHeight(x, z - e);
            Vector3 n = new Vector3(-hx, 2f * e, -hz);
            return n.normalized;
        }

        /// <summary>
        /// Fairness guard for anything that shoves the player: takes the horizontal part of a push and removes the bit
        /// that would send them into the potion pit (when they are closer to the centre than innerLimit) or out to sea
        /// (beyond outerLimit). keepLength = true turns the push sideways at full strength (a fling) instead of just
        /// weakening it (a pull). The vertical part is left alone.
        /// </summary>
        public static Vector3 SafePush(Vector3 playerPos, Vector3 push, float innerLimit, float outerLimit, bool keepLength)
        {
            float r = RegionMap.Radius(playerPos.x, playerPos.z);
            if (r < 0.01f) return push;
            float ux = playerPos.x / r, uz = playerPos.z / r;           // outward from the island centre
            float radial = push.x * ux + push.z * uz;
            bool towardsPit = r < innerLimit && radial < 0f;
            bool towardsSea = r > outerLimit && radial > 0f;
            if (!towardsPit && !towardsSea) return push;

            float len = Mathf.Sqrt(push.x * push.x + push.z * push.z);
            float tx = push.x - ux * radial, tz = push.z - uz * radial;  // what is left runs along the ring
            if (!keepLength) return new Vector3(tx, push.y, tz);

            float tLen = Mathf.Sqrt(tx * tx + tz * tz);
            if (tLen < 0.2f * len)
            {
                // Almost straight at the pit / the sea: turn it right round.
                float s = towardsPit ? len : -len;
                return new Vector3(ux * s, push.y, uz * s);
            }
            float k = len / tLen;
            return new Vector3(tx * k, push.y, tz * k);
        }
    }
}
