using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// One pooled meteor: the ground telegraph, the glowing rock with its toon-puff trail, and the impact flash and
    /// shockwave. It has no Update of its own; MeteorDisaster drives every unit from one loop. The children are made
    /// and wired by DisastersDPart and sit (inactive) under Systems/Disasters/MeteorDisaster/Meteors.
    /// </summary>
    public class MeteorUnit : MonoBehaviour
    {
        public const int Idle = 0;
        public const int Falling = 1;   // telegraph on the ground, rock in the air
        public const int Blast = 2;     // flash + shockwave, trail fading

        [Header("Ground telegraph")]
        public Transform telegraph;
        public Transform outerRing;
        public Renderer outerRingRenderer;
        public Transform innerRing;
        public Renderer innerRingRenderer;
        public Transform wall;
        public Renderer wallRenderer;

        [Header("Rock")]
        public Transform rock;
        public Renderer rockRenderer;
        public ParticleSystem trail;

        [Header("Impact")]
        public Transform flash;
        public Renderer flashRenderer;
        public Transform shockwave;
        public Renderer shockwaveRenderer;

        // ---- runtime state, owned by MeteorDisaster ----
        [System.NonSerialized] public int phase;
        [System.NonSerialized] public float timer;
        [System.NonSerialized] public float intensity;
        [System.NonSerialized] public Vector3 start;         // where the rock comes from
        [System.NonSerialized] public Vector3 impactPoint;   // where the rock lands (roof, deck, ground or water surface)
        [System.NonSerialized] public Vector3 markPoint;     // where the telegraph is drawn (ground under a house)
        [System.NonSerialized] public Vector3 markNormal;
        [System.NonSerialized] public Vector3 spinAxis;
        [System.NonSerialized] public float spinSpeed;
        [System.NonSerialized] public bool houseWarned;      // the house's collapse ring is already showing
        [System.NonSerialized] public int houseIndex;        // index into the disaster's house list, -1 = none
        [System.NonSerialized] public bool onWater;
        [System.NonSerialized] public bool leaveScorch;

        /// <summary>True when the scene part wired every child (checked once in MeteorDisaster.Awake).</summary>
        public bool IsWired
        {
            get
            {
                return telegraph != null && outerRing != null && outerRingRenderer != null && innerRing != null
                       && innerRingRenderer != null && wall != null && wallRenderer != null && rock != null
                       && rockRenderer != null && trail != null && flash != null && flashRenderer != null
                       && shockwave != null && shockwaveRenderer != null;
            }
        }
    }
}
