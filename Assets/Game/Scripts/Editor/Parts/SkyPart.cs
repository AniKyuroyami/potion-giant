using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PotionGiant.EditorTools
{
    /// <summary>Order 160. Gradient sky that follows the weather, and a layer of drifting low-poly clouds.</summary>
    public class SkyPart : IScenePart
    {
        public int Order { get { return 160; } }
        public bool AppliesTo(SceneKind kind) { return true; }

        const string ModelsDir = SceneContext.Root + "/Models";

        public void Build(SceneContext ctx)
        {
            // Sky.
            Shader skyShader = Shader.Find("PotionGiant/GradientSky");
            GameObject skyGo = ctx.Create("Sky", ctx.lighting);
            if (skyShader != null)
            {
                SceneContext.EnsureFolder(SceneContext.MaterialsDir);
                string path = SceneContext.MaterialsDir + "/Sky.mat";
                var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (sky == null) { sky = new Material(skyShader); AssetDatabase.CreateAsset(sky, path); }
                else if (sky.shader != skyShader) sky.shader = skyShader;
                Color fog = RenderSettings.fogColor;
                sky.SetColor("_HorizonColor", fog);
                sky.SetColor("_TopColor", new Color(fog.r * 0.50f, fog.g * 0.70f, Mathf.Min(1f, fog.b * 1.04f), 1f));
                sky.SetColor("_BottomColor", new Color(fog.r * 0.82f, fog.g * 0.88f, fog.b * 0.94f, 1f));
                sky.SetTexture("_CumulusTex", FxArt.Load("sky_cumulus", false, true));     // painted clouds, lit by the shader
                sky.SetTexture("_NoiseTex", FxArt.Load("sky_noise", false, true));
                sky.SetFloat("_CloudCover", 0.32f);
                EditorUtility.SetDirty(sky);
                RenderSettings.skybox = sky;
                skyGo.AddComponent<SkyTint>().skyMaterial = sky;
            }
            else Debug.LogWarning("[PG] Sky shader not found; keeping the flat sky.");
        }
    }
}
