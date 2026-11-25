using System.Collections.Generic;
using TER.Combat;
using TER.EnemyAI.Base;
using UnityEngine;

namespace TER.Items.Network
{
    /// <summary>
    /// Plug-and-play single-target damage and stun payload for throwable weapons (bricks, bottles, stun items).
    /// Runs strictly on the Server in multiplayer to eliminate double-damage.
    /// </summary>
    public class DirectDamageImpactPayload : MonoBehaviour, IThrowablePayload
    {
        [Header("Combat Stats")]
        [SerializeField] private float damageAmount = 25f;
        [SerializeField] private float stunDuration = 2f;
        [SerializeField] private bool enemiesOnly = true;
        [SerializeField] private bool destroyOnEnemyHit = true;

        [Header("Audio & Visuals")]
        [SerializeField] private GameObject impactVfxPrefab;
        [SerializeField] private AudioClip impactSound;
        [SerializeField] private float vfxDestroyDelay = 2f;

        private readonly HashSet<HealthComponent> hitTargets = new HashSet<HealthComponent>();
        private AudioClip runtimeImpactSound;

        public void OnLaunched(GameObject projectile, GameObject thrower, ItemDefinition itemDef)
        {
            hitTargets.Clear();
            runtimeImpactSound = impactSound;

            // Optional stat override from WeaponItemDefinition asset.
            if (itemDef is WeaponItemDefinition weaponDef)
            {
                if (weaponDef.damageAmount > 0f) damageAmount = weaponDef.damageAmount;
                if (weaponDef.stunDuration > 0f) stunDuration = weaponDef.stunDuration;
                if (weaponDef.impactSound != null) runtimeImpactSound = weaponDef.impactSound;
            }
        }

        public bool OnImpactServer(
            GameObject projectile,
            Collision collision,
            GameObject thrower,
            Vector3 impactPoint,
            Vector3 impactNormal,
            out bool shouldBroadcastEffects)
        {
            shouldBroadcastEffects = false;
            if (collision == null || collision.collider == null) return false;

            HealthComponent health = collision.collider.GetComponentInParent<HealthComponent>();
            if (health == null || health.IsDead || !hitTargets.Add(health))
                return false;

            EnemyBase enemy = health.GetComponentInParent<EnemyBase>();
            bool isEnemy = enemy != null || health.GetComponentInParent<EnemyDeathReporter>() != null;
            if (enemiesOnly && !isEnemy)
                return false;

            GameObject source = thrower != null ? thrower : projectile;

            if (damageAmount > 0f)
            {
                health.TakeDamage(damageAmount, source);
            }

            if (stunDuration > 0f && enemy != null)
            {
                enemy.ApplyStun(stunDuration);
            }

            shouldBroadcastEffects = true;
            return destroyOnEnemyHit;
        }

        public void OnImpactClient(Vector3 impactPoint, Vector3 impactNormal)
        {
            if (impactVfxPrefab != null)
            {
                Quaternion rot = impactNormal.sqrMagnitude > 0.001f
                    ? Quaternion.LookRotation(impactNormal)
                    : Quaternion.identity;
                GameObject vfx = Instantiate(impactVfxPrefab, impactPoint, rot);
                Destroy(vfx, vfxDestroyDelay);
            }

            AudioClip clip = runtimeImpactSound != null ? runtimeImpactSound : impactSound;
            if (clip != null)
            {
                if (AudioManager.Instance != null)
                    AudioManager.Instance.PlaySFX_3D(clip, impactPoint, 1f, AudioType.SFX);
                else
                    AudioSource.PlayClipAtPoint(clip, impactPoint, 1f);
            }
        }
    }
}

