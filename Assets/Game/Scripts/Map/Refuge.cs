using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    public enum RefugeKind
    {
        Lookout,   // tower deck above the flood and acid line. Open to the sky: bad in lightning and blizzard.
        Shelter,   // roofed stone bunker: safe from lightning and blizzard. Low: floods, fills with acid.
        Clearing,  // paved stone circle with a brazier: nothing burns or collapses here, warm in a blizzard.
        HighGround, // a marked spot on the cliff plateau: above flood and acid, like a lookout.
    }

    /// <summary>
    /// A purpose-built safe spot. Every region has at least one refuge for every disaster that is deadly there,
    /// so a potion is never an unavoidable death: the HUD points at the nearest valid one when a potion is thrown.
    /// </summary>
    [DisallowMultipleComponent]
    public class Refuge : MonoBehaviour
    {
        public RefugeKind kind;
        public Region region;
        [Tooltip("Where the player should stand (world space).")] public Vector3 standPoint;
        [Tooltip("Optional beacon object (light beam); the RefugeGuide toggles it.")] public GameObject beacon;

        public static readonly List<Refuge> All = new List<Refuge>(32);

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        /// <summary>Does this kind of refuge protect against this potion?</summary>
        public static bool Protects(RefugeKind kind, PotionType threat)
        {
            switch (threat)
            {
                case PotionType.Red: return kind == RefugeKind.Clearing;                              // fire
                case PotionType.Blue: return kind == RefugeKind.Lookout || kind == RefugeKind.HighGround;    // flood
                case PotionType.Yellow: return kind == RefugeKind.Shelter;                            // lightning
                case PotionType.Green: return kind == RefugeKind.Lookout || kind == RefugeKind.HighGround;   // acid fog
                case PotionType.White: return kind == RefugeKind.Shelter || kind == RefugeKind.Clearing; // blizzard
                case PotionType.Purple: return kind == RefugeKind.Clearing;                           // quake
                case PotionType.Orange: return kind == RefugeKind.Shelter;                            // meteor shower
                case PotionType.Teal: return kind == RefugeKind.Shelter;                              // tornado
                default: return false;
            }
        }

        /// <summary>
        /// Is this point on a lookout tower's deck (or the open top of its last ramp), above the highest flood? During a
        /// flood lightning leaves these spots alone, so the two together always have a survivor's place.
        /// </summary>
        public static bool OnLookoutAboveFlood(Vector3 feet)
        {
            if (feet.y <= RegionMap.FloodTop) return false;
            for (int i = 0; i < All.Count; i++)
            {
                Refuge r = All[i];
                if (r.kind != RefugeKind.Lookout) continue;
                float dx = r.standPoint.x - feet.x, dz = r.standPoint.z - feet.z;
                if (dx * dx + dz * dz <= 7.5f * 7.5f) return true;
            }
            return false;
        }

        /// <summary>Nearest refuge that protects against the threat (flat distance). Null if none registered.</summary>
        public static Refuge Nearest(Vector3 from, PotionType threat)
        {
            Refuge best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < All.Count; i++)
            {
                Refuge r = All[i];
                if (!Protects(r.kind, threat)) continue;
                float dx = r.standPoint.x - from.x, dz = r.standPoint.z - from.z;
                float d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = r; }
            }
            return best;
        }

        public static string Advice(PotionType threat)
        {
            switch (threat)
            {
                case PotionType.Red: return "Get to a stone circle, away from anything wooden";
                case PotionType.Blue: return "Climb a lookout tower or the cliff plateau";
                case PotionType.Yellow: return "Get under a roof: shelter, tunnel or house";
                case PotionType.Green: return "Get high: lookout tower or the cliffs";
                case PotionType.White: return "Get indoors or stand by a brazier";
                case PotionType.Purple: return "Get into the open: a stone circle, away from walls";
                case PotionType.Orange: return "Get under a stone roof: shelter or tunnel";
                case PotionType.Teal: return "Get inside a stone shelter or tunnel";
                default: return "";
            }
        }
    }
}
