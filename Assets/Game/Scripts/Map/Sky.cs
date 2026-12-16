using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Gradient sky that follows the weather by itself: the horizon is always the fog colour (so distant things melt
    /// into it) and the zenith is a deeper, bluer shade of it. Works on a runtime copy of the sky material.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class SkyTint : MonoBehaviour
    {
        public Material skyMaterial;
        [Tooltip("Multiplier applied to the fog colour to get the zenith colour.")] public Color zenithTint = new Color(0.50f, 0.70f, 1.04f, 1f);
        public Color groundTint = new Color(0.82f, 0.88f, 0.94f, 1f);

        static readonly int TopId = Shader.PropertyToID("_TopColor");
        static readonly int HorizonId = Shader.PropertyToID("_HorizonColor");
        static readonly int BottomId = Shader.PropertyToID("_BottomColor");

        Material instance;
        Color applied = new Color(-1f, -1f, -1f, 1f);

        void OnEnable()
        {
            if (skyMaterial == null) return;
            if (instance == null) instance = new Material(skyMaterial) { name = "Sky (runtime)", hideFlags = HideFlags.DontSave };
            RenderSettings.skybox = instance;
            applied.r = -1f;
            Apply();
        }

        void OnDisable() { if (skyMaterial != null && RenderSettings.skybox == instance) RenderSettings.skybox = skyMaterial; }

        void OnDestroy() { if (instance != null) Destroy(instance); }

        void LateUpdate() { Apply(); }

        void Apply()
        {
            if (instance == null) return;
            Color fog = RenderSettings.fogColor;
            if (Mathf.Abs(fog.r - applied.r) + Mathf.Abs(fog.g - applied.g) + Mathf.Abs(fog.b - applied.b) < 0.002f) return;
            applied = fog;
            instance.SetColor(HorizonId, fog);
            instance.SetColor(TopId, new Color(fog.r * zenithTint.r, fog.g * zenithTint.g, fog.b * zenithTint.b, 1f));
            instance.SetColor(BottomId, new Color(fog.r * groundTint.r, fog.g * groundTint.g, fog.b * groundTint.b, 1f));
        }
    }

    /// <summary>Slides the cloud layer across the sky with the wind and wraps it around the island.</summary>
    public class CloudDrift : MonoBehaviour
    {
        public Transform[] clouds;
        public float baseSpeed = 2.2f;
        public float wrapRadius = 430f;
        public Vector3 baseDirection = new Vector3(1f, 0f, 0.35f);

        void Update()
        {
            if (clouds == null) return;
            Vector3 wind = G.Weather.WindAt(Vector3.zero);
            Vector3 v = baseDirection.normalized * baseSpeed + new Vector3(wind.x, 0f, wind.z) * 2.5f;
            Vector3 step = v * Time.deltaTime;
            float wrap2 = wrapRadius * wrapRadius;
            for (int i = 0; i < clouds.Length; i++)
            {
                Transform c = clouds[i];
                if (c == null) continue;
                Vector3 p = c.position + step;
                if (p.x * p.x + p.z * p.z > wrap2 && p.x * step.x + p.z * step.z > 0f)
                {
                    p.x = -p.x * 0.985f;
                    p.z = -p.z * 0.985f;
                }
                c.position = p;
            }
        }
    }
}
