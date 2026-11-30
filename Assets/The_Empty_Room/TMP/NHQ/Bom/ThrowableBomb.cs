using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace TER.Items
{
    [RequireComponent(typeof(Rigidbody), typeof(Collider), typeof(AudioSource))]
    public class ThrowableBomb : NetworkBehaviour
    {
        [Header("1. Thông số Nổ & Sát thương")]
        [Tooltip("Thời gian đếm ngược tính từ lúc chạm đất (giây)")]
        [SerializeField] private float countdownTime = 3.0f;
        [Tooltip("Bán kính vùng gây sát thương (mét)")]
        [SerializeField] private float damageRadius = 5.0f;
        [Tooltip("Lượng sát thương gây ra (Normal: 60, Large: 95, Super: 125)")]
        [SerializeField] private float explosionDamage = 60f;
        [Tooltip("Lực đẩy vật lý khi nổ")]
        [SerializeField] private float explosionForce = 500f;
        [Tooltip("Các Layer sẽ nhận sát thương (Enemy, Player, Destructible...)")]
        [SerializeField] private LayerMask damageableLayers = ~0;

        [Header("2. Cấu hình Ném Vật lý")]
        [SerializeField] private float throwForce = 12f;
        [SerializeField] private float upwardForce = 3f;
        [SerializeField] private float rollTorque = 10f;

        [Header("3. Hiệu ứng Hình ảnh (VFX & Đèn báo)")]
        [SerializeField] private GameObject explosionVfxPrefab;
        [SerializeField] private Light indicatorLight;
        [SerializeField] private float vfxDestroyDelay = 2.0f;

        [Header("4. Âm thanh (SFX)")]
        [SerializeField] private AudioClip beepClip;
        [SerializeField] private AudioClip explosionClip;
        [Tooltip("Khoảng nghỉ giữa 2 tiếng bíp lúc mới chạm đất")]
        [SerializeField] private float startBeepInterval = 0.5f;
        [Tooltip("Khoảng nghỉ giữa 2 tiếng bíp sát lúc nổ")]
        [SerializeField] private float minBeepInterval = 0.07f;

        [Header("5. Trạng thái Kích hoạt")]
        [Tooltip("Khi vừa spawn ra trên sàn (hoặc rớt từ máy Casino), bom ở trạng thái an toàn (false) để người chơi nhặt lên. Chỉ khi ném hoặc bấm E kích hoạt mới chuyển sang true")]
        [SerializeField] private bool isArmed = false;
        public bool IsArmed => isArmed;
        public float ExplosionDamage => explosionDamage;
        public float DamageRadius => damageRadius;
        public AudioClip BeepClip => beepClip;
        public AudioClip ExplosionClip => explosionClip;
        public GameObject ExplosionVFXPrefab => explosionVfxPrefab;

        private Rigidbody rb;
        private AudioSource audioSource;
        private bool hasTouchedGround = false;
        private bool hasExploded = false;
        private GameObject throwerObject;

        private void Awake()
        {
            rb = GetComponent<Rigidbody>();
            audioSource = GetComponent<AudioSource>();

            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            audioSource.spatialBlend = 1.0f;

            if (indicatorLight != null)
                indicatorLight.enabled = false;

            // Mặc định an toàn cho tới khi được người chơi nhặt lên và bấm E kích hoạt ném
            isArmed = false;
        }

        public void SetThrower(GameObject thrower)
        {
            throwerObject = thrower;
        }

        public void ConfigureStats(float damage, float radius)
        {
            if (damage > 0f) explosionDamage = damage;
            if (radius > 0f) damageRadius = radius;
        }

        /// <summary>
        /// Kích hoạt bom và vô hiệu hóa ItemPickup để bom trở thành vũ khí đang hoạt động.
        /// </summary>
        public void ArmBomb()
        {
            isArmed = true;

            var pickup = GetComponent<ItemPickup>();
            if (pickup != null)
                pickup.enabled = false;

            if (rb != null)
                rb.isKinematic = false;
        }

        /// <summary>
        /// Launches the bomb using a default forward throw impulse (used by BombItemDefinition.Use).
        /// </summary>
        public void Throw(Vector3 forwardDirection, float ignoreSeconds = 0.2f)
        {
            ArmBomb();
            ApplyThrowPhysics(forwardDirection);
            StartIgnoreThrower(ignoreSeconds);

            if (IsSpawned && IsServer)
            {
                if (GetComponent<TER.Items.Network.NetworkItemSync>() != null)
                    SyncArmedStateClientRpc();
                else
                    SyncThrowPhysicsClientRpc(transform.position, forwardDirection);
            }
        }

        /// <summary>
        /// Launches the bomb with an exact server-authoritative velocity vector calculated by ItemThrowController.
        /// Mirrors ThrownItemImpact physics (ContinuousDynamic, Interpolate, IgnoreThrower).
        /// </summary>
        public void ThrowWithVelocity(Vector3 velocity, float ignoreSeconds = 0.2f)
        {
            ArmBomb();
            ApplyThrowVelocity(velocity);
            StartIgnoreThrower(ignoreSeconds);

            if (IsSpawned && IsServer)
            {
                if (GetComponent<TER.Items.Network.NetworkItemSync>() != null)
                    SyncArmedStateClientRpc();
                else
                    SyncThrowVelocityClientRpc(transform.position, velocity);
            }
        }

        private void StartIgnoreThrower(float ignoreSeconds)
        {
            if (throwerObject != null && ignoreSeconds > 0f && gameObject.activeInHierarchy)
            {
                StartCoroutine(IgnoreThrowerRoutine(throwerObject.transform, ignoreSeconds));
            }
        }

        private IEnumerator IgnoreThrowerRoutine(Transform throwerRoot, float seconds)
        {
            Collider[] bombCols = GetComponentsInChildren<Collider>(true);
            Collider[] playerCols = throwerRoot.GetComponentsInChildren<Collider>(true);
            var ignoredPairs = new List<(Collider a, Collider b)>(bombCols.Length);

            for (int i = 0; i < bombCols.Length; i++)
            {
                Collider bc = bombCols[i];
                if (bc == null || bc.isTrigger) continue;

                for (int j = 0; j < playerCols.Length; j++)
                {
                    Collider pc = playerCols[j];
                    if (pc == null || !pc.enabled || pc.isTrigger) continue;

                    Physics.IgnoreCollision(bc, pc, true);
                    ignoredPairs.Add((bc, pc));
                }
            }

            yield return new WaitForSeconds(seconds);

            for (int i = 0; i < ignoredPairs.Count; i++)
            {
                var pair = ignoredPairs[i];
                if (pair.a != null && pair.b != null)
                    Physics.IgnoreCollision(pair.a, pair.b, false);
            }
        }

        [ClientRpc]
        private void SyncArmedStateClientRpc()
        {
            if (IsServer) return;
            isArmed = true;
            var pickup = GetComponent<ItemPickup>();
            if (pickup != null)
                pickup.enabled = false;
        }

        [ClientRpc]
        private void SyncThrowVelocityClientRpc(Vector3 startPos, Vector3 velocity)
        {
            if (IsServer) return;
            transform.position = startPos;
            ArmBomb();
            ApplyThrowVelocity(velocity);
        }

        [ClientRpc]
        private void SyncThrowPhysicsClientRpc(Vector3 startPos, Vector3 forwardDirection)
        {
            if (IsServer) return;
            transform.position = startPos;
            ArmBomb();
            ApplyThrowPhysics(forwardDirection);
        }

        private void ApplyThrowVelocity(Vector3 velocity)
        {
            if (rb == null) rb = GetComponent<Rigidbody>();
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearVelocity = velocity;
            rb.AddTorque(Random.insideUnitSphere * rollTorque, ForceMode.Impulse);
        }

        [ClientRpc]
        public void SyncDropPhysicsClientRpc(Vector3 startPos, Vector3 impulse, Vector3 torque)
        {
            if (IsServer) return;
            transform.position = startPos;
            if (rb == null) rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.AddForce(impulse, ForceMode.Impulse);
                rb.AddTorque(torque, ForceMode.Impulse);
            }
        }

        private void ApplyThrowPhysics(Vector3 forwardDirection)
        {
            if (rb == null) rb = GetComponent<Rigidbody>();
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            Vector3 forceToAdd = forwardDirection.normalized * throwForce + Vector3.up * upwardForce;
            rb.AddForce(forceToAdd, ForceMode.Impulse);
            rb.AddTorque(Random.insideUnitSphere * rollTorque, ForceMode.Impulse);
        }

        private void OnCollisionEnter(Collision collision)
        {
            // Inactive floor pickup must never arm or explode until thrown.
            if (!isArmed)
                return;

            // Server-authority guard: only the Server evaluates collisions and damage.
            if (IsSpawned && !IsServer)
                return;

            if (hasExploded || collision == null) return;

            if (throwerObject != null && collision.transform.IsChildOf(throwerObject.transform))
                return;

            if (collision.gameObject.CompareTag("Player") || collision.transform.root.CompareTag("Player"))
                return;

            // Instant detonation on direct hit against an enemy or damageable target.
            if (collision.gameObject.CompareTag("Enemy") || collision.gameObject.GetComponentInParent<HealthComponent>() != null)
            {
                Explode();
                return;
            }

            if (hasTouchedGround) return;
            hasTouchedGround = true;

            if (IsSpawned && IsServer)
                StartCountdownClientRpc();

            StartCoroutine(CountdownRoutine());
        }

        [ClientRpc]
        private void StartCountdownClientRpc()
        {
            if (IsServer || hasTouchedGround) return;
            hasTouchedGround = true;
            StartCoroutine(CountdownRoutine());
        }

        private IEnumerator CountdownRoutine()
        {
            float elapsed = 0f;
            float nextBeepTime = 0f;

            while (elapsed < countdownTime)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / countdownTime);

                if (elapsed >= nextBeepTime)
                {
                    PlayBeepAndBlink(progress);
                    float currentInterval = Mathf.Lerp(startBeepInterval, minBeepInterval, progress * progress);
                    nextBeepTime = elapsed + currentInterval;
                }

                yield return null;
            }

            if (!IsSpawned || IsServer)
            {
                Explode();
            }
        }

        private void PlayBeepAndBlink(float progress)
        {
            if (beepClip != null)
            {
                audioSource.pitch = Mathf.Lerp(1.0f, 1.6f, progress);
                audioSource.PlayOneShot(beepClip);
            }

            if (indicatorLight != null)
            {
                StopCoroutine(nameof(BlinkLightOnce));
                StartCoroutine(nameof(BlinkLightOnce));
            }
        }

        private IEnumerator BlinkLightOnce()
        {
            indicatorLight.enabled = true;
            yield return new WaitForSeconds(0.04f);
            indicatorLight.enabled = false;
        }

        private void Explode()
        {
            if (hasExploded) return;
            if (IsSpawned && !IsServer) return;
            hasExploded = true;

            Vector3 bombPos = transform.position;

            if (IsSpawned && IsServer)
            {
                SpawnExplosionEffectsClientRpc(bombPos);
            }
            else
            {
                SpawnExplosionEffectsLocal(bombPos);
            }

            // Server-only spherical AoE damage sweep (deduplicated per HealthComponent to prevent multi-collider double-damage).
            Collider[] hitColliders = Physics.OverlapSphere(bombPos, damageRadius, damageableLayers);
            HashSet<HealthComponent> damagedTargets = new HashSet<HealthComponent>();

            foreach (Collider hit in hitColliders)
            {
                HealthComponent hc = hit.GetComponentInParent<HealthComponent>();
                if (hc != null && !damagedTargets.Contains(hc))
                {
                    damagedTargets.Add(hc);
                    hc.TakeDamage(explosionDamage, throwerObject != null ? throwerObject : gameObject);
                }
                else if (hc == null)
                {
                    IDamageable dmgTarget = hit.GetComponentInParent<IDamageable>();
                    dmgTarget?.TakeDamage(explosionDamage, throwerObject != null ? throwerObject : gameObject);
                }

                if (hit.TryGetComponent<Rigidbody>(out Rigidbody targetRb) && !targetRb.isKinematic)
                {
                    targetRb.AddExplosionForce(explosionForce, bombPos, damageRadius, 1.0f, ForceMode.Impulse);
                }
            }

            if (IsSpawned && IsServer)
            {
                NetworkObject netObj = GetComponent<NetworkObject>();
                if (netObj != null && netObj.IsSpawned)
                    netObj.Despawn(true);
                else
                    Destroy(gameObject);
            }
            else
            {
                Destroy(gameObject);
            }
        }

        [ClientRpc]
        private void SpawnExplosionEffectsClientRpc(Vector3 bombPos)
        {
            SpawnExplosionEffectsLocal(bombPos);
        }

        private void SpawnExplosionEffectsLocal(Vector3 bombPos)
        {
            if (explosionVfxPrefab != null)
            {
                GameObject vfx = Instantiate(explosionVfxPrefab, bombPos, Quaternion.identity);
                Destroy(vfx, vfxDestroyDelay);
            }

            if (explosionClip != null)
            {
                TER.EnemyAI.Base.EnemyBase.PlayClipAtPoint3D(explosionClip, bombPos, 1f, minDistance: 4f, maxDistance: 32f);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.35f);
            Gizmos.DrawSphere(transform.position, damageRadius);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, damageRadius);
        }
    }
}
