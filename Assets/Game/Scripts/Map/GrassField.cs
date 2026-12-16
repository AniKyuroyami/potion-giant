using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Sits on "Ground Detail". Shows only the grass chunks near the camera, thins them out with distance and quality, and
    /// tells the grass shader where the player stands so the blades part around the legs.
    /// The chunks are ordinary Hierarchy objects baked by DetailPart. Their meshes have three sub-meshes holding the plants in
    /// thinning order (first third, second third, last third), so leaving out materials leaves out vertices.
    /// In edit mode nothing here runs and every chunk is shown in full.
    /// </summary>
    public class GrassField : MonoBehaviour
    {
        /// <summary>0 = no grass, 1 = everything. Set by the quality code. Suggested: Low 0.34, Medium 0.6, High 0.85, Ultra 1.</summary>
        public static float DensityScale = 1f;
        /// <summary>No grass beyond this distance from the camera (m). Suggested: Low 38, Medium 60, High 85, Ultra 115.</summary>
        public static float MaxDistance = 85f;

        /// <summary>Plants with a thinning value below these limits are in sub-mesh 0, 1 and 2.</summary>
        public const float FirstThird = 0.34f, SecondThird = 0.67f;

        [Tooltip("Chunk renderers, filled in by the scene builder.")] public MeshRenderer[] chunks = new MeshRenderer[0];
        [Tooltip("World position of each chunk's middle.")] public Vector3[] centres = new Vector3[0];
        [Tooltip("Radius around the middle that holds the whole chunk.")] public float[] radii = new float[0];
        public Material material;
        [Tooltip("How far around the feet the grass is pushed aside (m).")] public float pushRadius = 1.1f;

        static readonly int GrassId = Shader.PropertyToID("_PgGrass");
        static readonly int PlayerId = Shader.PropertyToID("_PgPlayer");

        // One, two or three times the same material: the number of sub-meshes that get drawn.
        readonly List<Material>[] sets = new List<Material>[4];
        byte[] shown;               // sub-meshes drawn per chunk right now, 0 = hidden
        Camera cam;
        float nextCameraLookup;

        /// <summary>Share of the plants left at a distance from the camera. Must match PlantSize() in PG_Grass.shader.</summary>
        public static float KeepAt(float distance)
        {
            if (MaxDistance <= 0f || distance >= MaxDistance) return 0f;
            return Mathf.Clamp01(DensityScale) * (1f - 0.62f * Mathf.Clamp01((distance / MaxDistance - 0.2f) / 0.7f));
        }

        void OnEnable()
        {
            for (int n = 1; n < sets.Length; n++)
            {
                if (sets[n] == null) sets[n] = new List<Material>(n);
                sets[n].Clear();
                for (int i = 0; i < n; i++) sets[n].Add(material);
            }
            shown = new byte[chunks.Length];
            for (int i = 0; i < shown.Length; i++) shown[i] = 3;
            cam = null;
            nextCameraLookup = 0f;
        }

        void OnDisable()
        {
            for (int i = 0; i < shown.Length; i++) Show(i, 3);
            Shader.SetGlobalVector(GrassId, Vector4.zero);          // "show everything", for the Scene view
            Shader.SetGlobalVector(PlayerId, Vector4.zero);
        }

        void LateUpdate()
        {
            float max = Mathf.Max(0f, MaxDistance);
            float fade = Mathf.Max(4f, max * 0.22f);
            Shader.SetGlobalVector(GrassId, new Vector4(Mathf.Clamp01(DensityScale), max - fade, 1f / fade, Mathf.Max(0.01f, max)));

            IPlayer player = G.Player;
            Vector4 push = Vector4.zero;
            if (player.Exists)
            {
                Vector3 feet = player.Position;
                push = new Vector4(feet.x, feet.y, feet.z, pushRadius);
            }
            Shader.SetGlobalVector(PlayerId, push);

            if (!FindCamera(player)) return;
            Vector3 eye = cam.transform.position;
            for (int i = 0; i < chunks.Length; i++)
            {
                Vector3 c = centres[i];
                float dx = c.x - eye.x, dy = c.y - eye.y, dz = c.z - eye.z;
                float nearest = Mathf.Max(0f, Mathf.Sqrt(dx * dx + dy * dy + dz * dz) - radii[i]);
                float keep = KeepAt(nearest);
                Show(i, keep <= 0.001f ? 0 : keep <= FirstThird ? 1 : keep <= SecondThird ? 2 : 3);
            }
        }

        bool FindCamera(IPlayer player)
        {
            if (player.Exists && player.Cam != null) { cam = player.Cam; return true; }
            if (cam != null && cam.isActiveAndEnabled) return true;
            if (Time.unscaledTime < nextCameraLookup) return false;
            nextCameraLookup = Time.unscaledTime + 0.5f;
            cam = Camera.main;
            return cam != null;
        }

        void Show(int i, int subMeshes)
        {
            if (shown[i] == subMeshes) return;
            MeshRenderer r = chunks[i];
            if (r == null) return;
            if (subMeshes > 0) r.SetSharedMaterials(sets[subMeshes]);
            r.enabled = subMeshes > 0;
            shown[i] = (byte)subMeshes;
        }
    }
}
