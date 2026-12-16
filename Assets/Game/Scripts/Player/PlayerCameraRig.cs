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
        public float crouchEyeHeight = 1.0f;
        public float bobHeight = 0.055f;
        public float strafeRoll = 1.1f;
        public float bobStepsPerMetre = 0.42f;
        public float sprintFovKick = 7f;
        public float slumpHeight = 0.35f;
        public float slumpRoll = 62f;
        public float slumpSeconds = 0.9f;

        struct ShakeSlot { public float amplitude, duration, left; }
        readonly ShakeSlot[] shakes = new ShakeSlot[6];

        float pitch, bobPhase, bobWeight, dip, dipVelocity, fovKick, baseFov = 75f, slump, crouch01, roll;
        bool dead;

        /// <summary>Walk cycle in radians. A foot comes down at every multiple of pi.</summary>
        public float StepPhase { get { return bobPhase; } }
        /// <summary>True in the frame a foot came down.</summary>
        public bool FootDown { get; private set; }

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
            bobPhase = bobWeight = dip = dipVelocity = fovKick = slump = crouch01 = roll = 0f;
            dead = false;
            for (int i = 0; i < shakes.Length; i++) shakes[i] = default(ShakeSlot);
            Apply(0f, 0f, 0f, false, false, false);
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

        /// <summary>strafe: sideways speed relative to the view in m/s, right positive (leans the view a little).</summary>
        public void Apply(float dt, float groundSpeed, float strafe, bool grounded, bool sprinting, bool crouching)
        {
            if (head == null || cam == null) return;

            // Bob.
            bool walking = grounded && groundSpeed > 0.6f && !dead;
            bobWeight = Mathf.MoveTowards(bobWeight, walking ? Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(1.5f, 7f, groundSpeed)) : 0f, dt * 5f);
            FootDown = false;
            if (walking)
            {
                // Longer strides when running: the step rate grows slower than the speed.
                float stepsPerMetre = bobStepsPerMetre * Mathf.Lerp(1.12f, 0.92f, Mathf.InverseLerp(2f, 7f, groundSpeed));
                int before = (int)(bobPhase / Mathf.PI);
                bobPhase += groundSpeed * stepsPerMetre * dt * Mathf.PI;
                FootDown = (int)(bobPhase / Mathf.PI) != before;
            }
            if (bobPhase > 1000f) bobPhase -= 318f * Mathf.PI;
            // Highest while one leg carries the body, with a small jolt as the next foot comes down.
            float wave = Mathf.Sin(bobPhase);
            float bobY = (Mathf.Abs(wave) - 0.7f) * bobHeight * bobWeight;
            float bobX = wave * bobHeight * 0.55f * bobWeight;
            roll = Mathf.Lerp(roll, dead ? 0f : -Mathf.Clamp(strafe / 4f, -1f, 1f) * strafeRoll, 1f - Mathf.Exp(-8f * dt));
            crouch01 = Mathf.MoveTowards(crouch01, crouching ? 1f : 0f, dt * 5.5f);
            float standing = Mathf.Lerp(eyeHeight, crouchEyeHeight, crouch01 * crouch01 * (3f - 2f * crouch01));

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

            head.localPosition = new Vector3(0f, Mathf.Lerp(standing, slumpHeight, s), 0f);
            head.localRotation = Quaternion.Euler(Mathf.Lerp(pitch, 0f, s * 0.7f), 0f, 0f);
            cam.transform.localPosition = new Vector3(bobX + sy * 0.015f, bobY + dip + sx * 0.015f, 0f);
            cam.transform.localRotation = Quaternion.Euler(sx, sy, sz + slumpRoll * s + (roll - wave * 0.3f * bobWeight) * (1f - s));

            fovKick = Mathf.MoveTowards(fovKick, sprinting ? sprintFovKick : 0f, dt * 34f);
            float fov = baseFov + fovKick;
            if (Mathf.Abs(cam.fieldOfView - fov) > 0.01f) cam.fieldOfView = fov;
        }
    }
}
