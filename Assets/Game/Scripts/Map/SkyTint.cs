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

        static readonly int CoverId = Shader.PropertyToID("_CloudCover");
        static readonly int DarknessId = Shader.PropertyToID("_Darkness");
        static readonly int HazeId = Shader.PropertyToID("_Haze");
        static readonly int DriftId = Shader.PropertyToID("_SkyDrift");
        static readonly int GlobalTopId = Shader.PropertyToID("_PgSkyTop");
        static readonly int GlobalDriftId = Shader.PropertyToID("_PgSkyDrift");

        float cloudCover = 0.32f, darkness, drift;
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

        void LateUpdate()
        {
            Apply();
            if (instance == null) return;
            // Clouds gather and darken with the weather, and drift with the wind.
            WeatherKind kind = G.Weather.Current;
            float cover = kind == WeatherKind.Clear ? 0.32f : kind == WeatherKind.Storm ? 1f : kind == WeatherKind.Fog ? 0.5f : 0.8f;
            float dark = kind == WeatherKind.Storm ? 0.75f : kind == WeatherKind.Rain ? 0.4f : kind == WeatherKind.Overcast ? 0.15f : 0f;
            float k = 1f - Mathf.Exp(-0.5f * Time.deltaTime);
            cloudCover = Mathf.Lerp(cloudCover, cover, k);
            darkness = Mathf.Lerp(darkness, dark, k);
            drift += Time.deltaTime * (0.0006f + 0.0001f * G.Weather.WindAt(Vector3.zero).magnitude);
            instance.SetFloat(CoverId, cloudCover);
            instance.SetFloat(DarknessId, darkness);
            instance.SetFloat(HazeId, Mathf.MoveTowards(instance.GetFloat(HazeId), kind == WeatherKind.Fog ? 0.8f : 0f, 0.2f * Time.deltaTime));
            instance.SetVector(DriftId, new Vector4(drift, drift * 0.6f, drift * 2f, drift * 0.7f));
            Color top = instance.GetColor(TopId);
            Shader.SetGlobalVector(GlobalTopId, new Vector4(top.r, top.g, top.b, 1f));      // the sea reflects the same sky
            Shader.SetGlobalVector(GlobalDriftId, new Vector4(drift, cloudCover, darkness, 0f));
        }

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
}
