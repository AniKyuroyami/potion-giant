using UnityEditor;
using UnityEngine;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// The animated effect pictures (flame, smoke, fireball: 8 x 8 frames, drawn by Tools/art/fx_sheets.py), the water, pool
    /// and sky textures, and the settings they need. Used by the disaster parts, EnvironmentPart and SkyPart.
    /// </summary>
    public static class FxArt
    {
        const string Dir = SceneContext.TexturesDir + "/fx/";
        public static Texture2D Flame { get { return Load("fx_flame", true); } }
        public static Texture2D Smoke { get { return Load("fx_smoke", true); } }
        public static Texture2D Fireball { get { return Load("fx_fireball", true); } }

        /// <summary>Loads a picture from Textures/fx and fixes its import settings the first time. data = normals, masks, heights.</summary>
        public static Texture2D Load(string name, bool clamp, bool data = false, bool exact = false)
        {
            string path = Dir + name + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) { Debug.LogWarning("[PG] FxArt: missing " + path); return null; }
            TextureWrapMode wrap = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            TextureImporterCompression packing = exact ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
            if (importer.sRGBTexture == data || importer.wrapMode != wrap || importer.textureCompression != packing ||
                importer.mipmapEnabled == exact || importer.textureType != TextureImporterType.Default)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = !data;
                importer.alphaIsTransparency = !data;
                importer.wrapMode = wrap;
                importer.mipmapEnabled = !exact;
                importer.textureCompression = packing;
                importer.maxTextureSize = 2048;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Puts a frame sheet on a particle material and fades it out right in front of the camera, so it never fills the screen.</summary>
        public static Material Sheet(Material m, Texture2D sheet, Color tint)
        {
            if (m == null || sheet == null) return m;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", sheet);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", sheet);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            const float near = 0.8f, far = 4.5f;
            if (m.HasProperty("_CameraFadeParams"))
            {
                m.SetFloat("_CameraFadingEnabled", 1f);
                m.SetFloat("_CameraNearFadeDistance", near);
                m.SetFloat("_CameraFarFadeDistance", far);
                m.SetVector("_CameraFadeParams", new Vector4(near, 1f / (far - near), 0f, 0f));
                m.EnableKeyword("_FADING_ON");
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Plays the frames from..to (0..1) over each particle's life.</summary>
        public static void Flipbook(ParticleSystem ps, float from, float to)
        {
            ParticleSystem.TextureSheetAnimationModule sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = 8;
            sheet.numTilesY = 8;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.cycleCount = 1;
            sheet.startFrame = 0f;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, from, 1f, to));
        }

        /// <summary>Upright flame tongues standing on their spot: the picture does the moving.</summary>
        public static void StandingFlame(ParticleSystem ps)
        {
            Flipbook(ps, 0.06f, 0.97f);
            ParticleSystem.MainModule main = ps.main;
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.10f, 0.10f);
            main.flipRotation = 0f;
            ParticleSystem.RotationOverLifetimeModule spin = ps.rotationOverLifetime;
            spin.enabled = false;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.VerticalBillboard;
            r.pivot = new Vector3(0f, 0.34f, 0f);
            r.flip = new Vector3(0.5f, 0f, 0f);
            r.sortMode = ParticleSystemSortMode.Distance;
        }

        /// <summary>One of the three looks of PG_Water. Keeps the material's path, so scene references stay valid.</summary>
        public static Material Water(Material m, string mode, string surface)
        {
            Shader shader = Shader.Find("PotionGiant/Water");
            if (shader == null || m == null) { Debug.LogWarning("[PG] FxArt: water shader not found"); return m; }
            m.shader = shader;
            m.shaderKeywords = new string[0];
            foreach (string k in new[] { "WATER", "ICE", "ACID" })
                if (k == mode) m.EnableKeyword("_MODE_" + k); else m.DisableKeyword("_MODE_" + k);
            m.SetFloat("_FoamDepth", 0.16f);     // thin shoreline foam: the swamp pools are shallow everywhere
            m.SetFloat("_Mode", mode == "WATER" ? 0f : mode == "ICE" ? 1f : 2f);
            m.SetColor("_BaseColor", Color.white);
            if (mode == "ACID")
            {
                m.SetColor("_ShallowColor", new Color(0.62f, 0.92f, 0.18f));
                m.SetColor("_DeepColor", new Color(0.12f, 0.36f, 0.04f));
                m.SetColor("_FoamColor", new Color(0.86f, 1f, 0.50f));
                m.SetColor("_GlowColor", new Color(0.20f, 0.46f, 0.04f));
                m.SetFloat("_Clarity", 1.2f);
            }
            m.SetTexture("_RippleTex", Load("water_normal", false, true));
            m.SetTexture("_FoamTex", Load("water_foam", false, true));
            if (surface != null) m.SetTexture("_SurfTex", Load(surface, false, true));
            m.SetTexture("_ShoreTex", Load("water_shore", true, true, true));
            m.SetTexture("_SkyTex", Load("sky_cumulus", false, true));
            m.renderQueue = -1;
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Material Pool(Material m)
        {
            Shader shader = Shader.Find("PotionGiant/Pool");
            if (shader == null || m == null) return m;
            m.shader = shader;
            m.SetColor("_BaseColor", Color.white);
            m.SetColor("_EmissionColor", new Color(2.6f, 0.55f, 2.4f, 1f));
            m.SetTexture("_SwirlTex", Load("water_swirl", false, true));
            m.SetTexture("_BubbleTex", Load("water_bubbles", false, true));
            m.renderQueue = -1;
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
