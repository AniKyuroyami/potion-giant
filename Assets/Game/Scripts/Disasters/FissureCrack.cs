using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// One pooled crack left behind by a quake fissure: a jagged dark shape (unit-radius mesh made by the scene
    /// builder) that is draped over the terrain where the ground split and tears open with a quick snap.
    /// It stays until the run resets. Lives as an inactive child of the QuakeDisaster object; QuakeFx owns the pool.
    /// </summary>
    public class FissureCrack : MonoBehaviour
    {
        /// <summary>Height above the sampled ground. The terrain facets can stand a few centimetres proud of the height field.</summary>
        public const float Lift = 0.11f;
        const float OpenTime = 0.28f;

        public MeshFilter filter;
        public MeshRenderer rend;

        public bool InUse { get; private set; }
        public bool Opening { get; private set; }

        Mesh mesh;
        Vector3[] unit;     // the flat unit-radius shape
        Vector3[] verts;
        float openT;

        void EnsureMesh()
        {
            if (mesh != null) return;
            mesh = filter.mesh;     // private copy: each crack bends to its own patch of ground
            unit = mesh.vertices;
            verts = new Vector3[unit.Length];
            mesh.MarkDynamic();
        }

        /// <summary>Drapes the crack over the ground at centre (radius in metres, yaw in degrees) and starts the tear animation.</summary>
        public void Open(Vector3 centre, float radius, float yawDeg)
        {
            if (filter == null) return;
            EnsureMesh();
            float baseY = RegionMap.GroundHeight(centre.x, centre.z);
            float c = Mathf.Cos(yawDeg * Mathf.Deg2Rad), s = Mathf.Sin(yawDeg * Mathf.Deg2Rad);
            for (int i = 0; i < unit.Length; i++)
            {
                Vector3 u = unit[i];
                float lx = (u.x * c + u.z * s) * radius;
                float lz = (u.z * c - u.x * s) * radius;
                float y = RegionMap.GroundHeight(centre.x + lx, centre.z + lz) - baseY + Lift;
                verts[i] = new Vector3(lx, y, lz);
            }
            mesh.vertices = verts;
            mesh.RecalculateBounds();

            Transform t = transform;
            t.SetPositionAndRotation(new Vector3(centre.x, baseY, centre.z), Quaternion.identity);
            t.localScale = new Vector3(0.12f, 1f, 0.12f);
            openT = 0f;
            Opening = true;
            InUse = true;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        /// <summary>Advances the tear animation (called by QuakeFx while Opening).</summary>
        public void Tick(float dt)
        {
            if (!Opening) return;
            openT += dt;
            float k = Mathf.Clamp01(openT / OpenTime);
            float inv = 1f - k;
            float s = 1f - inv * inv * inv + 0.16f * Mathf.Sin(k * Mathf.PI) * inv;     // snap open with a small overshoot
            if (k >= 1f) { s = 1f; Opening = false; }
            transform.localScale = new Vector3(s, 1f, s);
        }

        public void Hide()
        {
            InUse = false;
            Opening = false;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }
    }
}
