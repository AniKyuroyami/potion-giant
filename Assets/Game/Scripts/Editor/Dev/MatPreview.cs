using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PotionGiant.EditorTools
{
    /// <summary>Dev tool: shader errors and material previews without touching the open scene's contents.</summary>
    public static class MatPreview
    {
        /// <summary>Reimports a shader and returns its compiler messages. Argument: asset path.</summary>
        public static string Shader(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (shader == null) return "ERROR: no shader at " + path;
            var m = new Material(shader);
            for (int i = 0; i < m.passCount; i++) ShaderUtil.CompilePass(m, i, true);
            var sb = new StringBuilder();
            foreach (var msg in ShaderUtil.GetShaderMessages(shader))
                sb.AppendLine(msg.severity + " line " + msg.line + " (" + msg.platform + ", " + Path.GetFileName(msg.file) + "): " + msg.message);
            Object.DestroyImmediate(m);
            return sb.Length == 0 ? "shader OK: " + shader.name + ", " + shader.passCount + " passes" : sb.ToString();
        }

        /// <summary>Argument: "name|materialPath|mesh|scale". mesh = Plane, Sphere, Cube, Quad, Cylinder or an asset path
        /// (the first mesh in it, or "asset.fbx#MeshName"). Writes Temp/AgentBridge/shots/{name}.png, 1280 x 720.</summary>
        public static string Run(string arg)
        {
            string[] a = arg.Split('|');
            var mat = AssetDatabase.LoadAssetAtPath<Material>(a[1]);
            if (mat == null) return "ERROR: no material at " + a[1];
            string meshName = a.Length > 2 ? a[2] : "Sphere";
            float scale = a.Length > 3 ? float.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture) : 1f;
            Mesh mesh = null;
            if (meshName.Contains("/"))
            {
                string[] m = meshName.Split('#');
                foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(m[0]))
                    if (o is Mesh && (m.Length < 2 || o.name == m[1])) { mesh = (Mesh)o; break; }
            }
            else mesh = Resources.GetBuiltinResource<Mesh>(meshName + ".fbx");
            if (mesh == null) return "ERROR: no mesh " + meshName;

            var centre = new Vector3(3000f, 200f, 3000f);
            var go = new GameObject("MatPreview") { hideFlags = HideFlags.HideAndDontSave };
            var camGo = new GameObject("MatPreviewCam") { hideFlags = HideFlags.HideAndDontSave };
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            try
            {
                go.transform.position = centre;
                go.transform.localScale = Vector3.one * scale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                var mats = new Material[mesh.subMeshCount];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
                float radius = Mathf.Max(0.5f, r.bounds.extents.magnitude);
                var cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 35f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 2000f;
                cam.clearFlags = CameraClearFlags.Skybox;
                camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
                Vector3 dir = new Vector3(0.6f, 0.5f, -1f).normalized;
                cam.transform.position = r.bounds.center + dir * radius * 2.6f;
                cam.transform.LookAt(r.bounds.center);
                bool fog = RenderSettings.fog;
                RenderSettings.fog = false;
                cam.targetTexture = rt;
                cam.Render();
                RenderSettings.fog = fog;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                string dirPath = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "AgentBridge", "shots");
                Directory.CreateDirectory(dirPath);
                string file = Path.Combine(dirPath, a[0] + ".png");
                File.WriteAllBytes(file, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                cam.targetTexture = null;
                return file;
            }
            finally
            {
                RenderTexture.active = null;
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(camGo);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }
    }
}
