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
        const string BlobPath = ModelsDir + "/CloudBlob.asset";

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
                EditorUtility.SetDirty(sky);
                RenderSettings.skybox = sky;
                skyGo.AddComponent<SkyTint>().skyMaterial = sky;
            }
            else Debug.LogWarning("[PG] Sky shader not found; keeping the flat sky.");

            // Clouds.
            Mesh blob = CloudBlob();
            Material cloudMat = SceneContext.Mat("Cloud", new Color(1f, 1f, 1f, 1f), SceneContext.MatKind.Lit, false, 0f, new Color(0.34f, 0.36f, 0.40f));
            GameObject layer = ctx.Create("Clouds", ctx.lighting);
            var rng = new System.Random(4242);
            var list = new List<Transform>();
            const int count = 16;
            for (int i = 0; i < count; i++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float rad = Mathf.Lerp(120f, 410f, Mathf.Sqrt((float)rng.NextDouble()));
                float y = Mathf.Lerp(105f, 165f, (float)rng.NextDouble());
                var cloud = new GameObject("Cloud " + (i + 1).ToString("00"));
                cloud.transform.SetParent(layer.transform, false);
                cloud.transform.position = new Vector3(Mathf.Cos(ang) * rad, y, Mathf.Sin(ang) * rad);
                cloud.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                float size = Mathf.Lerp(14f, 30f, (float)rng.NextDouble());
                int blobs = 4 + rng.Next(3);
                for (int b = 0; b < blobs; b++)
                {
                    var g = new GameObject("Puff");
                    g.transform.SetParent(cloud.transform, false);
                    float t = blobs > 1 ? b / (float)(blobs - 1) - 0.5f : 0f;
                    float s = size * Mathf.Lerp(0.55f, 1f, 1f - Mathf.Abs(t) * 1.4f) * Mathf.Lerp(0.85f, 1.15f, (float)rng.NextDouble());
                    g.transform.localPosition = new Vector3(t * size * 1.9f, (float)(rng.NextDouble() - 0.35) * size * 0.25f, (float)(rng.NextDouble() - 0.5) * size * 0.6f);
                    g.transform.localScale = new Vector3(s, s * 0.62f, s * 0.85f);
                    g.transform.localRotation = Quaternion.Euler((float)rng.NextDouble() * 40f, (float)rng.NextDouble() * 360f, 0f);
                    g.AddComponent<MeshFilter>().sharedMesh = blob;
                    var r = g.AddComponent<MeshRenderer>();
                    r.sharedMaterial = cloudMat;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.lightProbeUsage = LightProbeUsage.Off;
                    r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                list.Add(cloud.transform);
            }
            var drift = layer.AddComponent<CloudDrift>();
            drift.clouds = list.ToArray();
        }

        /// <summary>Flat-shaded icosphere with 80 faces, radius 1, saved as an asset.</summary>
        static Mesh CloudBlob()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(BlobPath);
            if (existing != null) return existing;
            SceneContext.EnsureFolder(ModelsDir);

            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var f = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            // One subdivision.
            var cache = new Dictionary<long, int>();
            var f2 = new List<int>();
            for (int i = 0; i < f.Count; i += 3)
            {
                int a = f[i], b = f[i + 1], c = f[i + 2];
                int ab = Mid(v, cache, a, b), bc = Mid(v, cache, b, c), ca = Mid(v, cache, c, a);
                f2.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            // Flat shading: unshared vertices.
            var verts = new Vector3[f2.Count];
            var normals = new Vector3[f2.Count];
            var tris = new int[f2.Count];
            for (int i = 0; i < f2.Count; i += 3)
            {
                Vector3 a = v[f2[i]], b = v[f2[i + 1]], c = v[f2[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                verts[i] = a; verts[i + 1] = b; verts[i + 2] = c;
                normals[i] = normals[i + 1] = normals[i + 2] = n;
                tris[i] = i; tris[i + 1] = i + 1; tris[i + 2] = i + 2;
            }
            var mesh = new Mesh { name = "CloudBlob" };
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, BlobPath);
            return mesh;
        }

        static int Mid(List<Vector3> v, Dictionary<long, int> cache, int a, int b)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            int idx;
            if (cache.TryGetValue(key, out idx)) return idx;
            v.Add(((v[a] + v[b]) * 0.5f).normalized);
            idx = v.Count - 1;
            cache[key] = idx;
            return idx;
        }
    }
}
