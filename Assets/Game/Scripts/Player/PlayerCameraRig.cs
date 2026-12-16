using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Everything that moves the view without moving the body: pitch, head bob, landing dip, sprint FOV kick, shake and
    /// the slump to the ground on death. Pitch goes on the head pivot; all effects go on the camera below it, so aiming
    /// and the eye position stay steady.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerCameraRig : MonoBehaviour
    {
        public Transform head;
        public Camera cam;
        public float eyeHeight = 1.65f;
        public float bobHeight = 0.045f;
        public float bobStepsPerMetre = 0.42f;
        public float sprintFovKick = 7f;
        public float slumpHeight = 0.35f;
        public float slumpRoll = 62f;
        public float slumpSeconds = 0.9f;

        struct ShakeSlot { public float amplitude, duration, left; }
        readonly ShakeSlot[] shakes = new ShakeSlot[6];

        float pitch, bobPhase, bobWeight, dip, dipVelocity, fovKick, baseFov = 75f, slump;
        bool dead;

        public float Pitch { get { return pitch; } }
        public void SetBaseFov(float fov)
        {
            baseFov = Mathf.Clamp(fov, 50f, 110f);
            if (cam != null) cam.fieldOfView = baseFov + fovKick;    // visible right away, also while paused
        }

        public void AddPitch(float degrees) { pitch = Mathf.Clamp(pitch - degrees, -88f, 88f); }

        public void ResetView()
        {
            pitch = 0f;
            bobPhase = bobWeight = dip = dipVelocity = fovKick = slump = 0f;
            dead = false;
            for (int i = 0; i < shakes.Length; i++) shakes[i] = default(ShakeSlot);
            Apply(0f, 0f, false, false);
        }

        public void SetDead(bool isDead) { dead = isDead; }

        public void Land(float speed) { dipVelocity -= Mathf.Clamp(speed, 0f, 20f) * 0.16f; }

        /// <summary>Adds a decaying shake. Several overlap; when all slots are busy the weakest one is replaced.</summary>
        public void Shake(float amplitude, float duration)
        {
            if (!(amplitude > 0f) || !(duration > 0f)) return;
            int slot = 0;
            float weakest = float.MaxValue;
            for (int i = 0; i < shakes.Length; i++)
            {
                float strength = shakes[i].left > 0f ? shakes[i].amplitude * (shakes[i].left / shakes[i].duration) : 0f;
                if (strength < weakest) { weakest = strength; slot = i; }
            }
            if (weakest > amplitude) return;
            shakes[slot].amplitude = Mathf.Min(amplitude, 6f);
            shakes[slot].duration = duration;
            shakes[slot].left = duration;
        }

        public void Apply(float dt, float groundSpeed, bool grounded, bool sprinting)
        {
            if (head == null || cam == null) return;

            // Bob.
            bool walking = grounded && groundSpeed > 0.6f && !dead;
            bobWeight = Mathf.MoveTowards(bobWeight, walking ? Mathf.Clamp01(groundSpeed / 6f) : 0f, dt * 6f);
            if (walking) bobPhase += groundSpeed * bobStepsPerMetre * dt * Mathf.PI * 2f * 0.5f;
            if (bobPhase > 1000f) bobPhase -= 318f * Mathf.PI;
            float bobY = -Mathf.Abs(Mathf.Sin(bobPhase)) * bobHeight * bobWeight;
            float bobX = Mathf.Cos(bobPhase) * bobHeight * 0.5f * bobWeight;

            // Landing dip: a small critically damped spring.
            float k = 140f, c = 2f * Mathf.Sqrt(k);
            float sdt = Mathf.Min(dt, 0.033f);
            dipVelocity += (-k * dip - c * dipVelocity) * sdt;
            dip = Mathf.Clamp(dip + dipVelocity * sdt, -0.35f, 0.1f);

            // Shake: strongest first frame, quadratic fall-off, smooth noise.
            float amp = 0f;
            for (int i = 0; i < shakes.Length; i++)
            {
                if (shakes[i].left <= 0f) continue;
                float f = shakes[i].left / shakes[i].duration;
                amp += shakes[i].amplitude * f * f;
                shakes[i].left -= dt;
            }
            amp = Mathf.Min(amp, 6f);
            float t = Time.time * 17f;
            float sx = 0f, sy = 0f, sz = 0f;
            if (amp > 0.001f)
            {
                sx = (Mathf.PerlinNoise(t, 1.3f) - 0.5f) * 2f * amp;
                sy = (Mathf.PerlinNoise(7.7f, t) - 0.5f) * 2f * amp;
                sz = (Mathf.PerlinNoise(t, 31.1f) - 0.5f) * 1.4f * amp;
            }

            // Death slump.
            slump = Mathf.MoveTowards(slump, dead ? 1f : 0f, dt / Mathf.Max(0.05f, slumpSeconds) * (dead ? 1f : 100f));
            float s = slump * slump * (3f - 2f * slump);

            head.localPosition = new Vector3(0f, Mathf.Lerp(eyeHeight, slumpHeight, s), 0f);
            head.localRotation = Quaternion.Euler(Mathf.Lerp(pitch, 0f, s * 0.7f), 0f, 0f);
            cam.transform.localPosition = new Vector3(bobX + sy * 0.015f, bobY + dip + sx * 0.015f, 0f);
            cam.transform.localRotation = Quaternion.Euler(sx, sy, sz + slumpRoll * s);

            fovKick = Mathf.MoveTowards(fovKick, sprinting ? sprintFovKick : 0f, dt * 34f);
            float fov = baseFov + fovKick;
            if (Mathf.Abs(cam.fieldOfView - fov) > 0.01f) cam.fieldOfView = fov;
        }
    }
}
