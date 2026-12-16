using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// The sound of the player's body: a footstep each time the camera rig plants a foot, matched to what is underfoot,
    /// the thump of a landing, and heavy breathing when the stamina is nearly gone. Driven by the PlayerController.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerFootsteps : MonoBehaviour
    {
        public float crouchVolume = 0.16f;
        public float walkVolume = 0.38f;
        public float sprintVolume = 0.7f;
        [Tooltip("Below this stamina (0..1) the player pants.")] public float breathBelow = 0.3f;
        public float breathInterval = 1.15f;

        static readonly int SnowId = Shader.PropertyToID("_PgSnow");

        float breathTimer;
        Collider lastGround;
        Sfx lastGroundSound;

        public void Step(Vector3 feet, float waterDepth, bool crouching, bool sprinting)
        {
            float volume = crouching ? crouchVolume : sprinting ? sprintVolume : walkVolume;
            G.Audio.Play(Surface(feet, waterDepth), volume);
        }

        public void Land(Vector3 feet, float waterDepth, float speed)
        {
            float k = Mathf.InverseLerp(4f, 18f, speed);
            G.Audio.Play(Sfx.Land, Mathf.Lerp(0.3f, 1f, k));
            G.Audio.Play(Surface(feet, waterDepth), Mathf.Lerp(0.35f, 0.9f, k));
        }

        public void Breathe(float dt, float stamina)
        {
            if (breathTimer > 0f) breathTimer -= dt;
            if (stamina >= breathBelow || breathTimer > 0f) return;
            breathTimer = breathInterval;
            G.Audio.Play(Sfx.Breath, Mathf.Lerp(0.55f, 0.2f, stamina / Mathf.Max(0.01f, breathBelow)));
        }

        Sfx Surface(Vector3 feet, float waterDepth)
        {
            if (waterDepth > 0.05f) return Sfx.FootWater;

            RaycastHit hit;
            if (Physics.Raycast(feet + Vector3.up * 0.4f, Vector3.down, out hit, 1.2f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
            {
                int layer = hit.collider.gameObject.layer;
                if (layer == Layers.Water) return Sfx.FootStone;     // ice
                if (layer == Layers.Structure)
                {
                    if (!ReferenceEquals(hit.collider, lastGround))
                    {
                        lastGround = hit.collider;
                        lastGroundSound = StructureSound(hit.collider.GetComponentInParent<MapObject>());
                    }
                    return lastGroundSound;
                }
            }
            if (Shader.GetGlobalFloat(SnowId) > 0.3f) return Sfx.FootSnow;

            float r = RegionMap.Radius(feet);
            if (r < RegionMap.RoadOuter + 0.5f) return Sfx.FootStone;
            if (r > RegionMap.RegionOuter - 4f || feet.y < 0.6f) return Sfx.FootSand;
            switch (RegionMap.RegionAt(feet))
            {
                case Region.Cliffs: return hit.collider != null && hit.normal.y < 0.82f ? Sfx.FootStone : Sfx.FootGrass;
                case Region.Ruins: return Sfx.FootSand;              // loose dry dirt
                default: return Sfx.FootGrass;
            }
        }

        static Sfx StructureSound(MapObject m)
        {
            if (m == null) return Sfx.FootStone;
            switch (m.kind)
            {
                case MapObjectKind.House:
                case MapObjectKind.Boardwalk:
                case MapObjectKind.LookoutTower:
                case MapObjectKind.Tree:
                case MapObjectKind.Pine:
                case MapObjectKind.DeadTree:
                    return Sfx.FootWood;
                default:
                    return Sfx.FootStone;
            }
        }
    }
}
