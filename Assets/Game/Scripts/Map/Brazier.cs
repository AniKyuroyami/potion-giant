using UnityEngine;

namespace PotionGiant
{
    /// <summary>The always-lit fire bowl in the middle of a stone circle: warmth in a blizzard, harmless otherwise.</summary>
    public class Brazier : MonoBehaviour
    {
        public Transform flamePoint;
        public float warmRadius = 1.5f;

        readonly FireSource source = new FireSource();

        void OnEnable()
        {
            source.position = flamePoint != null ? flamePoint.position : transform.position + Vector3.up;
            source.radius = warmRadius;
            source.harmful = false;
            FireSources.Add(source);
        }

        void OnDisable() { FireSources.Remove(source); }
    }
}
