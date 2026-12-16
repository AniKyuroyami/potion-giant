using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PotionGiant.EditorTools
{
    /// <summary>Dev tool: renders the open scene from a given viewpoint to Temp/AgentBridge/shots/{name}.png (edit or play mode).</summary>
    public static class Shot
    {
        /// <summary>arg = "name;px,py,pz;lx,ly,lz[;fov]"</summary>
        public static string Take(string arg)
        {
            string[] parts = arg.Split(';');
            if (parts.Length < 3) return "ERROR usage: name;px,py,pz;lx,ly,lz[;fov]";
            Vector3 pos = Parse(parts[1]), look = Parse(parts[2]);
            float fov = parts.Length > 3 ? float.Parse(parts[3], CultureInfo.InvariantCulture) : 70f;
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "AgentBridge", "shots");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, parts[0] + ".png");

            var go = new GameObject("~ShotCamera") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.transform.position = pos;
                cam.transform.LookAt(look);
                cam.fieldOfView = fov;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 1200f;
                cam.clearFlags = RenderSettings.skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                cam.backgroundColor = RenderSettings.fogColor;
                var data = go.AddComponent<UniversalAdditionalCameraData>();
                data.renderPostProcessing = true;
                const int w = 1280, h = 720;
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                cam.targetTexture = null;
                File.WriteAllBytes(file, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
            finally { Object.DestroyImmediate(go); }
            return "saved " + file;
        }

        static Vector3 Parse(string s)
        {
            string[] v = s.Split(',');
            return new Vector3(float.Parse(v[0], CultureInfo.InvariantCulture), float.Parse(v[1], CultureInfo.InvariantCulture), float.Parse(v[2], CultureInfo.InvariantCulture));
        }
    }
}
