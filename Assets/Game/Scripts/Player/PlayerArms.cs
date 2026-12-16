using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// The player's own forearms in front of the camera, animated in code: they swing with the steps, pump while
    /// sprinting, spread in the air, huddle together in the cold and pull back from walls so they never poke through.
    /// Each arm is a pivot at the elbow with the model pointing along +Z.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerArms : MonoBehaviour
    {
        public Transform left, right;
        public PlayerCameraRig rig;

        [Header("Resting place of the right elbow (the left one is mirrored), camera space")]
        public Vector3 walkElbow = new Vector3(0.27f, -0.43f, 0.06f);
        public Vector3 walkAngles = new Vector3(-9f, -11f, 0f);
        public Vector3 sprintElbow = new Vector3(0.29f, -0.37f, 0.02f);
        public Vector3 sprintAngles = new Vector3(-30f, -20f, 0f);
        public Vector3 airElbow = new Vector3(0.36f, -0.34f, 0.08f);
        public Vector3 airAngles = new Vector3(-24f, 6f, -12f);
        public Vector3 coldElbow = new Vector3(0.20f, -0.40f, 0.10f);
        public Vector3 coldAngles = new Vector3(-24f, -34f, 10f);

        float sprint01, air01, cold01, hide01 = 1f, wall01, wallTimer, lastYaw;
        Vector2 sway;

        /// <summary>Called by the PlayerController after the camera rig has moved. speed is the own ground speed in m/s.</summary>
        public void Apply(float dt, IPlayer player, float speed, bool sprinting, bool crouching)
        {
            if (left == null || right == null || rig == null || rig.cam == null) return;
            bool show = player.IsAlive && G.Flow.Phase != RunPhase.Idle;
            hide01 = Mathf.MoveTowards(hide01, show ? 0f : 1f, dt * 3f);
            bool visible = hide01 < 0.99f;
            if (left.gameObject.activeSelf != visible)
            {
                left.gameObject.SetActive(visible);
                right.gameObject.SetActive(visible);
            }
            if (!visible) return;

            sprint01 = Mathf.MoveTowards(sprint01, sprinting ? 1f : 0f, dt * 5f);
            air01 = Mathf.MoveTowards(air01, player.IsGrounded ? 0f : 1f, dt * (player.IsGrounded ? 7f : 4f));
            cold01 = Mathf.MoveTowards(cold01, player.Cold01 > 0.35f ? 1f : 0f, dt * 2f);

            // Too close to a wall: pull the hands back before they go through it. A few checks a second are enough.
            wallTimer -= dt;
            Transform eye = rig.cam.transform;
            float wallTarget = wall01;
            if (wallTimer <= 0f)
            {
                wallTimer = 0.05f;
                RaycastHit hit;
                wallTarget = Physics.SphereCast(eye.position, 0.18f, eye.forward, out hit, 0.75f, Layers.SolidMask, QueryTriggerInteraction.Ignore)
                    ? 1f - Mathf.Clamp01(hit.distance / 0.75f) : 0f;
            }
            wall01 = Mathf.MoveTowards(wall01, wallTarget, dt * 9f);

            // The hands lag a little behind the view.
            float turn = dt > 0f ? Mathf.DeltaAngle(lastYaw, player.YawDeg) / dt : 0f;
            lastYaw = player.YawDeg;
            float climb = Mathf.Clamp(player.Velocity.y, -8f, 8f);
            Vector2 wanted = new Vector2(Mathf.Clamp(-turn * 0.00016f, -0.045f, 0.045f), -climb * 0.004f);
            sway = Vector2.Lerp(sway, wanted, 1f - Mathf.Exp(-9f * dt));

            float stride = Mathf.Clamp01(speed / 4f);
            float swing = Mathf.Sin(rig.StepPhase) * stride;
            float breath = Mathf.Sin(Time.time * 1.7f) * 0.005f;
            float amount = Mathf.Lerp(crouching ? 0.6f : 1f, 2.3f, sprint01) * (1f - 0.7f * air01);
            float shiver = cold01 > 0f ? (Mathf.PerlinNoise(Time.time * 19f, 0.5f) - 0.5f) * 0.02f * cold01 : 0f;

            Vector3 elbow = Vector3.Lerp(walkElbow, sprintElbow, sprint01);
            Vector3 angles = Vector3.Lerp(walkAngles, sprintAngles, sprint01);
            elbow = Vector3.Lerp(elbow, coldElbow, cold01 * (1f - sprint01));
            angles = Vector3.Lerp(angles, coldAngles, cold01 * (1f - sprint01));
            elbow = Vector3.Lerp(elbow, airElbow, Smooth(air01));
            angles = Vector3.Lerp(angles, airAngles, Smooth(air01));
            elbow.y += breath + shiver + sway.y - 0.45f * Smooth(hide01) - 0.10f * wall01;
            elbow.z -= 0.34f * wall01;

            Place(right, elbow, angles, swing, amount, 1f);
            Place(left, elbow, angles, -swing, amount, -1f);
        }

        void Place(Transform arm, Vector3 elbow, Vector3 angles, float swing, float amount, float side)
        {
            var p = new Vector3(elbow.x * side + sway.x, elbow.y + Mathf.Abs(swing) * 0.012f * amount, elbow.z + swing * 0.055f * amount);
            arm.localPosition = p;
            arm.localRotation = Quaternion.Euler(angles.x - swing * 10f * amount, (angles.y - Mathf.Max(0f, swing) * 5f * amount) * side, angles.z * side);
        }

        static float Smooth(float t) { return t * t * (3f - 2f * t); }
    }
}
