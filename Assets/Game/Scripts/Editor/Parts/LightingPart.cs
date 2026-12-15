using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 150. Sun, ambient and fog defaults (the weather system drives them at runtime), the post-processing volume
    /// and the three quality tiers (Low / Medium / High URP assets wired into Quality Settings).
    /// </summary>
    public class LightingPart : IScenePart
    {
        public int Order { get { return 150; } }
        public bool AppliesTo(SceneKind kind) { return true; }

        const string SettingsDir = SceneContext.Root + "/Settings";
        const string VolumePath = SettingsDir + "/GameVolume.asset";
        const string SourceRpAsset = "Assets/Settings/PC_RPAsset.asset";

        public void Build(SceneContext ctx)
        {
            // Sun.
            GameObject sunGo = ctx.Create("Sun", ctx.lighting);
            sunGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.955f, 0.86f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.72f;
            sun.shadowBias = 0.06f;
            sun.shadowNormalBias = 0.5f;
            var sunData = sunGo.AddComponent<UniversalAdditionalLightData>();
            sunData.usePipelineSettings = true;
            RenderSettings.sun = sun;
            ctx.sun = sun;

            // Flat-colour sky, ambient and fog: the classic low-poly look. WeatherSystem blends these at runtime.
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.52f, 0.60f, 0.68f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.62f, 0.78f, 0.93f);
            RenderSettings.fogStartDistance = 100f;
            RenderSettings.fogEndDistance = 400f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0.35f;
            RenderSettings.subtractiveShadowColor = new Color(0.42f, 0.48f, 0.62f);

            // Post-processing.
            GameObject volGo = ctx.Create("Post Processing", ctx.lighting);
            var volume = volGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 0;
            volume.sharedProfile = BuildVolumeProfile();

            // Quality tiers + the component that applies the player's choice.
            try { SetupQualityTiers(); }
            catch (System.Exception e) { Debug.LogWarning("[PG] Quality tier setup skipped: " + e.Message); }
            GameObject q = ctx.Create("Quality", ctx.systems);
            q.AddComponent<QualityApplier>();
        }

        static VolumeProfile BuildVolumeProfile()
        {
            SceneContext.EnsureFolder(SettingsDir);
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumePath);
            }
            for (int i = profile.components.Count - 1; i >= 0; i--)
            {
                VolumeComponent c = profile.components[i];
                if (c != null) Object.DestroyImmediate(c, true);
            }
            profile.components.Clear();

            var tone = Add<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.Neutral);

            var bloom = Add<Bloom>(profile);
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.62f);

            var color = Add<ColorAdjustments>(profile);
            color.postExposure.Override(0.12f);
            color.contrast.Override(10f);
            color.saturation.Override(16f);

            var vig = Add<Vignette>(profile);
            vig.intensity.Override(0.2f);
            vig.smoothness.Override(0.45f);

            EditorUtility.SetDirty(profile);
            return profile;
        }

        static T Add<T>(VolumeProfile profile) where T : VolumeComponent
        {
            T c = profile.Add<T>(true);
            c.name = typeof(T).Name;
            c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }

        // ------------------------------------------------------------------------------------------------------------

        struct Tier
        {
            public string name; public float shadowDistance; public int cascades; public int shadowRes; public int msaa;
            public float renderScale; public bool softShadows; public float lodBias;
        }

        static readonly Tier[] Tiers =
        {
            new Tier { name = "Low", shadowDistance = 45f, cascades = 1, shadowRes = 1024, msaa = 1, renderScale = 0.85f, softShadows = false, lodBias = 0.7f },
            new Tier { name = "Medium", shadowDistance = 90f, cascades = 2, shadowRes = 2048, msaa = 2, renderScale = 1f, softShadows = true, lodBias = 1f },
            new Tier { name = "High", shadowDistance = 150f, cascades = 4, shadowRes = 4096, msaa = 4, renderScale = 1f, softShadows = true, lodBias = 1.6f },
        };

        static void SetupQualityTiers()
        {
            SceneContext.EnsureFolder(SettingsDir);
            var assets = new RenderPipelineAsset[Tiers.Length];
            for (int i = 0; i < Tiers.Length; i++)
            {
                string path = SettingsDir + "/PG_" + Tiers[i].name + "_RPAsset.asset";
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                if (asset == null)
                {
                    if (!AssetDatabase.CopyAsset(SourceRpAsset, path)) throw new System.Exception("cannot copy " + SourceRpAsset);
                    asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                }
                var so = new SerializedObject(asset);
                Set(so, "m_ShadowDistance", Tiers[i].shadowDistance);
                Set(so, "m_ShadowCascadeCount", Tiers[i].cascades);
                Set(so, "m_MainLightShadowmapResolution", Tiers[i].shadowRes);
                Set(so, "m_MSAA", Tiers[i].msaa);
                Set(so, "m_RenderScale", Tiers[i].renderScale);
                Set(so, "m_SoftShadowsSupported", Tiers[i].softShadows);
                Set(so, "m_SupportsHDR", true);
                Set(so, "m_MainLightShadowsSupported", true);
                Set(so, "m_AdditionalLightShadowsSupported", false);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
                assets[i] = asset;
            }

            Object qsObject = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0];
            var qs = new SerializedObject(qsObject);
            SerializedProperty levels = qs.FindProperty("m_QualitySettings");
            if (levels == null || !levels.isArray || levels.arraySize == 0) throw new System.Exception("no quality levels");
            while (levels.arraySize < Tiers.Length) levels.InsertArrayElementAtIndex(levels.arraySize - 1);
            while (levels.arraySize > Tiers.Length) levels.DeleteArrayElementAtIndex(levels.arraySize - 1);
            for (int i = 0; i < Tiers.Length; i++)
            {
                SerializedProperty el = levels.GetArrayElementAtIndex(i);
                SetRel(el, "name", Tiers[i].name);
                SerializedProperty rp = el.FindPropertyRelative("customRenderPipeline");
                if (rp != null) rp.objectReferenceValue = assets[i];
                SerializedProperty lod = el.FindPropertyRelative("lodBias");
                if (lod != null) lod.floatValue = Tiers[i].lodBias;
                SerializedProperty vs = el.FindPropertyRelative("vSyncCount");
                if (vs != null) vs.intValue = 1;
                SerializedProperty aniso = el.FindPropertyRelative("anisotropicTextures");
                if (aniso != null) aniso.intValue = i == 0 ? 0 : 1;
            }
            SerializedProperty current = qs.FindProperty("m_CurrentQuality");
            if (current != null) current.intValue = Tiers.Length - 1;
            qs.ApplyModifiedPropertiesWithoutUndo();
            QualitySettings.SetQualityLevel(Tiers.Length - 1, true);
        }

        static void Set(SerializedObject so, string prop, float v) { SerializedProperty p = so.FindProperty(prop); if (p != null) p.floatValue = v; }
        static void Set(SerializedObject so, string prop, bool v) { SerializedProperty p = so.FindProperty(prop); if (p != null) p.boolValue = v; }
        static void Set(SerializedObject so, string prop, int v)
        {
            SerializedProperty p = so.FindProperty(prop);
            if (p == null) return;
            if (p.propertyType == SerializedPropertyType.Enum) p.intValue = v;
            else if (p.propertyType == SerializedPropertyType.Float) p.floatValue = v;
            else p.intValue = v;
        }
        static void SetRel(SerializedProperty parent, string prop, string v) { SerializedProperty p = parent.FindPropertyRelative(prop); if (p != null) p.stringValue = v; }
    }
}
