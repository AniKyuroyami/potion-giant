using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    public enum MapObjectKind
    {
        Terrain, Sea, PotionPool, Giant,
        House, ClockTower, Tree, Pine, DeadTree, Boardwalk, LilyPad,
        RuinTunnel, RuinArch, RuinWall, RuinPillar, Boulder,
        LookoutTower, StoneShelter, StoneCircle,
    }

    /// <summary>
    /// Tag on every island object. Added by the SceneBuilder from the FBX object name. Keeps a static registry so
    /// disasters never need Find calls. Burnable / Collapsible / RollingBoulder / Refuge sit next to it.
    /// </summary>
    [DisallowMultipleComponent]
    public class MapObject : MonoBehaviour
    {
        public MapObjectKind kind;
        public Region region;
        [Tooltip("World-space Y of the highest point.")] public float topY;
        [Tooltip("World-space Y of the base (ground contact).")] public float baseY;
        [Tooltip("Horizontal radius of the footprint in metres.")] public float footprintRadius = 1f;
        [Tooltip("True once burnt down or collapsed this run; such objects are no longer tall or shelter.")] public bool destroyed;

        public static readonly List<MapObject> All = new List<MapObject>(512);

        public Vector3 Position { get { return transform.position; } }
        public Vector3 TopPoint { get { Vector3 p = transform.position; p.y = topY; return p; } }
        public float Height { get { return topY - baseY; } }

        /// <summary>Tall things lightning likes: trees, towers, houses.</summary>
        public bool IsTall
        {
            get
            {
                if (destroyed) return false;
                switch (kind)
                {
                    case MapObjectKind.Tree:
                    case MapObjectKind.Pine:
                    case MapObjectKind.DeadTree:
                    case MapObjectKind.ClockTower:
                    case MapObjectKind.LookoutTower:
                    case MapObjectKind.House:
                        return true;
                    default:
                        return false;
                }
            }
        }

        public bool IsTreeLike
        {
            get { return kind == MapObjectKind.Tree || kind == MapObjectKind.Pine || kind == MapObjectKind.DeadTree; }
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        /// <summary>Flat (XZ) distance from a point to this object's centre.</summary>
        public float FlatDistance(Vector3 p)
        {
            Vector3 c = transform.position;
            float dx = c.x - p.x, dz = c.z - p.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
