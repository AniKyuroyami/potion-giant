using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>Combo rules (from wave 4, when two potions overlap, and only once combos are unlocked).</summary>
    public static class ComboRules
    {
        public const int FirstWave = 4;
        public static bool Enabled { get { return G.Progress.CombosUnlocked && G.Flow.Wave >= FirstWave; } }
        static bool Both(PotionType a, PotionType b) { return Enabled && Disaster.IsRunning(a) && Disaster.IsRunning(b); }

        /// <summary>A strike on water hurts anyone in water within 25 m.</summary>
        public static bool FloodLightning { get { return Both(PotionType.Blue, PotionType.Yellow); } }
        /// <summary>Steam: visibility 8 m for 10 s and the fire goes out.</summary>
        public static bool FireBlizzard { get { return Both(PotionType.Red, PotionType.White); } }
        /// <summary>The water itself does 6 HP/s on contact.</summary>
        public static bool AcidFlood { get { return Both(PotionType.Green, PotionType.Blue); } }
        /// <summary>The water rises twice as fast.</summary>
        public static bool QuakeFlood { get { return Both(PotionType.Purple, PotionType.Blue); } }
        /// <summary>Meteors landing in a fire region ignite burnables around the impact even outside the fire.</summary>
        public static bool MeteorFire { get { return Both(PotionType.Orange, PotionType.Red); } }
        /// <summary>A tornado over flood water becomes a waterspout: its pull radius grows by half.</summary>
        public static bool TornadoFlood { get { return Both(PotionType.Teal, PotionType.Blue); } }
    }

    /// <summary>A place that is on fire or warm. Burning map objects and lit braziers register here.</summary>
    public class FireSource
    {
        public Vector3 position;
        public float radius;        // extent of the flames themselves
        public bool harmful;        // true for disaster fire (burns the player), false for braziers (warmth only)
    }

    public static class FireSources
    {
        public static readonly List<FireSource> Active = new List<FireSource>(128);

        public static void Add(FireSource s) { if (s != null && !Active.Contains(s)) Active.Add(s); }
        public static void Remove(FireSource s) { if (s != null) Active.Remove(s); }

        /// <summary>Any fire (harmful or not) whose flames are within extra metres of p (flat distance, 6 m vertical tolerance).</summary>
        public static bool AnyWithin(Vector3 p, float extra, bool harmfulOnly = false)
        {
            for (int i = 0; i < Active.Count; i++)
            {
                FireSource s = Active[i];
                if (harmfulOnly && !s.harmful) continue;
                float dx = s.position.x - p.x, dz = s.position.z - p.z, dy = s.position.y - p.y;
                float reach = s.radius + extra;
                if (dx * dx + dz * dz <= reach * reach && dy > -8f && dy < 6f) return true;
            }
            return false;
        }

        public static int HarmfulCount
        {
            get { int n = 0; for (int i = 0; i < Active.Count; i++) if (Active[i].harmful) n++; return n; }
        }
    }

    /// <summary>
    /// Who owns the mouse. Screens that need the cursor (pause, end screen, shop, settings) call Push when they open
    /// and Pop when they close. The player locks the cursor only while ModalOpen is false and a run is active.
    /// </summary>
    public static class UiState
    {
        static int modals;
        public static bool ModalOpen { get { return modals > 0; } }
        public static void Push() { modals++; Apply(); }
        public static void Pop() { if (modals > 0) modals--; Apply(); }
        public static void Clear() { modals = 0; }

        static void Apply()
        {
            if (modals > 0)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }
    }
}
