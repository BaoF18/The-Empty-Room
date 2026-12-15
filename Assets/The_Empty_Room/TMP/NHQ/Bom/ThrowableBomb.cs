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

        // Shared non-allocating overlap buffer to avoid per-explosion GC allocations on Server.
        private static readonly Collider[] OverlapBuffer = new Collider[64];

        private bool IsNetworkSessionActive =>
            NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        private bool HasServerAuthority =>
            !IsNetworkSessionActive || (IsSpawned ? IsServer : NetworkManager.Singleton.IsServer);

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
        /// If <paramref name="cookedRemainingFuse"/> is greater than 0 (pre-armed via Right-Click),
        /// the countdown begins immediately in mid-air with the remaining time; otherwise it starts on impact.
        /// </summary>
        public void ThrowWithVelocity(Vector3 velocity, float ignoreSeconds = 0.2f, float cookedRemainingFuse = -1f)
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

            if (cookedRemainingFuse > 0f && HasServerAuthority)
            {
                StartCookedCountdown(cookedRemainingFuse);
            }
        }

        /// <summary>
        /// Immediately starts the fuse countdown with a pre-cooked remaining duration (carried over from Right-Click).
        /// </summary>
        public void StartCookedCountdown(float remainingSeconds)
        {
            if (hasExploded || hasTouchedGround)
                return;

            float safeDuration = Mathf.Max(0.05f, remainingSeconds);
            hasTouchedGround = true;

            if (IsSpawned && IsServer)
                StartCountdownClientRpc(safeDuration);

            StartCoroutine(CountdownRoutine(safeDuration));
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

            // Strict server-authority guard: Clients never evaluate bomb collisions or damage.
            if (!HasServerAuthority)
                return;

            if (hasExploded || collision == null || collision.collider == null) return;

            // Ignore collisions with the thrower's own colliders (allow hitting other players).
            if (throwerObject != null && collision.transform.IsChildOf(throwerObject.transform))
                return;

            // Instant detonation on direct hit against an enemy or living damageable target.
            // Avoid CompareTag("Enemy") because "Enemy" is not defined in TagManager.asset and throws UnityException.
            bool hitEnemy = collision.collider.GetComponentInParent<TER.EnemyAI.Base.EnemyBase>() != null;
            HealthComponent directHealth = collision.collider.GetComponentInParent<HealthComponent>();
            if (hitEnemy || (directHealth != null && !directHealth.IsDead))
            {
                Explode();
                return;
            }

            if (hasTouchedGround) return;
            hasTouchedGround = true;

            if (IsSpawned && IsServer)
                StartCountdownClientRpc(countdownTime);

            StartCoroutine(CountdownRoutine(countdownTime));
        }

        [ClientRpc]
        private void StartCountdownClientRpc(float duration)
        {
            if (IsServer || hasTouchedGround) return;
            hasTouchedGround = true;
            StartCoroutine(CountdownRoutine(duration));
        }

        private IEnumerator CountdownRoutine(float duration)
        {
            float safeDuration = Mathf.Max(0.05f, duration);
            float referenceTotal = Mathf.Max(countdownTime, safeDuration);
            float baseElapsedOffset = Mathf.Max(0f, referenceTotal - safeDuration);
            float elapsed = 0f;
            float nextBeepTime = 0f;

            while (elapsed < safeDuration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01((baseElapsedOffset + elapsed) / referenceTotal);

                if (elapsed >= nextBeepTime)
                {
                    PlayBeepAndBlink(progress);
                    float currentInterval = Mathf.Lerp(startBeepInterval, minBeepInterval, progress * progress);
                    nextBeepTime = elapsed + currentInterval;
                }

                yield return null;
            }

            if (HasServerAuthority)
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
            if (!HasServerAuthority) return;
            hasExploded = true;

            // Stop active fuse/blink routines so indicator lights or beeps cannot fire after detonation.
            StopAllCoroutines();

            Vector3 bombPos = transform.position;
            GameObject damageSource = throwerObject != null ? throwerObject : gameObject;

            // 1. Server-only spherical AoE damage & physics impulse FIRST (isolated from VFX/SFX).
            int hitCount = Physics.OverlapSphereNonAlloc(
                bombPos,
                damageRadius,
                OverlapBuffer,
                damageableLayers,
                QueryTriggerInteraction.Collide);

            var damagedHealth = new HashSet<HealthComponent>();
            var damagedInterfaces = new HashSet<IDamageable>();
            var pushedBodies = new HashSet<Rigidbody>();

            for (int i = 0; i < hitCount; i++)
            {
                Collider hit = OverlapBuffer[i];
                OverlapBuffer[i] = null;
                if (hit == null || hit.transform.IsChildOf(transform))
                    continue;

                HealthComponent hc = hit.GetComponentInParent<HealthComponent>();
                if (hc != null)
                {
                    if (!hc.IsDead && damagedHealth.Add(hc))
                    {
                        hc.TakeDamage(explosionDamage, damageSource);
                    }
                }
                else
                {
                    IDamageable dmgTarget = hit.GetComponentInParent<IDamageable>();
                    if (dmgTarget != null && damagedInterfaces.Add(dmgTarget))
                    {
                        dmgTarget.TakeDamage(explosionDamage, damageSource);
                    }
                }

                Rigidbody targetRb = hit.attachedRigidbody;
                if (targetRb != null && !targetRb.isKinematic && targetRb != rb && pushedBodies.Add(targetRb))
                {
                    targetRb.AddExplosionForce(explosionForce, bombPos, damageRadius, 1.0f, ForceMode.Impulse);
                }
            }

            // Include remote networked players whose solid CharacterController is disabled on Server.
            ApplyExplosionDamageToActivePlayers(
                bombPos,
                damageRadius,
                explosionDamage,
                damageableLayers,
                damageSource,
                damagedHealth);

            // 2. Broadcast explosion VFX/SFX to all clients, then hide immediately and defer Despawn
            // so the ClientRpc flushes cleanly before network object teardown.
            if (IsSpawned && IsServer)
            {
                SpawnExplosionEffectsClientRpc(bombPos);
                HideBombVisualsLocal();
                StartCoroutine(DespawnAfterRpcFlushRoutine());
            }
            else
            {
                SpawnExplosionEffectsLocal(bombPos);
                Destroy(gameObject);
            }
        }

        /// <summary>
        /// Server-authoritative blast damage pass over active networked players using exact body-capsule
        /// distance. Necessary because remote player proxies disable their CharacterController in gameplay
        /// (PlayerVisibilityController) and therefore cannot be detected by Physics.OverlapSphere alone.
        /// </summary>
        public static void ApplyExplosionDamageToActivePlayers(
            Vector3 explosionCenter,
            float radius,
            float damage,
            LayerMask layerMask,
            GameObject damageSource,
            HashSet<HealthComponent> alreadyDamaged)
        {
            if (radius <= 0f || damage <= 0f)
                return;

            var players = TER.Player.Visibility.PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                if (player == null || player.isInLobby || !player.gameObject.activeInHierarchy)
                    continue;

                if ((layerMask.value & (1 << player.gameObject.layer)) == 0)
                    continue;

                HealthComponent hc = player.GetComponent<HealthComponent>();
                if (hc == null || hc.IsDead)
                    continue;

                if (alreadyDamaged != null && alreadyDamaged.Contains(hc))
                    continue;

                if (IsPlayerWithinBlastRadius(player.transform, explosionCenter, radius))
                {
                    alreadyDamaged?.Add(hc);
                    hc.TakeDamage(damage, damageSource);
                }
            }
        }

        private static bool IsPlayerWithinBlastRadius(Transform playerTransform, Vector3 explosionCenter, float blastRadius)
        {
            Vector3 centerOffset = new Vector3(0f, 0.9f, 0f);
            float height = 1.8f;
            float bodyRadius = 0.35f;

            CharacterController cc = playerTransform.GetComponent<CharacterController>();
            if (cc != null)
            {
                centerOffset = cc.center;
                height = Mathf.Max(cc.height, cc.radius * 2f);
                bodyRadius = Mathf.Max(cc.radius, 0.25f);
            }

            Vector3 worldCenter = playerTransform.TransformPoint(centerOffset);
            float halfSegment = Mathf.Max(0f, height * 0.5f - bodyRadius);
            Vector3 p0 = worldCenter - Vector3.up * halfSegment;
            Vector3 p1 = worldCenter + Vector3.up * halfSegment;

            Vector3 seg = p1 - p0;
            float segLenSq = seg.sqrMagnitude;
            Vector3 closestPoint = segLenSq > 0.0001f
                ? p0 + seg * Mathf.Clamp01(Vector3.Dot(explosionCenter - p0, seg) / segLenSq)
                : worldCenter;

            float effectiveRadius = blastRadius + bodyRadius;
            return (explosionCenter - closestPoint).sqrMagnitude <= effectiveRadius * effectiveRadius;
        }

        private void HideBombVisualsLocal()
        {
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.detectCollisions = false;
            }

            Collider[] cols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null)
                    cols[i].enabled = false;
            }

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                    renderers[i].enabled = false;
            }

            if (indicatorLight != null)
                indicatorLight.enabled = false;
        }

        private IEnumerator DespawnAfterRpcFlushRoutine()
        {
            yield return new WaitForSeconds(0.15f);

            NetworkObject netObj = GetComponent<NetworkObject>();
            if (IsSpawned && IsServer && netObj != null && netObj.IsSpawned)
                netObj.Despawn(true);
            else if (this != null && gameObject != null)
                Destroy(gameObject);
        }

        [ClientRpc]
        private void SpawnExplosionEffectsClientRpc(Vector3 bombPos)
        {
            HideBombVisualsLocal();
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

            TER.PlayerSystems.CameraShakeController.Instance?.PlayExplosionShake(bombPos, damageRadius, explosionDamage);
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
