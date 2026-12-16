using UnityEngine;

namespace PotionGiant
{
    /// <summary>Main menu camera: a slow orbit around the island, always looking at the giant's chest. Unscaled time.</summary>
    public class MenuOrbitCamera : MonoBehaviour
    {
        public Vector3 lookAt = new Vector3(0f, 28f, 0f);
        public float radius = 230f;
        public float height = 95f;
        public float degreesPerSecond = 2.5f;
        [Tooltip("0 = straight in front of the giant (+Z), clockwise seen from above.")] public float startAngleDeg = 25f;
        public float bobAmplitude = 4f;
        public float bobPeriod = 18f;

        float angle;
        float clock;

        void OnEnable() { Snap(); }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            angle = Mathf.Repeat(angle + degreesPerSecond * dt, 360f);
            clock += dt;
            Place();
        }

        /// <summary>Puts the camera at the start of its orbit (also used by the scene builder to pose it in the saved scene).</summary>
        public void Snap()
        {
            angle = startAngleDeg;
            clock = 0f;
            Place();
        }

        void Place()
        {
            float a = angle * Mathf.Deg2Rad;
            float bob = bobPeriod > 0.01f ? Mathf.Sin(clock * (2f * Mathf.PI / bobPeriod)) * bobAmplitude : 0f;
            Vector3 p = new Vector3(lookAt.x + Mathf.Sin(a) * radius, height + bob, lookAt.z + Mathf.Cos(a) * radius);
            transform.SetPositionAndRotation(p, Quaternion.LookRotation(lookAt - p, Vector3.up));
        }
    }
}
