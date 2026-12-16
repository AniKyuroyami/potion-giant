using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Reads the world around the player a few times a second (roof overhead, water, fog, fire, cold) and turns the
    /// shared Hazards values into the breath and cold meters and into damage over time. Passive: the PlayerController
    /// ticks it. Nothing here allocates.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerStatus : MonoBehaviour
    {
        [Tooltip("Seconds between status checks.")] public float checkInterval = 0.125f;
        [Tooltip("Seconds between damage-over-time hits.")] public float damageInterval = 0.25f;
        [Tooltip("A roof this many metres above the head counts as shelter.")] public float shelterHeight = 6f;
        [Tooltip("Seconds of air with the head under water.")] public float breathSeconds = 3f;
        public float breathRefillSeconds = 1.5f;
        public float drownDps = 20f;
        [Tooltip("Seconds in the open for the cold meter to fill in a blizzard.")] public float coldFillSeconds = 6f;
        public float coldEmptySeconds = 2f;
        public float warmRange = 5f;

        public Region Region { get; private set; }
        public bool Sheltered { get; private set; }
        public float WaterDepth { get; private set; }
        public bool HeadUnderwater { get; private set; }
        public float Breath01 { get; private set; } = 1f;
        public float Cold01 { get; private set; }
        public bool InAcidFog { get; private set; }
        public bool NearFire { get; private set; }

        float checkTimer, damageTimer;
        Collider lastRoof;
        bool lastRoofOpen;

        public void ResetMeters()
        {
            Breath01 = 1f;
            Cold01 = 0f;
            WaterDepth = 0f;
            HeadUnderwater = false;
            InAcidFog = false;
            NearFire = false;
            Sheltered = false;
            checkTimer = 0f;
            damageTimer = damageInterval;
        }

        /// <summary>Re-reads everything right now (after a teleport or reset).</summary>
        public void Refresh(Vector3 feet, Vector3 eye, bool onIce)
        {
            checkTimer = checkInterval;
            Region = RegionMap.RegionAt(feet);
            Sheltered = UnderRoof(eye);

            // Still water under ice cannot drown anyone; a flood in motion stays liquid even in a blizzard.
            bool solidIce = Hazards.WaterFrozen && !Hazards.FloodActive;
            WaterDepth = onIce || solidIce ? 0f : Hazards.WaterDepthAt(feet);
            HeadUnderwater = !onIce && !solidIce && eye.y < Hazards.WaterLevel;
            InAcidFog = Hazards.AcidAt(eye);
            NearFire = FireSources.AnyWithin(feet, warmRange);
        }

        /// <summary>A roof overhead. The underside of a lookout tower's ramps and deck is open to the weather and does not count.</summary>
        bool UnderRoof(Vector3 eye)
        {
            RaycastHit hit;
            if (!Physics.Raycast(eye, Vector3.up, out hit, shelterHeight, Layers.RoofMask, QueryTriggerInteraction.Ignore)) return false;
            if (!ReferenceEquals(hit.collider, lastRoof))
            {
                lastRoof = hit.collider;
                var map = lastRoof.GetComponentInParent<MapObject>();
                lastRoofOpen = map != null && map.kind == MapObjectKind.LookoutTower;
            }
            return !lastRoofOpen;
        }

        /// <summary>Advances the meters and deals damage over time through the given player.</summary>
        public void Tick(float dt, IPlayer player, Vector3 feet, Vector3 eye, bool onIce)
        {
            checkTimer -= dt;
            if (checkTimer <= 0f) Refresh(feet, eye, onIce);

            // Breath.
            Breath01 = HeadUnderwater
                ? Mathf.Max(0f, Breath01 - dt / Mathf.Max(0.1f, breathSeconds))
                : Mathf.Min(1f, Breath01 + dt / Mathf.Max(0.1f, breathRefillSeconds));

            // Cold.
            bool freezing = Hazards.BlizzardActive && !Sheltered && !NearFire;
            if (freezing)
            {
                float fill = G.Weather.Mods.coldFillMul / Mathf.Max(0.1f, coldFillSeconds);
                if (G.Progress.HasPerk(PerkId.WarmCoat)) fill *= 0.5f;
                Cold01 = Mathf.Min(1f, Cold01 + fill * dt);
            }
            else if (Cold01 > 0f) Cold01 = Mathf.Max(0f, Cold01 - dt / Mathf.Max(0.1f, coldEmptySeconds));

            // Damage over time, in a few small hits per second.
            damageTimer -= dt;
            if (damageTimer > 0f) return;
            float step = damageInterval;
            damageTimer += damageInterval;
            if (damageTimer < 0f) damageTimer = 0f;

            if (HeadUnderwater && Breath01 <= 0f) player.Damage(new DamageInfo(drownDps * step, DamageKind.Drowning));
            if (Hazards.WaterContactDps > 0f && WaterDepth > 0.05f) player.Damage(new DamageInfo(Hazards.WaterContactDps * step, DamageKind.AcidWater));
            if (InAcidFog && Hazards.AcidDps > 0f) player.Damage(new DamageInfo(Hazards.AcidDps * step, DamageKind.Acid));
            if (freezing && Cold01 >= 1f && Hazards.ColdDps > 0f) player.Damage(new DamageInfo(Hazards.ColdDps * step, DamageKind.Cold));
        }
    }
}
