using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace TER.Items.Network
{
    /// <summary>
    /// Plug-and-play explosion payload component.
    /// Attach to any throwable prefab (Normal Bomb, Large Bomb, Super Bomb, Grenade, etc.)
    /// to deal server-authoritative AoE damage and synchronized explosion VFX/SFX.
    /// </summary>
    public class ExplosionImpactPayload : MonoBehaviour, IThrowablePayload
    {
        [Header("Explosion Stats")]
        [SerializeField] private float explosionDamage = 60f;
        [SerializeField] private float explosionRadius = 5f;
        [SerializeField] private float explosionForce = 500f;
        [SerializeField] private LayerMask damageableLayers = ~0;

        [Header("Detonation Mode")]
        [Tooltip("0 = explode immediately on first collision. > 0 = start timed fuse when hitting the ground.")]
        [SerializeField, Min(0f)] private float groundFuseDuration = 0f;
        [Tooltip("Explode immediately on direct hit against an enemy or damageable target even if fuse > 0.")]
        [SerializeField] private bool instantDetonateOnEnemyHit = true;

        [Header("Audio & Visuals")]
        [SerializeField] private GameObject explosionVfxPrefab;
        [SerializeField] private AudioClip explosionClip;
        [SerializeField] private float vfxDestroyDelay = 2.5f;
        [SerializeField] private Light indicatorLight;
        [SerializeField] private AudioClip fuseBeepClip;
        [SerializeField] private float startBeepInterval = 0.5f;
        [SerializeField] private float minBeepInterval = 0.07f;

        private GameObject cachedThrower;
        private bool hasTriggeredFuse;
        private bool hasDetonated;
        private AudioSource audioSource;

        public bool IsFuseActive => hasTriggeredFuse && !hasDetonated;

        private void Awake()
        {
            audioSource = GetComponent<AudioSource>();
            if (indicatorLight != null)
                indicatorLight.enabled = false;
        }

        public void OnLaunched(GameObject projectile, GameObject thrower, ItemDefinition itemDef)
        {
            cachedThrower = thrower;
            hasTriggeredFuse = false;
            hasDetonated = false;

            // Optional stat override when thrown using a BombItemDefinition asset.
            if (itemDef is BombItemDefinition bombDef)
            {
                if (bombDef.explosionDamage > 0f) explosionDamage = bombDef.explosionDamage;
                if (bombDef.explosionRadius > 0f) explosionRadius = bombDef.explosionRadius;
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
            if (hasDetonated) return false;

            if (thrower != null) cachedThrower = thrower;

            bool hitDamageable = collision != null
                && collision.collider != null
                && (collision.collider.GetComponentInParent<TER.EnemyAI.Base.EnemyBase>() != null
                    || collision.collider.GetComponentInParent<HealthComponent>() != null);

            if (groundFuseDuration <= 0f || (instantDetonateOnEnemyHit && hitDamageable))
            {
                ExecuteExplosionServer(projectile, impactPoint);
                shouldBroadcastEffects = true;
                return true;
            }

            if (!hasTriggeredFuse)
            {
                hasTriggeredFuse = true;
                StartCoroutine(FuseRoutineServer(projectile));
            }

            return false;
        }

        public void OnImpactClient(Vector3 impactPoint, Vector3 impactNormal)
        {
            if (explosionVfxPrefab != null)
            {
                GameObject vfx = Instantiate(explosionVfxPrefab, impactPoint, Quaternion.identity);
                Destroy(vfx, vfxDestroyDelay);
            }

            if (explosionClip != null)
            {
                if (AudioManager.Instance != null)
                    AudioManager.Instance.PlaySFX_3D(explosionClip, impactPoint, 1f, AudioType.SFX);
                else
                    AudioSource.PlayClipAtPoint(explosionClip, impactPoint, 1f);
            }

            TER.PlayerSystems.CameraShakeController.Instance?.PlayExplosionShake(impactPoint, explosionRadius, explosionDamage);
        }

        private IEnumerator FuseRoutineServer(GameObject projectile)
        {
            float elapsed = 0f;
            float nextBeep = 0f;

            while (elapsed < groundFuseDuration && !hasDetonated)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / groundFuseDuration);

                if (elapsed >= nextBeep)
                {
                    NetworkItemSync itemSync = projectile != null ? projectile.GetComponent<NetworkItemSync>() : null;
                    if (itemSync != null)
                        itemSync.BroadcastFuseTick(progress);
                    else
                        PlayFuseTickLocal(progress);

                    nextBeep = elapsed + Mathf.Lerp(startBeepInterval, minBeepInterval, progress * progress);
                }

                yield return null;
            }

            if (!hasDetonated && projectile != null)
            {
                Vector3 pos = projectile.transform.position;
                ExecuteExplosionServer(projectile, pos);

                NetworkItemSync itemSync = projectile.GetComponent<NetworkItemSync>();
                if (itemSync != null)
                {
                    itemSync.BroadcastImpactEffects(pos, Vector3.up, false);
                    itemSync.DespawnOrDestroy();
                }
                else
                {
                    OnImpactClient(pos, Vector3.up);
                    Destroy(projectile);
                }
            }
        }

        /// <summary>
        /// Plays synchronized fuse beep SFX and blinks the indicator light on local and remote machines.
        /// </summary>
        public void PlayFuseTickLocal(float progress)
        {
            if (fuseBeepClip != null && audioSource != null)
            {
                audioSource.pitch = Mathf.Lerp(1f, 1.6f, progress);
                audioSource.PlayOneShot(fuseBeepClip);
            }

            if (indicatorLight != null)
            {
                StartCoroutine(BlinkLightBriefly());
            }
        }

        private IEnumerator BlinkLightBriefly()
        {
            indicatorLight.enabled = true;
            yield return new WaitForSeconds(0.05f);
            if (indicatorLight != null)
                indicatorLight.enabled = false;
        }

        private void ExecuteExplosionServer(GameObject projectile, Vector3 center)
        {
            if (hasDetonated) return;
            hasDetonated = true;

            Collider[] hits = Physics.OverlapSphere(center, explosionRadius, damageableLayers);
            HashSet<HealthComponent> damagedHealth = new HashSet<HealthComponent>();
            GameObject source = cachedThrower != null ? cachedThrower : projectile;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit == null) continue;

                HealthComponent hc = hit.GetComponentInParent<HealthComponent>();
                if (hc != null)
                {
                    if (!hc.IsDead && damagedHealth.Add(hc))
                    {
                        hc.TakeDamage(explosionDamage, source);
                    }
                }
                else
                {
                    IDamageable damageable = hit.GetComponentInParent<IDamageable>();
                    damageable?.TakeDamage(explosionDamage, source);
                }

                if (hit.TryGetComponent<Rigidbody>(out Rigidbody targetRb) && !targetRb.isKinematic)
                {
                    targetRb.AddExplosionForce(explosionForce, center, explosionRadius, 1f, ForceMode.Impulse);
                }
            }

            // Include remote networked players whose solid CharacterController is disabled on Server.
            ThrowableBomb.ApplyExplosionDamageToActivePlayers(
                center,
                explosionRadius,
                explosionDamage,
                damageableLayers,
                source,
                damagedHealth);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.25f, 0.1f, 0.3f);
            Gizmos.DrawSphere(transform.position, explosionRadius);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, explosionRadius);
        }
    }
}
