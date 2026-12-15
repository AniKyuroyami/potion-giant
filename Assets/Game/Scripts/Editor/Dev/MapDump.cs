using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PotionGiant.EditorTools
{
    /// <summary>Dev tool: writes what the imported island FBX really contains, so axes, scale and materials can be checked.</summary>
    public static class MapDump
    {
        public static string Dump()
        {
            AssetDatabase.ImportAsset(MapImportSettings.MapPath, ImportAssetOptions.ForceUpdate);
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(MapImportSettings.MapPath);
            if (root == null) return "ERROR no model at " + MapImportSettings.MapPath;
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine("root " + root.name + " pos=" + root.transform.localPosition.ToString("F3") +
                          " rot=" + root.transform.localEulerAngles.ToString("F2") + " scale=" + root.transform.localScale.ToString("F3") +
                          " children=" + root.transform.childCount);
            long tris = 0;
            var meshes = new Dictionary<string, int>();
            var mats = new SortedDictionary<string, int>();
            var byPrefix = new SortedDictionary<string, int>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root.transform) continue;
                var mf = t.GetComponent<MeshFilter>();
                var mr = t.GetComponent<MeshRenderer>();
                string prefix = t.name;
                int dot = prefix.LastIndexOf('.');
                if (dot > 0) prefix = prefix.Substring(0, dot);
                byPrefix.TryGetValue(prefix, out int c);
                byPrefix[prefix] = c + 1;
                int tc = 0;
                string meshName = "-";
                Bounds b = new Bounds();
                if (mf != null && mf.sharedMesh != null)
                {
                    tc = mf.sharedMesh.triangles.Length / 3;
                    tris += tc;
                    meshName = mf.sharedMesh.name + "#" + mf.sharedMesh.GetInstanceID();
                    meshes.TryGetValue(mf.sharedMesh.name, out int mc);
                    meshes[mf.sharedMesh.name] = mc + 1;
                    b = mr != null ? mr.bounds : mf.sharedMesh.bounds;
                }
                string matNames = "";
                if (mr != null)
                {
                    foreach (var m in mr.sharedMaterials)
                    {
                        string mn = m != null ? m.name + "[" + m.shader.name + " " + ColorOf(m) + "]" : "NULL";
                        matNames += mn + ";";
                        string key = m != null ? m.name : "NULL";
                        mats.TryGetValue(key, out int mm);
                        mats[key] = mm + 1;
                    }
                }
                bool detail = prefix == "Clock Tower" || prefix == "Potion Giant" || prefix == "Giant Arm" || prefix == "Giant Bottle" ||
                              prefix == "Island Terrain" || prefix == "Sea" || prefix == "Potion Pool" || prefix == "Lookout Tower" ||
                              prefix == "Stone Shelter" || prefix == "Stone Circle" || c < 2;
                if (detail)
                    sb.AppendLine(string.Format(ci, "obj '{0}' parent='{1}' pos={2} rot={3} scale={4} mesh={5} tris={6} bmin={7} bmax={8} mats={9}",
                        t.name, t.parent.name, t.localPosition.ToString("F2"), t.localEulerAngles.ToString("F1"), t.localScale.ToString("F2"),
                        meshName, tc, b.min.ToString("F1"), b.max.ToString("F1"), matNames));
            }
            sb.AppendLine("total tris " + tris);
            foreach (var kv in byPrefix) sb.AppendLine("count " + kv.Key + " = " + kv.Value);
            foreach (var kv in meshes) sb.AppendLine("mesh " + kv.Key + " used " + kv.Value);
            foreach (var kv in mats) sb.AppendLine("mat " + kv.Key + " slots " + kv.Value);
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "AgentBridge", "mapdump.txt");
            File.WriteAllText(path, sb.ToString());
            return "wrote " + path;
        }

        static string ColorOf(Material m)
        {
            if (m.HasProperty("_BaseColor")) return "#" + ColorUtility.ToHtmlStringRGB(m.GetColor("_BaseColor"));
            if (m.HasProperty("_Color")) return "#" + ColorUtility.ToHtmlStringRGB(m.GetColor("_Color"));
            return "?";
        }
    }
}
