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

    /// <summary>
    /// The one water surface of the island: the sea, which the flood simply raises. Follows Hazards.WaterLevel,
    /// turns into walkable ice while Hazards.WaterFrozen (ponds and sea, not a rising flood) and goes green while the
    /// water is acidic.
    /// </summary>
    public class WaterSurface : MonoBehaviour
    {
        public Renderer waterRenderer;
        public Material waterMaterial;
        public Material iceMaterial;
        public Material acidMaterial;
        [Tooltip("Flat collider on the Water layer, enabled while the water is frozen.")] public Collider iceCollider;

        int look = -1;          // 0 water, 1 ice, 2 acid
        bool iceOn;
        float shownLevel = float.NaN;

        void OnEnable() { GameEvents.RunReset += Snap; Snap(); }
        void OnDisable() { GameEvents.RunReset -= Snap; }

        void Snap()
        {
            shownLevel = float.NaN;
            Apply();
        }

        void LateUpdate() { Apply(); }

        void Apply()
        {
            float level = Hazards.WaterLevel;
            bool frozen = Hazards.WaterFrozen;
            if (level != shownLevel)
            {
                shownLevel = level;
                Vector3 p = transform.position;
                p.y = level;
                transform.position = p;
            }

            // A flood in motion stays liquid, so it must never look like ice.
            int wanted = frozen && !Hazards.FloodActive ? 1 : (Hazards.WaterContactDps > 0f ? 2 : 0);
            if (wanted != look && waterRenderer != null)
            {
                look = wanted;
                Material m = wanted == 1 ? iceMaterial : wanted == 2 ? acidMaterial : waterMaterial;
                if (m != null) waterRenderer.sharedMaterial = m;
            }

            // Ice you can stand on only when the water is at rest (ponds, sea). A flood in motion stays liquid underneath.
            bool wantIce = frozen && !Hazards.FloodActive;
            if (wantIce != iceOn && iceCollider != null)
            {
                iceOn = wantIce;
                if (wantIce) LiftPlayerOntoIce(level);
                iceCollider.enabled = wantIce;
                if (wantIce) G.Audio.Play(Sfx.IceCrack, 0.7f);
            }
        }

        static void LiftPlayerOntoIce(float level)
        {
            IPlayer p = G.Player;
            if (!p.Exists || !p.IsAlive) return;
            Vector3 feet = p.Position;
            if (feet.y < level + 0.02f && feet.y > level - 3f && RegionMap.GroundHeight(feet.x, feet.z) < level)
            {
                feet.y = level + 0.05f;
                p.Teleport(feet, p.YawDeg);
            }
        }
    }

    /// <summary>The always-lit fire bowl in the middle of a stone circle: warmth in a blizzard, harmless otherwise.</summary>
    public class Brazier : MonoBehaviour
    {
        public Transform flamePoint;
        public float warmRadius = 1.5f;

        readonly FireSource source = new FireSource();

        void OnEnable()
        {
            source.position = flamePoint != null ? flamePoint.position : transform.position + Vector3.up;
            source.radius = warmRadius;
            source.harmful = false;
            FireSources.Add(source);
        }

        void OnDisable() { FireSources.Remove(source); }
    }

    /// <summary>Applies the Low / Medium / High setting (three URP assets set up as quality levels by the SceneBuilder).</summary>
    public class QualityApplier : MonoBehaviour
    {
        static readonly float[] LodBias = { 0.7f, 1.0f, 1.6f };

        void OnEnable() { GameEvents.SettingsChanged += Apply; }
        void OnDisable() { GameEvents.SettingsChanged -= Apply; }
        void Start() { Apply(); }

        void Apply()
        {
            int tiers = QualitySettings.names.Length;
            int q = Mathf.Clamp(G.Settings.quality, 0, 2);
            int level = Mathf.Clamp(q, 0, tiers - 1);
            if (QualitySettings.GetQualityLevel() != level) QualitySettings.SetQualityLevel(level, true);
            QualitySettings.lodBias = LodBias[q];
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;
        }
    }
}
