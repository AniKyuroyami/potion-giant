using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Static region and ground-height lookup for the island. Port of weights() / terrain_h() in
    /// Tools/blender/make_map.py (keep the radial constants in sync with that file).
    /// Axis mapping, verified against the imported FBX: Blender (x, y, z) -> Unity (-x, z, -y).
    /// The giant stands at the origin and faces Unity +Z; the village wedge is centred on Unity -Z.
    /// </summary>
    public static class RegionMap
    {
        public const int RegionCount = 5;

        // Radial layout in metres from the island centre.
        public const float PitRadius = 22f;        // r < 22: the pit (deadly)
        public const float RoadOuter = 31f;        // 22..31: flat ring road, spawn here
        public const float PlateauRadius = 95f;    // cliffs: ramp from the road up to the plateau at r >= 95
        public const float RegionOuter = 150f;     // 31..150: the regions
        public const float CoastRadius = 162f;     // 150..162: beach dropping to the sea floor

        // Heights (absolute Y).
        public const float SeaLevel = 0f;
        public const float PoolLevel = 3f;         // surface of the potion pool in the pit
        public const float PitFloor = -10f;
        public const float RoadHeight = 5f;
        public const float PlateauHeight = 20f;
        public const float SpawnRadius = 50f;     // where a run starts: the village side, far enough back to see the whole giant
        public const float FloodTop = 12f;         // flood tops out here
        public const float AcidTop = 6.2f;         // acid fog tops out here
        public const float LookoutDeckAboveBase = 14.7f;

        /// <summary>Centre angle of each region in Blender degrees (from +X, counter-clockwise), indexed by (int)Region.</summary>
        static readonly float[] CentreDeg = { 90f, 18f, -54f, -126f, 162f };
        static readonly string[] Names = { "Village", "Cliffs", "Swamp", "Ruins", "Forest" };
        static readonly Color[] Tints =
        {
            new Color(0.93f, 0.80f, 0.45f), new Color(0.72f, 0.74f, 0.78f), new Color(0.35f, 0.62f, 0.45f),
            new Color(0.80f, 0.60f, 0.42f), new Color(0.30f, 0.70f, 0.25f),
        };

        static MapHeightData data;
        [System.ThreadStatic] static float[] scratch;

        public static void SetHeightData(MapHeightData heightData) { data = heightData; }
        public static bool HasHeightData { get { return data != null && data.IsValid; } }

        public static string DisplayName(Region r) { return Names[(int)r]; }
        public static Color Tint(Region r) { return Tints[(int)r]; }
        public static float CentreAngleDeg(Region r) { return CentreDeg[(int)r]; }

        public static Vector3 FromBlender(float bx, float by, float bz) { return new Vector3(-bx, bz, -by); }

        public static float Radius(Vector3 p) { return Mathf.Sqrt(p.x * p.x + p.z * p.z); }
        public static float Radius(float x, float z) { return Mathf.Sqrt(x * x + z * z); }

        /// <summary>Blender-space polar angle (degrees) of a Unity XZ position.</summary>
        public static float BlenderAngleDeg(float x, float z) { return Mathf.Atan2(-z, -x) * Mathf.Rad2Deg; }

        static float AngularDistance(float aDeg, float bDeg) { return Mathf.Abs(Mathf.DeltaAngle(aDeg, bDeg)); }

        static float SStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Blend weights of the five regions at a position (sum to 1). w must have 5 elements.</summary>
        public static void Weights(float x, float z, float[] w)
        {
            float th = BlenderAngleDeg(x, z);
            float tot = 0f;
            for (int i = 0; i < RegionCount; i++)
            {
                float v = SStep(41f, 31f, AngularDistance(th, CentreDeg[i]));
                w[i] = v;
                tot += v;
            }
            if (tot <= 1e-6f) { w[(int)RegionAt(x, z)] = 1f; return; }
            for (int i = 0; i < RegionCount; i++) w[i] /= tot;
        }

        /// <summary>The wedge a position belongs to (by angle only; valid at any radius).</summary>
        public static Region RegionAt(float x, float z)
        {
            float th = BlenderAngleDeg(x, z);
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < RegionCount; i++)
            {
                float d = AngularDistance(th, CentreDeg[i]);
                if (d < bestD) { bestD = d; best = i; }
            }
            return (Region)best;
        }

        public static Region RegionAt(Vector3 p) { return RegionAt(p.x, p.z); }

        public static bool InPit(Vector3 p) { return Radius(p) < PitRadius; }
        public static bool OnRingRoad(Vector3 p) { float r = Radius(p); return r >= PitRadius && r < RoadOuter; }
        public static bool InRegionBand(Vector3 p) { float r = Radius(p); return r >= RoadOuter && r <= RegionOuter; }
        public static bool OnIsland(Vector3 p) { return Radius(p) <= CoastRadius; }
        public static bool OnCliffPlateau(Vector3 p) { return RegionAt(p) == Region.Cliffs && Radius(p) >= PlateauRadius - 8f && Radius(p) <= RegionOuter; }

        /// <summary>Unit XZ direction from the island centre to the middle of a region.</summary>
        public static Vector3 Direction(Region r) { return Direction(r, 0f); }

        public static Vector3 Direction(Region r, float offsetDeg)
        {
            float a = (CentreDeg[(int)r] + offsetDeg) * Mathf.Deg2Rad;
            return new Vector3(-Mathf.Cos(a), 0f, -Mathf.Sin(a));
        }

        /// <summary>A point on the ground in a region: radius from the centre, angle offset from the wedge centre line.</summary>
        public static Vector3 Point(Region r, float radius, float offsetDeg = 0f)
        {
            Vector3 d = Direction(r, offsetDeg);
            float x = d.x * radius, z = d.z * radius;
            return new Vector3(x, GroundHeight(x, z), z);
        }

        /// <summary>Random ground point inside a region wedge (halfAngle max 36).</summary>
        public static Vector3 RandomPoint(Region r, System.Random rng, float rMin = 40f, float rMax = 140f, float halfAngleDeg = 28f)
        {
            float off = (float)(rng.NextDouble() * 2.0 - 1.0) * halfAngleDeg;
            float rr = Mathf.Sqrt(Mathf.Lerp(rMin * rMin, rMax * rMax, (float)rng.NextDouble()));
            return Point(r, rr, off);
        }

        /// <summary>Ground height. Uses the baked height field when available, else the noise-free analytic shape (within ~1.7 m).</summary>
        public static float GroundHeight(float x, float z)
        {
            if (data != null && data.IsValid) return data.Sample(x, z);
            return AnalyticHeight(x, z);
        }

        public static float GroundHeight(Vector3 p) { return GroundHeight(p.x, p.z); }

        /// <summary>terrain_h() from make_map.py without its Perlin noise terms.</summary>
        public static float AnalyticHeight(float x, float z)
        {
            float r = Radius(x, z);
            if (r < 1e-6f) return PitFloor;
            if (scratch == null) scratch = new float[RegionCount];
            float[] w = scratch;
            Weights(x, z, w);
            float up = SStep(32f, PlateauRadius, r);
            float h = w[(int)Region.Village] * 5.0f
                      + w[(int)Region.Forest] * 5.3f
                      + w[(int)Region.Ruins] * 4.6f
                      + w[(int)Region.Swamp] * 0.15f
                      + w[(int)Region.Cliffs] * (5.0f + 15.0f * up);
            h = Mathf.Lerp(5.0f, h, SStep(30f, 40f, r));
            h = Mathf.Lerp(h, PitFloor, SStep(22f, 17f, r));
            h = Mathf.Lerp(h, -4.0f, SStep(RegionOuter, CoastRadius, r));
            return h;
        }
    }
}
