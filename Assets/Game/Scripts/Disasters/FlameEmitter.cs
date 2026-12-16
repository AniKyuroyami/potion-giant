using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// One pooled fire effect: toon flame puffs, toon smoke and embers. The FireDisaster owns a fixed pool of these
    /// (pre-created in the scene by DisastersAPart, inactive) and attaches them nearest-first to whatever is burning.
    /// Particles simulate in world space, so an emitter can be moved to a new fire while its old puffs fade out.
    /// </summary>
    public class FlameEmitter : MonoBehaviour
    {
        public ParticleSystem flames;
        public ParticleSystem smoke;
        public ParticleSystem embers;
        [Tooltip("Seconds the object stays active after release so its last puffs can fade out.")]
        public float lingerSeconds = 3.4f;

        /// <summary>The burnable this emitter is burning on (null for the ground fire patch or when free).</summary>
        public Burnable Target { get; private set; }
        /// <summary>True from Attach until Release.</summary>
        public bool Emitting { get; private set; }
        /// <summary>Released, still showing its last puffs.</summary>
        public bool Lingering { get { return !Emitting && linger > 0f; } }

        bool inited;
        float flameRate = 14f, smokeRate = 2.6f, emberRate = 3f;
        float flameMin = 1.3f, flameMax = 2.3f, smokeMin = 1.8f, smokeMax = 3f;
        float linger;

        void Init()
        {
            if (inited) return;
            inited = true;
            if (flames != null)
            {
                flameRate = flames.emission.rateOverTime.constant;
                ParticleSystem.MinMaxCurve s = flames.main.startSize;
                flameMax = s.constantMax;
                flameMin = s.constantMin > 0.01f ? s.constantMin : flameMax * 0.6f;
            }
            if (smoke != null)
            {
                smokeRate = smoke.emission.rateOverTime.constant;
                ParticleSystem.MinMaxCurve s = smoke.main.startSize;
                smokeMax = s.constantMax;
                smokeMin = s.constantMin > 0.01f ? s.constantMin : smokeMax * 0.6f;
            }
            if (embers != null) emberRate = embers.emission.rateOverTime.constant;
        }

        /// <summary>
        /// Starts burning inside an oriented box: centre and rotation in world space, size in metres.
        /// Emission and puff size scale with the box so a boardwalk and a sapling both look right.
        /// </summary>
        public void Attach(Burnable target, Vector3 centre, Quaternion rotation, Vector3 size)
        {
            Init();
            if (Target != null && Target != target) Target.HasEmitter = false;
            Target = target;
            if (target != null) target.HasEmitter = true;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            transform.SetPositionAndRotation(centre, rotation);

            float area = Mathf.Max(1f, size.x * size.z);
            float minDim = Mathf.Min(size.x, size.z);
            float rateK = Mathf.Clamp(area / 22f, 0.75f, 2.3f);
            float sizeK = Mathf.Clamp(0.55f + minDim * 0.14f, 0.7f, 1.6f);

            Configure(flames, size, Vector3.zero, flameRate * rateK, flameMin * sizeK, flameMax * sizeK);
            Configure(smoke, new Vector3(size.x * 0.8f, Mathf.Max(0.3f, size.y * 0.4f), size.z * 0.8f),
                new Vector3(0f, size.y * 0.4f, 0f), smokeRate * Mathf.Sqrt(rateK), smokeMin * sizeK, smokeMax * sizeK);
            Configure(embers, size, Vector3.zero, emberRate * rateK, -1f, -1f);

            Emitting = true;
            linger = 0f;
            if (flames != null) { flames.Play(false); flames.Emit(5); }   // a first puff right away: ignition should pop
            if (smoke != null) smoke.Play(false);
            if (embers != null) embers.Play(false);
        }

        /// <summary>Stops emitting; the puffs already alive fade out, then the object deactivates itself (see Tick).</summary>
        public void Release()
        {
            if (Target != null) Target.HasEmitter = false;
            Target = null;
            if (!Emitting) return;
            Emitting = false;
            linger = lingerSeconds;
            if (flames != null) flames.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            if (smoke != null) smoke.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            if (embers != null) embers.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>Called by the FireDisaster every frame while Lingering.</summary>
        public void Tick(float dt)
        {
            if (Emitting || linger <= 0f) return;
            linger -= dt;
            if (linger <= 0f) gameObject.SetActive(false);
        }

        /// <summary>Removes everything at once (run reset).</summary>
        public void Kill()
        {
            if (Target != null) Target.HasEmitter = false;
            Target = null;
            Emitting = false;
            linger = 0f;
            if (flames != null) flames.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (smoke != null) smoke.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (embers != null) embers.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        static void Configure(ParticleSystem ps, Vector3 boxSize, Vector3 boxOffset, float rate, float sizeMin, float sizeMax)
        {
            if (ps == null) return;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.scale = boxSize;
            shape.position = boxOffset;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = rate;
            if (sizeMax > 0f)
            {
                ParticleSystem.MainModule main = ps.main;
                main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            }
        }
    }
}
