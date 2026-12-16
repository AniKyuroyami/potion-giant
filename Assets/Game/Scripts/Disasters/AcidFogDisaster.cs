using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Green potion. A heavy gas that starts at the impact point, spreads over the whole island in 8 s and then
    /// rises as one flat surface to 6.2 m (RegionMap.AcidTop) over 25 s, holds, and sinks away in the last 4 s.
    /// This class only writes Hazards.Acid*; the player takes the damage itself while its camera is below the surface.
    /// On 5 m ground the fog ends up knee-deep and survivable, in the swamp, the tunnels and the forest dips it is
    /// over your head: get onto a lookout tower or the cliffs.
    /// Visuals: two translucent toon-banded discs drifting over each other at the fog level, toon puffs billowing
    /// on the surface around the player and a bubbling vent at the impact point.
    /// </summary>
    public class AcidFogDisaster : Disaster
    {
        public const float SpreadTime = 8f;         // radius 10 m -> island-wide
        public const float StartRadius = 10f;
        public const float FullRadius = 400f;
        public const float RiseTime = 25f;          // start level -> AcidTop
        public const float SinkTime = 4f;           // dissipates at the end
        public const float SinkTo = -1.5f;          // below the swamp floor
        public const float BaseDps = 12f;
        public const float AcidWaterDps = 6f;       // acid + flood combo: the water itself burns

        public override PotionType Type { get { return PotionType.Green; } }
        public override float Duration { get { return 35f; } }

        [Header("Fog surface (unit discs: scaled to Hazards.AcidRadius, placed at Hazards.AcidLevel)")]
        public Transform surface;
        public Transform layerA;
        public Transform layerB;
        public Renderer layerARenderer;
        public Renderer layerBRenderer;
        [Range(0f, 1f)] public float surfaceAlpha = 0.58f;
        [Tooltip("World size of one tile of the fog texture, per layer.")] public float tileMetresA = 38f;
        public float tileMetresB = 23f;

        [Header("Toon puffs")]
        [Tooltip("Billows on the fog surface; follows the player.")] public ParticleSystem surfacePuffs;
        [Tooltip("Bubbling vent at the impact point.")] public ParticleSystem originBubbles;
        [Tooltip("One burst of gas when the bottle smashes.")] public ParticleSystem originBurst;
        public float puffRate = 24f;
        public float bubbleRate = 16f;
        public int burstCount = 26;

        float startLevel, groundAtImpact, visible;
        float puffRateNow = -1f, bubbleRateNow = -1f;
        float loopVolume = -1f, loopTimer;
        bool waterTainted;
        bool modulesReady;
        ParticleSystem.EmissionModule puffEmission, bubbleEmission;
        MaterialPropertyBlock block;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");

        // ------------------------------------------------ lifecycle ------------------------------------------------

        protected override void Awake()
        {
            base.Awake();
            CacheModules();
            // Idle state (the scene is saved like this already; no audio calls from Awake).
            if (surface != null && surface.gameObject.activeSelf) surface.gameObject.SetActive(false);
            if (surfacePuffs != null) SetRate(ref puffEmission, ref puffRateNow, 0f);
            if (originBubbles != null) SetRate(ref bubbleEmission, ref bubbleRateNow, 0f);
            loopVolume = 0f;
        }

        void CacheModules()
        {
            if (modulesReady) return;
            modulesReady = true;
            if (surfacePuffs != null) puffEmission = surfacePuffs.emission;
            if (originBubbles != null) bubbleEmission = originBubbles.emission;
        }

        protected override void OnBegin()
        {
            CacheModules();
            Vector3 o = Impact;
            groundAtImpact = RegionMap.GroundHeight(o.x, o.z);
            // The fog pours down to the lowest ground first and rises from there, wherever the bottle broke. Starting at
            // the impact's height would put the swamp under it within seconds, before anyone there could climb.
            startLevel = Mathf.Min(groundAtImpact + 0.1f, RegionMap.SeaLevel + 0.3f);

            Hazards.AcidOrigin = o;
            Hazards.AcidRadius = StartRadius;
            Hazards.AcidLevel = startLevel;
            Hazards.AcidDps = BaseDps * Intensity;

            visible = 0f;
            loopVolume = -1f;
            loopTimer = 0f;
            if (surface != null) surface.gameObject.SetActive(true);

            Vector3 vent = new Vector3(o.x, Mathf.Max(groundAtImpact, Hazards.WaterLevel) + 0.3f, o.z);
            if (originBurst != null)
            {
                originBurst.transform.position = vent;
                var ep = new ParticleSystem.EmitParams();
                ep.position = vent;
                ep.applyShapeToPosition = true;
                originBurst.Emit(ep, burstCount);
            }
            if (originBubbles != null) originBubbles.transform.position = vent;
            G.Audio.PlayAt(Sfx.Steam, vent, 0.9f);

            UpdateVisuals(0f, startLevel, 1f);
        }

        protected override void OnTick(float dt)
        {
            float t = Elapsed;
            float k = Mathf.Clamp01(t / SpreadTime);
            Hazards.AcidRadius = Mathf.Lerp(StartRadius, FullRadius, k * k);      // eases in: the front is readable near the impact

            float sinkStart = Duration - SinkTime;
            float level, strength = 1f;
            if (t < RiseTime)
                level = Mathf.Lerp(startLevel, RegionMap.AcidTop, t / RiseTime);
            else if (t < sinkStart)
                level = RegionMap.AcidTop;
            else
            {
                float s = Mathf.Clamp01((t - sinkStart) / SinkTime);
                level = Mathf.Lerp(RegionMap.AcidTop, SinkTo, s * s);
                strength = 1f - s;
            }
            Hazards.AcidLevel = level;
            Hazards.AcidDps = BaseDps * Intensity;

            TaintWater();
            UpdateVisuals(dt, level, strength);
            UpdateLoop(dt, level, strength);
        }

        protected override void OnEnd()
        {
            ClearHazards();
            StopVisuals(false);
        }

        protected override void OnRunReset()
        {
            ClearHazards();
            StopVisuals(true);
        }

        void ClearHazards()
        {
            Hazards.AcidLevel = float.NegativeInfinity;
            Hazards.AcidRadius = 0f;
            Hazards.AcidDps = 0f;
            if (waterTainted)
            {
                Hazards.WaterContactDps = 0f;
                waterTainted = false;
            }
        }

        /// <summary>
        /// Acid + flood combo: the water itself does 6 HP/s on contact. Written here only if the flood has not
        /// already done so, and taken back when the combo ends.
        /// </summary>
        void TaintWater()
        {
            if (ComboRules.AcidFlood)
            {
                if (Hazards.WaterContactDps <= 0f)
                {
                    Hazards.WaterContactDps = AcidWaterDps * Intensity;
                    waterTainted = true;
                }
            }
            else if (waterTainted)
            {
                Hazards.WaterContactDps = 0f;
                waterTainted = false;
            }
        }

        // ------------------------------------------------ visuals ------------------------------------------------

        void UpdateVisuals(float dt, float level, float strength)
        {
            Vector3 o = Hazards.AcidOrigin;
            float r = Hazards.AcidRadius;

            // Flood water above the fog hides it: fade the surface out instead of fighting the water plane.
            bool submerged = Hazards.WaterLevel > level + 0.05f;
            float target = submerged ? 0f : Mathf.Clamp01(Elapsed / 1.2f) * strength;
            visible = dt > 0f ? Mathf.MoveTowards(visible, target, dt * 2f) : 0f;

            if (surface != null)
            {
                surface.position = new Vector3(o.x, level, o.z);
                float spin = Elapsed;
                float rb = r * 0.94f;
                if (layerA != null)
                {
                    layerA.localScale = new Vector3(r, 1f, r);
                    layerA.localRotation = Quaternion.Euler(0f, spin * 1.3f, 0f);
                }
                if (layerB != null)
                {
                    layerB.localScale = new Vector3(rb, 1f, rb);
                    layerB.localRotation = Quaternion.Euler(0f, -spin * 0.9f, 0f);
                }
                SetLayer(layerARenderer, r, tileMetresA, spin * 0.021f, spin * 0.013f, surfaceAlpha * visible);
                SetLayer(layerBRenderer, rb, tileMetresB, -spin * 0.017f, spin * 0.026f, surfaceAlpha * 0.8f * visible);
            }

            // Billows on the surface around the player (only where he could see them).
            Vector3 eye = G.Player.EyePosition;
            float dx = eye.x - o.x, dz = eye.z - o.z;
            bool inside = dx * dx + dz * dz <= r * r;
            if (surfacePuffs != null)
            {
                float rate = 0f;
                if (inside && !submerged && strength > 0.2f && Mathf.Abs(eye.y - level) < 22f)
                    rate = puffRate * Mathf.Clamp01(Elapsed / 2f);
                surfacePuffs.transform.position = new Vector3(eye.x, level - 0.45f, eye.z);
                SetRate(ref puffEmission, ref puffRateNow, rate);
            }

            // The vent keeps bubbling at the impact point and rides up with the fog.
            if (originBubbles != null)
            {
                float y = Mathf.Max(groundAtImpact, level);
                y = Mathf.Max(y, Hazards.WaterLevel);
                originBubbles.transform.position = new Vector3(o.x, y + 0.2f, o.z);
                SetRate(ref bubbleEmission, ref bubbleRateNow, strength > 0.3f ? bubbleRate : 0f);
            }
        }

        /// <summary>Keeps the fog texture at a fixed world size while the disc grows, and drifts it.</summary>
        void SetLayer(Renderer rend, float radius, float tileMetres, float scrollU, float scrollV, float alpha)
        {
            if (rend == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            float tiles = Mathf.Max(0.01f, 2f * radius / Mathf.Max(1f, tileMetres));
            float centre = 0.5f - 0.5f * tiles;                 // keeps the pattern anchored on the impact point
            block.SetVector(BaseMapStId, new Vector4(tiles, tiles, centre + scrollU, centre + scrollV));
            block.SetColor(BaseColorId, new Color(1f, 1f, 1f, alpha));
            rend.SetPropertyBlock(block);
        }

        static void SetRate(ref ParticleSystem.EmissionModule module, ref float current, float rate)
        {
            if (rate == current) return;
            if (rate > 0f && Mathf.Abs(rate - current) < 0.5f) return;
            current = rate;
            module.rateOverTime = rate;
        }

        void StopVisuals(bool clear)
        {
            CacheModules();
            if (surface != null && surface.gameObject.activeSelf) surface.gameObject.SetActive(false);
            visible = 0f;
            if (surfacePuffs != null)
            {
                SetRate(ref puffEmission, ref puffRateNow, 0f);
                if (clear) surfacePuffs.Clear(true);
            }
            if (originBubbles != null)
            {
                SetRate(ref bubbleEmission, ref bubbleRateNow, 0f);
                if (clear) originBubbles.Clear(true);
            }
            if (clear && originBurst != null) originBurst.Clear(true);
            SetLoop(0f);
        }

        // ------------------------------------------------ sound ------------------------------------------------

        /// <summary>The hiss gets louder the deeper the player stands in the fog. Updated ten times a second.</summary>
        void UpdateLoop(float dt, float level, float strength)
        {
            loopTimer -= dt;
            if (loopTimer > 0f) return;
            loopTimer = 0.1f;

            float vol = 0.12f;      // a distant hiss while the gas is out
            Vector3 feet = G.Player.Position;
            Vector3 o = Hazards.AcidOrigin;
            float dx = feet.x - o.x, dz = feet.z - o.z;
            float r = Hazards.AcidRadius;
            if (dx * dx + dz * dz <= r * r)
            {
                float depth = level - feet.y;
                if (depth > 0f) vol = Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(depth / 1.7f));
            }
            SetLoop(vol * strength);
        }

        void SetLoop(float volume)
        {
            if (volume == loopVolume) return;
            if (volume > 0f && Mathf.Abs(volume - loopVolume) < 0.02f) return;
            loopVolume = volume;
            G.Audio.SetLoop(LoopSfx.Acid, volume);
        }
    }
}
