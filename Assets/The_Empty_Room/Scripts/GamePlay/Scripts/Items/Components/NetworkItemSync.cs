using Unity.Netcode;
using UnityEngine;

namespace TER.Items.Network
{
    /// <summary>
    /// Lifecycle state of a networked world item.
    /// </summary>
    public enum NetworkItemLifecycle : byte
    {
        FloorPickup = 0,
        ThrownProjectile = 1,
        Impacted = 2
    }

    /// <summary>
    /// Compact replicated transform and lifecycle state for world items.
    /// Avoids requiring an extra NetworkTransform on every item prefab while keeping
    /// server-authoritative physics smooth on clients.
    /// </summary>
    public struct NetworkItemPoseState : INetworkSerializable, System.IEquatable<NetworkItemPoseState>
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public byte LifecycleByte;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref Rotation);
            serializer.SerializeValue(ref LifecycleByte);
        }

        public bool Equals(NetworkItemPoseState other)
        {
            return (Position - other.Position).sqrMagnitude < 0.0001f
                && Quaternion.Angle(Rotation, other.Rotation) < 0.5f
                && LifecycleByte == other.LifecycleByte;
        }
    }

    /// <summary>
    /// Universal drop-in Netcode component for any synchronizable world item prefab.
    /// Handles server-authoritative transform/physics sync, pickup/projectile state toggling,
    /// 3D held-template registration, and unified impact VFX/SFX RPC broadcasts.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public class NetworkItemSync : NetworkBehaviour
    {
        [Header("Network Sync Settings")]
        [Tooltip("Sync rate in seconds while the item is moving on the Server.")]
        [SerializeField, Min(0.02f)] private float activeSyncInterval = 0.05f;
        [Tooltip("Client interpolation speed towards authoritative Server pose.")]
        [SerializeField, Min(1f)] private float clientLerpSpeed = 18f;
        [Tooltip("Distance above which clients snap immediately instead of lerping.")]
        [SerializeField, Min(0.5f)] private float snapDistanceThreshold = 4f;

        [Header("Generic Impact Feedback (Optional)")]
        [SerializeField] private GameObject genericImpactVfxPrefab;
        [SerializeField] private AudioClip genericImpactClip;
        [SerializeField, Min(0.1f)] private float vfxDestroyDelay = 3f;

        private readonly NetworkVariable<NetworkItemPoseState> netPose = new NetworkVariable<NetworkItemPoseState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private Rigidbody rb;
        private ItemPickup pickup;
        private Collider[] nonTriggerColliders;
        private float syncTimer;
        private bool hasInitialPose;

        public NetworkItemLifecycle Lifecycle => (NetworkItemLifecycle)netPose.Value.LifecycleByte;

        private void Awake()
        {
            rb = GetComponentInChildren<Rigidbody>(true);
            pickup = GetComponentInChildren<ItemPickup>(true);
            CacheColliders();
        }

        private void CacheColliders()
        {
            Collider[] all = GetComponentsInChildren<Collider>(true);
            int count = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && !all[i].isTrigger) count++;
            }

            nonTriggerColliders = new Collider[count];
            int idx = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && !all[i].isTrigger)
                    nonTriggerColliders[idx++] = all[i];
            }
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                PushServerPose(Lifecycle, force: true);
            }
            else
            {
                // Disable local physics simulation on clients so Server remains the sole authority.
                ApplyClientPhysicsLock();
                netPose.OnValueChanged += HandlePoseChanged;
                if (netPose.Value.Position != Vector3.zero || netPose.Value.LifecycleByte != 0)
                {
                    SnapToState(netPose.Value);
                }
            }

            ApplyLifecycleVisuals(Lifecycle);
            RegisterTemplateForAllHolders();
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer)
            {
                netPose.OnValueChanged -= HandlePoseChanged;
            }
        }

        private void Update()
        {
            if (!IsSpawned) return;

            if (IsServer)
            {
                syncTimer += Time.deltaTime;
                if (syncTimer >= activeSyncInterval)
                {
                    syncTimer = 0f;
                    PushServerPose(Lifecycle, force: false);
                }
            }
            else
            {
                InterpolateClientPose();
            }
        }

        /// <summary>
        /// Server-only: transitions this item into an active thrown projectile and launches physics.
        /// </summary>
        public void SetLifecycleOnServer(NetworkItemLifecycle newLifecycle)
        {
            if (IsSpawned && !IsServer) return;

            ApplyLifecycleVisuals(newLifecycle);
            if (IsSpawned && IsServer)
            {
                PushServerPose(newLifecycle, force: true);
            }
        }

        /// <summary>
        /// Server-only: broadcasts impact VFX/SFX to all clients and executes all IThrowablePayload
        /// client callbacks at the exact authoritative impact point.
        /// </summary>
        public void BroadcastImpactEffects(Vector3 impactPoint, Vector3 impactNormal, bool playGenericFeedback = false)
        {
            if (IsSpawned && IsServer)
            {
                PlayImpactEffectsClientRpc(impactPoint, impactNormal, playGenericFeedback);
            }
            else if (!IsSpawned)
            {
                ExecuteClientImpactEffectsLocal(impactPoint, impactNormal, playGenericFeedback);
            }
        }

        /// <summary>
        /// Server-only: broadcasts 3D drop/bounce sound to all connected players.
        /// </summary>
        public void BroadcastDropSound(string itemId, Vector3 worldPoint)
        {
            if (IsSpawned && IsServer)
            {
                PlayDropSoundClientRpc(itemId ?? string.Empty, worldPoint);
            }
            else if (!IsSpawned)
            {
                PlayDropSoundLocal(itemId, worldPoint);
            }
        }

        /// <summary>
        /// Server-only: broadcasts weapon impact sound to all connected players.
        /// </summary>
        public void BroadcastWeaponImpactSound(string itemId, Vector3 worldPoint)
        {
            if (IsSpawned && IsServer)
            {
                PlayWeaponImpactSoundClientRpc(itemId ?? string.Empty, worldPoint);
            }
            else if (!IsSpawned)
            {
                PlayWeaponImpactSoundLocal(itemId, worldPoint);
            }
        }

        /// <summary>
        /// Server-only: broadcasts fuse beep and indicator blink to all connected players.
        /// </summary>
        public void BroadcastFuseTick(float progress)
        {
            if (IsSpawned && IsServer)
            {
                PlayFuseTickClientRpc(progress);
            }
            else if (!IsSpawned)
            {
                PlayFuseTickLocal(progress);
            }
        }

        /// <summary>
        /// Server-only: despawns this networked item safely (or destroys in offline mode).
        /// </summary>
        public void DespawnOrDestroy()
        {
            if (IsSpawned)
            {
                if (IsServer && NetworkObject != null && NetworkObject.IsSpawned)
                {
                    SetLifecycleOnServer(NetworkItemLifecycle.Impacted);
                    NetworkObject.Despawn(true);
                }
            }
            else
            {
                Destroy(gameObject);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void PlayFuseTickClientRpc(float progress)
        {
            PlayFuseTickLocal(progress);
        }

        private void PlayFuseTickLocal(float progress)
        {
            ExplosionImpactPayload[] explosions = GetComponentsInChildren<ExplosionImpactPayload>(true);
            for (int i = 0; i < explosions.Length; i++)
            {
                explosions[i].PlayFuseTickLocal(progress);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void PlayImpactEffectsClientRpc(Vector3 impactPoint, Vector3 impactNormal, bool playGenericFeedback)
        {
            ExecuteClientImpactEffectsLocal(impactPoint, impactNormal, playGenericFeedback);
        }

        private void ExecuteClientImpactEffectsLocal(Vector3 impactPoint, Vector3 impactNormal, bool playGenericFeedback)
        {
            IThrowablePayload[] payloads = GetComponentsInChildren<IThrowablePayload>(true);
            for (int i = 0; i < payloads.Length; i++)
            {
                payloads[i].OnImpactClient(impactPoint, impactNormal);
            }

            if (playGenericFeedback)
            {
                if (genericImpactVfxPrefab != null)
                {
                    Quaternion rot = impactNormal.sqrMagnitude > 0.001f
                        ? Quaternion.LookRotation(impactNormal)
                        : Quaternion.identity;
                    GameObject vfx = Instantiate(genericImpactVfxPrefab, impactPoint, rot);
                    Destroy(vfx, vfxDestroyDelay);
                }

                if (genericImpactClip != null)
                {
                    if (AudioManager.Instance != null)
                        AudioManager.Instance.PlaySFX_3D(genericImpactClip, impactPoint, 1f, AudioType.SFX);
                    else
                        AudioSource.PlayClipAtPoint(genericImpactClip, impactPoint, 1f);
                }
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void PlayDropSoundClientRpc(Unity.Collections.FixedString32Bytes itemId, Vector3 worldPoint)
        {
            PlayDropSoundLocal(itemId.ToString(), worldPoint);
        }

        private void PlayDropSoundLocal(string itemId, Vector3 worldPoint)
        {
            if (AudioManager.Instance == null) return;

            AudioClip clip = null;
            if (pickup != null && pickup.Item != null)
            {
                clip = pickup.Item.DropItemSound;
            }
            else if (!string.IsNullOrEmpty(itemId))
            {
                ItemDefinition def = FindItemDefinitionById(itemId);
                if (def != null) clip = def.DropItemSound;
            }

            if (clip != null)
            {
                AudioManager.Instance.PlaySFX_3D(clip, worldPoint, 1f, AudioType.SFX);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void PlayWeaponImpactSoundClientRpc(Unity.Collections.FixedString32Bytes itemId, Vector3 worldPoint)
        {
            PlayWeaponImpactSoundLocal(itemId.ToString(), worldPoint);
        }

        private void PlayWeaponImpactSoundLocal(string itemId, Vector3 worldPoint)
        {
            WeaponItemDefinition weapon = pickup != null ? pickup.Item as WeaponItemDefinition : null;
            if (weapon == null && !string.IsNullOrEmpty(itemId))
            {
                weapon = FindItemDefinitionById(itemId) as WeaponItemDefinition;
            }

            if (weapon == null) return;

            if (weapon.impactSound != null && AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySFX_3D(weapon.impactSound, worldPoint, 1f, AudioType.SFX);
            }

            if (weapon.disappearVfxPrefab != null)
            {
                GameObject vfx = Instantiate(weapon.disappearVfxPrefab, worldPoint, Quaternion.identity);
                Destroy(vfx, Mathf.Max(0.1f, weapon.disappearVfxLifetime));
            }
        }

        private void PushServerPose(NetworkItemLifecycle lifecycle, bool force)
        {
            NetworkItemPoseState next = new NetworkItemPoseState
            {
                Position = transform.position,
                Rotation = transform.rotation,
                LifecycleByte = (byte)lifecycle
            };

            if (force || !next.Equals(netPose.Value))
            {
                netPose.Value = next;
            }
        }

        private void HandlePoseChanged(NetworkItemPoseState previous, NetworkItemPoseState current)
        {
            if (!hasInitialPose)
            {
                SnapToState(current);
            }

            if (previous.LifecycleByte != current.LifecycleByte)
            {
                ApplyLifecycleVisuals((NetworkItemLifecycle)current.LifecycleByte);
            }
        }

        private void SnapToState(NetworkItemPoseState state)
        {
            hasInitialPose = true;
            transform.SetPositionAndRotation(state.Position, state.Rotation);
            ApplyLifecycleVisuals((NetworkItemLifecycle)state.LifecycleByte);
        }

        private void InterpolateClientPose()
        {
            NetworkItemPoseState target = netPose.Value;
            if (!hasInitialPose && target.Position == Vector3.zero) return;

            float distSq = (transform.position - target.Position).sqrMagnitude;
            if (distSq > snapDistanceThreshold * snapDistanceThreshold)
            {
                transform.SetPositionAndRotation(target.Position, target.Rotation);
                return;
            }

            float t = Mathf.Clamp01(Time.deltaTime * clientLerpSpeed);
            transform.position = Vector3.Lerp(transform.position, target.Position, t);
            transform.rotation = Quaternion.Slerp(transform.rotation, target.Rotation, t);
        }

        private void ApplyClientPhysicsLock()
        {
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }
        }

        private void ApplyLifecycleVisuals(NetworkItemLifecycle lifecycle)
        {
            if (pickup != null)
            {
                // Disable pickup interaction while an item is an active thrown projectile or impacted.
                pickup.enabled = (lifecycle == NetworkItemLifecycle.FloorPickup);
            }

            if (IsSpawned && !IsServer && nonTriggerColliders != null)
            {
                // On clients, keep solid colliders disabled during flight to prevent pushing local players.
                bool enableSolid = (lifecycle == NetworkItemLifecycle.FloorPickup);
                for (int i = 0; i < nonTriggerColliders.Length; i++)
                {
                    if (nonTriggerColliders[i] != null)
                        nonTriggerColliders[i].enabled = enableSolid;
                }
            }
        }

        private void RegisterTemplateForAllHolders()
        {
            if (pickup == null || pickup.Item == null) return;

            var holders = FindObjectsByType<TER.TDKHOA.Items.HeldItemController>(FindObjectsSortMode.None);
            for (int i = 0; i < holders.Length; i++)
            {
                holders[i]?.RegisterTemplate(pickup);
            }
        }

        private static ItemDefinition FindItemDefinitionById(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return null;

            ItemDefinition[] allDefs = Resources.FindObjectsOfTypeAll<ItemDefinition>();
            for (int i = 0; i < allDefs.Length; i++)
            {
                if (allDefs[i] != null && allDefs[i].Id == itemId)
                    return allDefs[i];
            }
            return null;
        }
    }
}
