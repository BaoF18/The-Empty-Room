using UnityEngine;

namespace TER.Items.Network
{
    /// <summary>
    /// Contract for plug-and-play impact behaviors attached to throwable item prefabs.
    /// Implement this interface on any MonoBehaviour to add new throwable effects
    /// (explosion, direct damage, hazard spill, flashbang, etc.) via Inspector only.
    /// </summary>
    public interface IThrowablePayload
    {
        /// <summary>
        /// Called on the authoritative instance (Server in multiplayer, local in singleplayer)
        /// right after the projectile is launched. Use this to apply optional ItemDefinition
        /// stat overrides or initialize runtime state.
        /// </summary>
        void OnLaunched(GameObject projectile, GameObject thrower, ItemDefinition itemDef);

        /// <summary>
        /// Called ONLY on the Server (or local in singleplayer) when the thrown item collides.
        /// Return true if this payload consumed the projectile and requests immediate despawn.
        /// </summary>
        /// <param name="projectile">The thrown projectile root GameObject.</param>
        /// <param name="collision">Physics collision data.</param>
        /// <param name="thrower">Player GameObject that threw the item (may be null).</param>
        /// <param name="impactPoint">Primary contact point in world space.</param>
        /// <param name="impactNormal">Primary contact normal in world space.</param>
        /// <param name="shouldBroadcastEffects">Set true if clients should play this payload's VFX/SFX.</param>
        /// <returns>True to despawn/destroy the projectile after all payloads finish.</returns>
        bool OnImpactServer(
            GameObject projectile,
            Collision collision,
            GameObject thrower,
            Vector3 impactPoint,
            Vector3 impactNormal,
            out bool shouldBroadcastEffects);

        /// <summary>
        /// Called on ALL machines (Host + Clients, or local in singleplayer) when an impact effect
        /// is triggered so VFX and 3D SFX stay synchronized without duplicating gameplay damage.
        /// </summary>
        void OnImpactClient(Vector3 impactPoint, Vector3 impactNormal);
    }
}

