using UnityEngine;

namespace PotionGiant
{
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
}
