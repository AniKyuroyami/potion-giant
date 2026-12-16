using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Knockback hook for anything that throws the player around (tornado, explosions, meteors, boulders).
    /// The player controller implements it next to IPlayer, so other systems do:
    /// <code>(G.Player as IKnockback)?.AddImpulse(velocity);</code>
    /// The null player does not implement it, so the call is a safe no-op when there is no player.
    /// </summary>
    public interface IKnockback
    {
        /// <summary>
        /// Adds a velocity change in m/s, world space. The horizontal part decays with friction (quickly on the ground,
        /// slowly in the air and on ice). An upward part lifts the player off the ground once it beats gravity, so it is
        /// safe to call this once for a blast or every frame for a pull (pass acceleration * Time.deltaTime).
        /// </summary>
        void AddImpulse(Vector3 v);
    }
}
