using UnityEditor;
using UnityEngine;

namespace PotionGiant.EditorTools
{
    /// <summary>Dev tool: drops a prefab into the open scene, fast-forwards its particle systems and takes a Shot.</summary>
    public static class FxPreview
    {
        /// <summary>arg = "assetPath|scale|px,py,pz|seconds|shotArg"</summary>
        public static string Run(string arg)
        {
            string[] a = arg.Split('|');
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(a[0]);
            if (prefab == null) return "ERROR no prefab at " + a[0];
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                float scale = float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture);
                string[] p = a[2].Split(',');
                go.transform.position = new Vector3(float.Parse(p[0]), float.Parse(p[1]), float.Parse(p[2]));
                go.transform.localScale = Vector3.one * scale;
                float secs = float.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture);
                var sb = new System.Text.StringBuilder();
                foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ps.Simulate(secs, true, true);
                    var m = ps.main;
                    sb.Append(ps.name).Append(": particles=").Append(ps.particleCount).Append(" max=").Append(m.maxParticles)
                      .Append(" scaling=").Append(m.scalingMode).Append(" space=").Append(m.simulationSpace).Append("; ");
                }
                var b = new Bounds(go.transform.position, Vector3.zero);
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true)) b.Encapsulate(r.bounds);
                sb.Append(" bounds=").Append(b.size.ToString("F1")).Append(" centre=").Append(b.center.ToString("F1"));
                return Shot.Take(a[4]) + " | " + sb;
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
