using UnityEngine;

namespace PotionGiant
{
    /// <summary>What a hit did to the player.</summary>
    public enum DamageOutcome { Ignored, Hurt, Revived, Died }

    /// <summary>
    /// The player's hit points and the rules around them: perk reductions, Second Wind, the invulnerability window
    /// after a revive and regeneration in calm phases. Passive: the PlayerController drives it and raises the events.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerHealth : MonoBehaviour
    {
        public float maxHealth = 100f;
        [Tooltip("HP per second, only while the run is in a calm phase.")] public float calmRegenPerSecond = 5f;
        [Tooltip("Second Wind perk: health after the one revive per run.")] public float secondWindHealth = 30f;
        [Tooltip("Seconds without damage after a Second Wind revive.")] public float secondWindInvulnerableSeconds = 2f;
        [Tooltip("Gas Mask perk: acid fog and acid water damage is multiplied by this.")] public float gasMaskDamageMul = 0.5f;

        float health;
        bool alive;
        bool ready;
        float invulnerableTimer;

        public float Health { get { return health; } }
        public bool IsAlive { get { return alive; } }
        public bool Invulnerable { get { return invulnerableTimer > 0f; } }
        public bool SecondWindUsed { get; private set; }
        /// <summary>The hit that killed the player (valid while dead).</summary>
        public DamageInfo LastDeath { get; private set; }

        /// <summary>Called once by the controller in Awake. Safe to call again.</summary>
        public void Init()
        {
            if (ready) return;
            ready = true;
            ResetFull();
        }

        /// <summary>New run: full health, alive, Second Wind available again.</summary>
        public void ResetFull()
        {
            ready = true;
            health = maxHealth;
            alive = true;
            SecondWindUsed = false;
            invulnerableTimer = 0f;
        }

        /// <summary>
        /// Applies a hit. Perks may change info.amount (the caller raises PlayerDamaged with the final value).
        /// Ignored when dead, invulnerable, immune, or when the amount is not a positive number.
        /// </summary>
        public DamageOutcome Apply(ref DamageInfo info)
        {
            if (!alive || invulnerableTimer > 0f) return DamageOutcome.Ignored;
            if (!(info.amount > 0f)) return DamageOutcome.Ignored;   // also rejects NaN

            IProgression perks = G.Progress;
            if (info.kind == DamageKind.ElectrifiedWater && perks.HasPerk(PerkId.RubberBoots)) return DamageOutcome.Ignored;
            if ((info.kind == DamageKind.Acid || info.kind == DamageKind.AcidWater) && perks.HasPerk(PerkId.GasMask))
                info.amount *= gasMaskDamageMul;

            health -= info.amount;
            if (health > 0f) return DamageOutcome.Hurt;

            if (!SecondWindUsed && perks.HasPerk(PerkId.SecondWind))
            {
                SecondWindUsed = true;
                health = Mathf.Min(secondWindHealth, maxHealth);
                invulnerableTimer = secondWindInvulnerableSeconds;
                return DamageOutcome.Revived;
            }

            health = 0f;
            alive = false;
            LastDeath = info;
            return DamageOutcome.Died;
        }

        /// <summary>Unconditional death (pit, void). False if already dead. Fills in info.amount when it is not set.</summary>
        public bool Kill(ref DamageInfo info)
        {
            if (!alive) return false;
            if (!(info.amount > 0f)) info.amount = health;
            health = 0f;
            alive = false;
            invulnerableTimer = 0f;
            LastDeath = info;
            return true;
        }

        public void Heal(float amount)
        {
            if (!alive || !(amount > 0f)) return;
            health = Mathf.Min(maxHealth, health + amount);
        }

        public void Tick(float dt, bool calmPhase)
        {
            if (invulnerableTimer > 0f) invulnerableTimer -= dt;
            if (alive && calmPhase && health < maxHealth) health = Mathf.Min(maxHealth, health + calmRegenPerSecond * dt);
        }
    }
}
