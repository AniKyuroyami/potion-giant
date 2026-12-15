using System.Text;
using UnityEditor;
using UnityEngine;

namespace PotionGiant.EditorTools
{
    /// <summary>Dev check of the built Game scene's map: heights, refuges, walkability probes. Returns a text report.</summary>
    public static class MapCheck
    {
        public static string Run()
        {
            var sb = new StringBuilder();
            var data = AssetDatabase.LoadAssetAtPath<MapHeightData>("Assets/Game/ScriptableObjects/MapHeightData.asset");
            RegionMap.SetHeightData(data);
            sb.AppendLine("heightData valid=" + (data != null && data.IsValid));
            for (int i = 0; i < 5; i++)
            {
                var r = (Region)i;
                sb.Append(r).Append(": ");
                foreach (float rad in new[] { 26.5f, 60f, 100f, 140f })
                    sb.Append(rad).Append("m=").Append(RegionMap.Point(r, rad).y.ToString("F1")).Append(' ');
                sb.AppendLine();
            }
            Physics.SyncTransforms();
            var refuges = Object.FindObjectsByType<Refuge>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            sb.AppendLine("refuges=" + refuges.Length);
            int structure = 1 << LayerMask.NameToLayer("Structure"), terrain = 1 << LayerMask.NameToLayer("Terrain");
            foreach (Refuge r in refuges)
            {
                Vector3 sp = r.standPoint;
                RaycastHit hit;
                bool floor = Physics.Raycast(sp + Vector3.up * 1.0f, Vector3.down, out hit, 4f, structure | terrain);
                bool roof = Physics.Raycast(sp + Vector3.up * 1.6f, Vector3.up, 6f, structure);
                bool blocked = Physics.CheckCapsule(sp + Vector3.up * 0.45f, sp + Vector3.up * 1.45f, 0.33f, structure | terrain);
                sb.Append(r.kind).Append(' ').Append(r.region).Append(" stand=").Append(sp.ToString("F1"))
                  .Append(" ground=").Append(RegionMap.GroundHeight(sp.x, sp.z).ToString("F1"))
                  .Append(" floorBelow=").Append(floor ? (sp.y - hit.point.y).ToString("F2") : "NONE")
                  .Append(" roof=").Append(roof).Append(" blocked=").Append(blocked).AppendLine();
            }
            var objs = Object.FindObjectsByType<MapObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int col = 0; foreach (var o in objs) if (o.GetComponent<Collider>() != null) col++;
            sb.AppendLine("mapObjects=" + objs.Length + " withCollider=" + col
                + " burnable=" + Object.FindObjectsByType<Burnable>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length
                + " collapsible=" + Object.FindObjectsByType<Collapsible>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length
                + " boulders=" + Object.FindObjectsByType<RollingBoulder>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length);
            return sb.ToString();
        }
    }
}
