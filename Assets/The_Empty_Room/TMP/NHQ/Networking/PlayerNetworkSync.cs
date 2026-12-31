using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using TER.Combat;
using TER.Player.Core;
using TER.Player.Input;
using TER.Player.Survival;
using TER.Player.Visibility;
using TER.TDKHOA.Items;
using TER.Flashlight;
using TER.Items;
using TER.Items.Network;

namespace TER.Player.Networking
{
    public class PlayerNetworkSync : NetworkBehaviour
    {
        // --- GÓI DỮ LIỆU CHUYỂN ĐỘNG (ĐÃ NÉN BIT TỐI ƯU BĂNG THÔNG) ---
        public struct MovementSyncData : INetworkSerializable, System.IEquatable<MovementSyncData>
        {
            public Vector3 Position;
            public float Yaw;
            public short PitchCompressed; // Nén góc nhìn lên/xuống thành 2 bytes
            public byte AnimSpeedTier;    // 0 = Idle, 1 = Walk/Crouch, 2 = Run (1 byte)
            public byte StateFlags;       // Bit 0: Grounded, Bit 1: Crouching, Bit 2: Backward (1 byte)

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Position);
                serializer.SerializeValue(ref Yaw);
                serializer.SerializeValue(ref PitchCompressed);
                serializer.SerializeValue(ref AnimSpeedTier);
                serializer.SerializeValue(ref StateFlags);
            }

            public bool Equals(MovementSyncData other)
            {
                return Vector3.SqrMagnitude(Position - other.Position) < 0.0004f &&
                       Mathf.Abs(Mathf.DeltaAngle(Yaw, other.Yaw)) < 0.5f &&
                        Mathf.Abs(PitchCompressed - other.PitchCompressed) < 50 &&
                       AnimSpeedTier == other.AnimSpeedTier &&
                       StateFlags == other.StateFlags;
            }
        }

        // --- GÓI DỮ LIỆU TRANG BỊ (CHỈ GỬI KHI ĐỔI ĐỒ HOẶC BẬT ĐÈN/RADAR) ---
        public struct EquipmentSyncData : INetworkSerializable, System.IEquatable<EquipmentSyncData>
        {
            public FixedString32Bytes HeldItemId;
            public bool FlashlightOn;
            public bool RadarOn;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref HeldItemId);
                serializer.SerializeValue(ref FlashlightOn);
                serializer.SerializeValue(ref RadarOn);
            }

            public bool Equals(EquipmentSyncData other)
            {
                return HeldItemId.Equals(other.HeldItemId) &&
                       FlashlightOn == other.FlashlightOn &&
                       RadarOn == other.RadarOn;
            }
        }

        // Biến mạng do Owner ghi, mọi người đọc
        private readonly NetworkVariable<MovementSyncData> netMovement = new NetworkVariable<MovementSyncData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private readonly NetworkVariable<EquipmentSyncData> netEquipment = new NetworkVariable<EquipmentSyncData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        // Biến mạng đồng bộ Máu người chơi chuẩn AAA (Server Authority, phát về toàn bộ Client)
        private readonly NetworkVariable<float> netPlayerHealth = new NetworkVariable<float>(
            100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // Full inventory & save metadata synced by Owner so the Host can capture all players' items reliably.
        private readonly NetworkVariable<FixedString512Bytes> netInventoryCsv = new NetworkVariable<FixedString512Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private readonly NetworkVariable<int> netSelectedSlot = new NetworkVariable<int>(
            -1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private readonly NetworkVariable<float> netFlashlightCharge = new NetworkVariable<float>(
            100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private readonly NetworkVariable<FixedString64Bytes> netDisplayName = new NetworkVariable<FixedString64Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        /// <summary>
        /// Raised on the server/host whenever any player's replicated display name updates.
        /// </summary>
        public static event System.Action OnAnyPlayerDisplayNameChanged;

        [Header("Cấu hình Tối ưu Mạng")]
        [SerializeField] private float syncInterval = 0.05f; 
        [SerializeField] private float remoteLerpSpeed = 15f;

        private PlayerVisibilityController visibility;
        private PlayerMovementController movement;
        private PlayerInputReader inputReader;
        private Animator animator;
        private Camera playerCam;
        private HeldItemController heldItemController;
        private FlashlightController flashlightController;
        private RadarSystem radarSystem;
        private HealthComponent playerHealth;
        private TER.TDKHOA.Items.Inventory hotbarInventory;
        private readonly System.Text.StringBuilder inventoryCsvBuilder = new System.Text.StringBuilder(160);
        private string lastSyncedInventoryCsv = string.Empty;
        private float nextSaveMetaSyncTime;

        private float syncTimer;
        private bool standUntilLobby;
        private readonly int speedHash = Animator.StringToHash("Speed");
        private readonly int groundedHash = Animator.StringToHash("IsGrounded");
        private readonly int crouchHash = Animator.StringToHash("IsCrouching");
        private readonly int jumpHash = Animator.StringToHash("Jump");
        private readonly int backwardHash = Animator.StringToHash("IsMovingBackward");
        private readonly int downedHash = Animator.StringToHash("IsDowned");

        private void Awake()
        {
            visibility = GetComponent<PlayerVisibilityController>();
            movement = GetComponent<PlayerMovementController>();
            inputReader = GetComponent<PlayerInputReader>();
            animator = GetComponent<Animator>();
            playerCam = GetComponentInChildren<Camera>(true);
            heldItemController = GetComponent<HeldItemController>();
            flashlightController = GetComponent<FlashlightController>();
            radarSystem = GetComponent<RadarSystem>();
            playerHealth = GetComponent<HealthComponent>();
            hotbarInventory = GetComponent<TER.TDKHOA.Items.Inventory>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                int currentSceneHandle = gameObject.scene.handle;
                if (claimedPickupSceneHandle != currentSceneHandle)
                {
                    claimedPickupSceneHandle = currentSceneHandle;
                    claimedPickupIds.Clear();
                }
            }

            if (playerHealth == null) playerHealth = GetComponent<HealthComponent>();

            if (IsServer)
            {
                netDisplayName.OnValueChanged += HandleDisplayNameChangedOnServer;
                if (playerHealth != null)
                {
                    playerHealth.isNetworkControlled = true;
                    playerHealth.isServerAuthority = true;
                    netPlayerHealth.Value = playerHealth.CurrentHealth;
                    playerHealth.OnServerHealthModified += HandleServerPlayerHealthModified;
                    playerHealth.OnServerDamageApplied += HandleServerPlayerDamageApplied;
                }
            }
            else
            {
                if (playerHealth != null)
                {
                    playerHealth.isNetworkControlled = true;
                    playerHealth.isServerAuthority = false;
                    playerHealth.ApplyNetworkHealth(netPlayerHealth.Value);
                    netPlayerHealth.OnValueChanged += HandleClientPlayerHealthChanged;
                }
            }

            if (IsOwner)
            {
                if (playerHealth != null)
                {
                    playerHealth.OnLocalHealRequested += HandleLocalHealRequested;
                    playerHealth.OnLocalDamageRequested += HandleLocalDamageRequested;
                }

                if (inputReader != null)
                {
                    inputReader.OnJumpPressed += OnLocalJump;
                }

                PushLocalDisplayName();
                SyncOwnerInventorySnapshot(force: true);
            }
            else
            {
                netEquipment.OnValueChanged += OnEquipmentChanged;
                ApplyEquipmentToRemote(netEquipment.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                netDisplayName.OnValueChanged -= HandleDisplayNameChangedOnServer;
                if (playerHealth != null)
                {
                    playerHealth.OnServerHealthModified -= HandleServerPlayerHealthModified;
                    playerHealth.OnServerDamageApplied -= HandleServerPlayerDamageApplied;
                }
            }
            else
            {
                netPlayerHealth.OnValueChanged -= HandleClientPlayerHealthChanged;
            }

            if (IsOwner)
            {
                if (playerHealth != null)
                {
                    playerHealth.OnLocalHealRequested -= HandleLocalHealRequested;
                    playerHealth.OnLocalDamageRequested -= HandleLocalDamageRequested;
                }

                if (inputReader != null)
                    inputReader.OnJumpPressed -= OnLocalJump;
            }
            else
            {
                netEquipment.OnValueChanged -= OnEquipmentChanged;
            }
        }

        private void HandleDisplayNameChangedOnServer(FixedString64Bytes previousValue, FixedString64Bytes newValue)
        {
            if (IsServer)
                OnAnyPlayerDisplayNameChanged?.Invoke();
        }

        private void Update()
        {
            if (!IsSpawned) return;

            // Khi đang đứng ở Sảnh chờ thì giữ nguyên vị trí xếp hàng.
            if (visibility != null && visibility.isInLobby)
            {
                standUntilLobby = false;
                return;
            }

            if (IsOwner)
            {
                UpdateOwnerSync();
            }
            else
            {
                InterpolateRemotePlayer();
            }
        }

        // ==========================================
        // 1. MÁY CHỦ SỞ HỮU (OWNER): GỬI DỮ LIỆU
        // ==========================================
        private void UpdateOwnerSync()
        {
            // Kiểm tra thay đổi Trang bị (Cầm đồ, Đèn pin, Radar) -> Gửi ngay khi đổi
            bool suppressHeld = (movement != null && movement.IsDowned)
                || (heldItemController != null && heldItemController.IsSuppressedByDowned);
            EquipmentSyncData currentEquip = new EquipmentSyncData
            {
                HeldItemId = !suppressHeld && heldItemController != null ? heldItemController.DisplayedItemId : string.Empty,
                FlashlightOn = !suppressHeld && flashlightController != null && flashlightController.IsOn,
                RadarOn = !suppressHeld && radarSystem != null && radarSystem.IsRadarActive
            };

            if (!currentEquip.Equals(netEquipment.Value))
            {
                netEquipment.Value = currentEquip;
            }

            SyncOwnerInventorySnapshot(force: false);

            // Kiểm tra Chuyển động theo nhịp 20Hz
            syncTimer += Time.deltaTime;
            if (syncTimer < syncInterval) return;
            syncTimer = 0f;

            // Read pitch from the camera's world euler X (or motionPivot) so up/down aiming syncs accurately to Server.
            float pitch = playerCam != null ? NormalizeAngle(playerCam.transform.eulerAngles.x) : 0f;
            byte speedTier = 0;
            if (movement != null)
            {
                if (movement.CurrentAnimatorSpeed > 1.5f) speedTier = 2;
                else if (movement.CurrentAnimatorSpeed > 0.1f) speedTier = 1;
            }

            byte flags = 0;
            if (movement != null && movement.IsGrounded) flags |= (1 << 0);
            if (movement != null && movement.IsCrouching) flags |= (1 << 1);
            if (inputReader != null && inputReader.MoveForward < -0.1f) flags |= (1 << 2);

            MovementSyncData newState = new MovementSyncData
            {
                Position = transform.position,
                Yaw = transform.eulerAngles.y,
                PitchCompressed = (short)Mathf.RoundToInt(pitch * 100f),
                AnimSpeedTier = speedTier,
                StateFlags = flags
            };

            // Chỉ gửi lên mạng nếu trạng thái thực sự thay đổi (Đứng im = 0 băng thông)
            if (!newState.Equals(netMovement.Value))
            {
                netMovement.Value = newState;
            }
        }

        // ==========================================
        // 2. MÁY NGƯỜI KHÁC (REMOTE): NỘI SUY MƯỢT
        // ==========================================
        private void InterpolateRemotePlayer()
        {
            MovementSyncData state = netMovement.Value;
            if (state.Position == Vector3.zero && state.Yaw == 0f && state.PitchCompressed == 0) return;

            // Nếu người chơi dịch chuyển tức thời (Warp, Respawn, Thang máy > 4m) -> Snap ngay lập tức
            if (Vector3.Distance(transform.position, state.Position) > 4f)
            {
                transform.position = state.Position;
                transform.rotation = Quaternion.Euler(0f, state.Yaw, 0f);
            }
            else
            {
                // Nội suy Vị trí & Góc xoay thân
                transform.position = Vector3.Lerp(transform.position, state.Position, Time.deltaTime * remoteLerpSpeed);
                float smoothedYaw = Mathf.LerpAngle(transform.eulerAngles.y, state.Yaw, Time.deltaTime * remoteLerpSpeed);
                transform.rotation = Quaternion.Euler(0f, smoothedYaw, 0f);
            }

            // Nội suy Góc ngước Camera (Giúp Cánh tay IK và Đèn pin chiếu đúng hướng nhìn)
            if (playerCam != null)
            {
                float targetPitch = state.PitchCompressed / 100f;
                Transform pivot = playerCam.transform.parent != null && playerCam.transform.parent != transform
                    ? playerCam.transform.parent
                    : playerCam.transform;

                Quaternion targetRot = Quaternion.Euler(targetPitch, 0f, 0f);
                pivot.localRotation = Quaternion.Slerp(pivot.localRotation, targetRot, Time.deltaTime * remoteLerpSpeed);
            }

            // Đồng bộ Animator
            if (animator != null)
            {
                float targetSpeed = standUntilLobby ? 0f : state.AnimSpeedTier;
                float currentAnimSpeed = animator.GetFloat(speedHash);
                animator.SetFloat(speedHash, Mathf.Lerp(currentAnimSpeed, targetSpeed, Time.deltaTime * 10f));

                bool isGrounded = (state.StateFlags & (1 << 0)) != 0;
                bool isCrouching = !standUntilLobby && (state.StateFlags & (1 << 1)) != 0;
                bool isBackward = !standUntilLobby && (state.StateFlags & (1 << 2)) != 0;
                bool isDowned = !standUntilLobby && movement != null && movement.IsDowned;

                animator.SetBool(groundedHash, isGrounded);
                animator.SetBool(crouchHash, isCrouching);
                animator.SetBool(backwardHash, isBackward);
                animator.SetBool(downedHash, isDowned);
            }
        }

        private void OnEquipmentChanged(EquipmentSyncData previous, EquipmentSyncData current)
        {
            ApplyEquipmentToRemote(current);
        }

        private void ApplyEquipmentToRemote(EquipmentSyncData data)
        {
            if (heldItemController != null)
            {
                heldItemController.SetRemoteHeldItem(data.HeldItemId.ToString());
            }

            if (flashlightController != null)
            {
                flashlightController.SetRemoteFlashlight(data.FlashlightOn);
            }

            if (radarSystem != null)
            {
                radarSystem.SetRemoteRadar(data.RadarOn);
            }
        }

        /// <summary>
        /// Clears every active player's lost-run presentation on this machine.
        /// Owner writes the empty equipment snapshot. Remotes clear the mesh immediately.
        /// </summary>
        public static void ApplyLobbyCleanToActivePlayers()
        {
            List<PlayerVisibilityController> players = PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] == null)
                    continue;

                PlayerNetworkSync sync = players[i].GetComponent<PlayerNetworkSync>();
                if (sync != null)
                    sync.ApplyLobbyClean();
            }
        }

        public void ApplyLobbyClean()
        {
            standUntilLobby = true;

            PlayerSurvivalState survival = GetComponent<PlayerSurvivalState>();
            if (survival != null)
                survival.PresentAliveForLobby();
            else if (movement != null)
                movement.SetDowned(false);

            if (IsOwner)
            {
                TER.TDKHOA.Items.Inventory inventory = GetComponent<TER.TDKHOA.Items.Inventory>();
                if (inventory != null)
                    inventory.ClearInventory();

                if (flashlightController != null && flashlightController.IsOn)
                    flashlightController.SetOn(false);

                if (radarSystem != null)
                    radarSystem.DeactivateLocal();

                if (heldItemController != null)
                    heldItemController.ClearHeldImmediate();

                WriteEmptyEquipment();
                WriteStandingMovement();
            }
            else
            {
                if (heldItemController != null)
                {
                    heldItemController.SetRemoteHeldItem(string.Empty);
                    heldItemController.ClearHeldImmediate();
                }

                if (flashlightController != null)
                    flashlightController.SetRemoteFlashlight(false);

                if (radarSystem != null)
                    radarSystem.SetRemoteRadar(false);
            }

            if (animator != null)
            {
                animator.SetBool(crouchHash, false);
                animator.SetBool(backwardHash, false);
                animator.SetBool(downedHash, false);
                animator.SetFloat(speedHash, 0f);
            }
        }

        void WriteEmptyEquipment()
        {
            if (!IsOwner || !IsSpawned)
                return;

            EquipmentSyncData empty = new EquipmentSyncData
            {
                HeldItemId = default,
                FlashlightOn = false,
                RadarOn = false
            };

            if (!empty.Equals(netEquipment.Value))
                netEquipment.Value = empty;
        }

        void WriteStandingMovement()
        {
            if (!IsOwner || !IsSpawned)
                return;

            MovementSyncData standing = netMovement.Value;
            standing.AnimSpeedTier = 0;
            standing.StateFlags = (byte)(standing.StateFlags & ~(1 << 1) & ~(1 << 2));
            standing.StateFlags |= 1;

            if (!standing.Equals(netMovement.Value))
                netMovement.Value = standing;
        }

        // ==========================================
        // 3. ĐỒNG BỘ HOẠT ẢNH NHẢY (CHỈ GỬI KHI BẤM SPACE)
        // ==========================================
        private void OnLocalJump()
        {
            if (movement != null && movement.IsGrounded && !movement.IsCrouching)
            {
                SyncJumpServerRpc();
            }
        }

        [ServerRpc]
        private void SyncJumpServerRpc()
        {
            SyncJumpClientRpc();
        }

        [ClientRpc]
        private void SyncJumpClientRpc()
        {
            if (IsOwner) return;
            if (animator != null) animator.SetTrigger(jumpHash);
        }

        private static float NormalizeAngle(float angle)
        {
            while (angle > 180f) angle -= 360f;
            while (angle < -180f) angle += 360f;
            return angle;
        }

        // ====================================================
        // ĐỒNG BỘ MÁU & HỒI MÁU (AAA HEALTH SYNCHRONIZATION)
        // ====================================================
        private void HandleServerPlayerHealthModified(float currentHp)
        {
            if (IsServer && IsSpawned)
                netPlayerHealth.Value = currentHp;
        }

        private void HandleServerPlayerDamageApplied(DamageFeedbackInfo info)
        {
            // Host's own player already receives OnDamageFeedback locally in TakeDamage.
            if (!IsServer || !IsSpawned || IsOwner) return;
            NotifyDamageFeedbackOwnerRpc(info.DamageAmount, info.HasSourcePosition, info.SourcePosition);
        }

        [Rpc(SendTo.Owner)]
        private void NotifyDamageFeedbackOwnerRpc(float damageAmount, bool hasSourcePosition, Vector3 sourcePosition)
        {
            if (IsServer || playerHealth == null) return;
            playerHealth.RaiseRemoteDamageFeedback(damageAmount, hasSourcePosition, sourcePosition);
        }

        private void HandleClientPlayerHealthChanged(float previous, float current)
        {
            if (!IsServer && playerHealth != null)
                playerHealth.ApplyNetworkHealth(current);
        }

        private void HandleLocalHealRequested(float amount)
        {
            if (IsSpawned && IsOwner)
                RequestPlayerHealServerRpc(amount);
        }

        [Rpc(SendTo.Server)]
        private void RequestPlayerHealServerRpc(float amount)
        {
            if (!CanPerformServerAction()) return;

            float maxAllowed = playerHealth != null ? playerHealth.MaxHealth : 100f;
            float safeAmount = Mathf.Clamp(amount, 0f, maxAllowed);
            if (playerHealth != null && !playerHealth.IsDead && safeAmount > 0f)
            {
                playerHealth.Heal(safeAmount);
            }
        }

        public void RequestUseHealItem(string itemId, float healAmount)
        {
            if (!IsSpawned || !IsOwner) return;
            if (string.IsNullOrEmpty(itemId) || healAmount <= 0f) return;

            RequestUseHealItemServerRpc(itemId, healAmount);
        }

        [Rpc(SendTo.Server)]
        private void RequestUseHealItemServerRpc(FixedString32Bytes itemId, float requestedHealAmount)
        {
            if (!CanPerformServerAction() || playerHealth == null || playerHealth.IsDead)
            {
                RejectHealItemOwnerRpc();
                return;
            }

            // Server-side validation: reject if already at full health.
            if (playerHealth.CurrentHealth >= playerHealth.MaxHealth - 0.01f)
            {
                RejectHealItemOwnerRpc();
                return;
            }

            string idStr = itemId.ToString();
            float authoritativeHealAmount = ResolveAuthoritativeHealAmount(idStr, requestedHealAmount);
            float safeAmount = Mathf.Clamp(authoritativeHealAmount, 0f, playerHealth.MaxHealth);
            if (safeAmount <= 0f)
            {
                RejectHealItemOwnerRpc();
                return;
            }

            float beforeHp = playerHealth.CurrentHealth;
            // Updates Server HP and triggers OnServerHealthModified -> netPlayerHealth sync.
            playerHealth.Heal(safeAmount);
            float actualHealed = Mathf.Max(0f, playerHealth.CurrentHealth - beforeHp);

            if (actualHealed <= 0.001f)
            {
                RejectHealItemOwnerRpc();
                return;
            }

            // Send strictly to the owning player (Host-Owner or Client-Owner) to consume item & trigger green flash VFX.
            ConfirmHealItemOwnerRpc(itemId, actualHealed, playerHealth.CurrentHealth);
        }

        [Rpc(SendTo.Owner)]
        private void ConfirmHealItemOwnerRpc(FixedString32Bytes itemId, float actualHealed, float authoritativeHealth)
        {
            var consumer = GetComponent<TER.Player.Systems.PlayerItemConsumer>();
            if (consumer != null)
            {
                consumer.HandleServerHealConfirmed(itemId.ToString(), actualHealed, authoritativeHealth);
                return;
            }

            if (playerHealth != null)
            {
                if (!IsServer)
                    playerHealth.ApplyNetworkHealth(authoritativeHealth);
                playerHealth.RaiseLocalHealFeedback(actualHealed);
            }
        }

        [Rpc(SendTo.Owner)]
        private void RejectHealItemOwnerRpc()
        {
            var consumer = GetComponent<TER.Player.Systems.PlayerItemConsumer>();
            consumer?.HandleServerHealRejected();
        }

        private static float ResolveAuthoritativeHealAmount(string itemId, float fallbackAmount)
        {
            if (!string.IsNullOrEmpty(itemId))
            {
                var defs = Resources.FindObjectsOfTypeAll<TER.Items.RestorativeItemDefinition>();
                for (int i = 0; i < defs.Length; i++)
                {
                    if (defs[i] != null && defs[i].Id == itemId && defs[i].healAmount > 0f)
                        return defs[i].healAmount;
                }
            }

            return fallbackAmount;
        }

        private void HandleLocalDamageRequested(float amount)
        {
            if (IsSpawned && IsOwner)
                RequestPlayerDamageServerRpc(amount);
        }

        [Rpc(SendTo.Server)]
        private void RequestPlayerDamageServerRpc(float amount)
        {
            if (!CanPerformServerAction()) return;

            float safeAmount = Mathf.Clamp(amount, 0f, 150f);
            if (playerHealth != null && !playerHealth.IsDead && safeAmount > 0f)
            {
                playerHealth.TakeDamage(safeAmount);
            }
        }

        // ====================================================
        // CÁC HÀM BÁO MẠNG CHO VỨT ĐỒ & NHẶT ĐỒ
        // ====================================================

        public void NotifyStartDropAnimation(bool isCrouching)
        {
            if (!IsSpawned) return;
            SyncStartDropAnimServerRpc(isCrouching);
        }

        [Rpc(SendTo.Server)]
        private void SyncStartDropAnimServerRpc(bool isCrouching)
        {
            SyncStartDropAnimClientRpc(isCrouching);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void SyncStartDropAnimClientRpc(bool isCrouching)
        {
            if (IsOwner) return;
            var dropCtrl = GetComponent<TER.TDKHOA.Items.ItemDropController>();
            if (dropCtrl != null)
            {
                dropCtrl.PlayRemoteDropAnimation(isCrouching);
            }
        }

        public void NotifyItemDropped(string itemId, Vector3 dropPos, Quaternion dropRot)
        {
            if (!IsSpawned) return;
            SyncItemDroppedServerRpc(itemId, dropPos, dropRot);
        }

        [Rpc(SendTo.Server)]
        private void SyncItemDroppedServerRpc(FixedString32Bytes itemId, Vector3 dropPos, Quaternion dropRot)
        {
            SyncItemDroppedClientRpc(itemId, dropPos, dropRot);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void SyncItemDroppedClientRpc(FixedString32Bytes itemId, Vector3 dropPos, Quaternion dropRot)
        {
            if (IsOwner) return;
            var dropCtrl = GetComponent<TER.TDKHOA.Items.ItemDropController>();
            if (dropCtrl != null)
            {
                dropCtrl.SpawnRemoteDroppedItem(itemId.ToString(), dropPos, dropRot);
            }
        }

        public void NotifyItemThrown(string itemId, Vector3 origin, Quaternion rotation, Vector3 velocity, int throwId)
        {
            if (!IsSpawned) return;
            SyncItemThrownServerRpc(itemId, origin, rotation, velocity, throwId);
        }

        [Rpc(SendTo.Server)]
        private void SyncItemThrownServerRpc(FixedString32Bytes itemId, Vector3 origin, Quaternion rotation, Vector3 velocity, int throwId)
        {
            SyncItemThrownClientRpc(itemId, origin, rotation, velocity, throwId);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void SyncItemThrownClientRpc(FixedString32Bytes itemId, Vector3 origin, Quaternion rotation, Vector3 velocity, int throwId)
        {
            if (IsOwner) return;
            var throwCtrl = GetComponent<ItemThrowController>();
            if (throwCtrl != null)
                throwCtrl.SpawnRemoteThrownItem(itemId.ToString(), origin, rotation, velocity, throwId);
        }

        public void NotifyThrowChargeState(bool isCharging, float chargeDuration)
        {
            if (!IsSpawned) return;
            SyncThrowChargeStateServerRpc(isCharging, Mathf.Clamp(chargeDuration, 0.05f, 10f));
        }

        [Rpc(SendTo.Server)]
        private void SyncThrowChargeStateServerRpc(bool isCharging, float chargeDuration)
        {
            SyncThrowChargeStateClientRpc(isCharging, chargeDuration);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void SyncThrowChargeStateClientRpc(bool isCharging, float chargeDuration)
        {
            if (IsOwner) return;
            var throwCtrl = GetComponent<ItemThrowController>();
            if (throwCtrl != null)
                throwCtrl.ApplyRemoteThrowChargeState(isCharging, chargeDuration);
        }

        public void NotifyThrowRelease(float charge01, byte handMode)
        {
            if (!IsSpawned) return;
            SyncThrowReleaseServerRpc(Mathf.Clamp01(charge01), handMode);
        }

        [Rpc(SendTo.Server)]
        private void SyncThrowReleaseServerRpc(float charge01, byte handMode)
        {
            SyncThrowReleaseClientRpc(charge01, handMode);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void SyncThrowReleaseClientRpc(float charge01, byte handMode)
        {
            if (IsOwner) return;
            var throwCtrl = GetComponent<ItemThrowController>();
            if (throwCtrl != null)
                throwCtrl.ApplyRemoteThrowRelease(charge01, handMode);
        }

        public void NotifyThrownItemHit(int throwId, string itemId, ulong enemyNetworkObjectId, Vector3 hitPoint)
        {
            if (!IsSpawned) return;
            ThrownItemHitServerRpc(throwId, itemId, enemyNetworkObjectId, hitPoint);
        }

        [Rpc(SendTo.Server)]
        private void ThrownItemHitServerRpc(int throwId, FixedString32Bytes itemId, ulong enemyNetworkObjectId, Vector3 hitPoint)
        {
            var throwCtrl = GetComponent<ItemThrowController>();
            if (throwCtrl != null
                && throwCtrl.TryGetWeapon(itemId.ToString(), out WeaponItemDefinition weapon)
                && ItemThrowController.WeaponHasEffect(weapon)
                && TryGetLivingReportedEnemy(enemyNetworkObjectId, out HealthComponent health))
            {
                throwCtrl.ApplyThrownHit(throwId, health, weapon);
            }

            ThrownItemHitClientRpc(throwId, itemId, hitPoint);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void ThrownItemHitClientRpc(int throwId, FixedString32Bytes itemId, Vector3 hitPoint)
        {
            if (IsOwner) return;
            var throwCtrl = GetComponent<ItemThrowController>();
            if (throwCtrl != null)
                throwCtrl.PlayRemoteImpact(throwId, itemId.ToString(), hitPoint);
        }

        static bool TryGetLivingReportedEnemy(ulong enemyNetworkObjectId, out HealthComponent health)
        {
            health = null;
            if (NetworkManager.Singleton == null)
                return false;

            if (!NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(enemyNetworkObjectId, out NetworkObject enemy))
                return false;

            EnemyDeathReporter reporter = enemy.GetComponent<EnemyDeathReporter>();
            if (reporter == null)
                reporter = enemy.GetComponentInChildren<EnemyDeathReporter>();
            if (reporter == null)
                return false;

            health = reporter.GetComponent<HealthComponent>();
            if (health == null)
                health = reporter.GetComponentInParent<HealthComponent>();
            return health != null && !health.IsDead;
        }
        /*
        public void NotifyItemPickedUp(string itemId, Vector3 worldPos)
        {
            if (!IsSpawned) return;
            SyncItemPickupServerRpc(itemId, worldPos);
        }*/

        // Track floor pickups already claimed on Server per scene (never cleared by late-joining players).
        private static readonly System.Collections.Generic.HashSet<int> claimedPickupIds = new System.Collections.Generic.HashSet<int>();
        private static int claimedPickupSceneHandle = int.MinValue;
        private float nextServerBombActionTime;

        /// <summary>
        /// Clears the static cache of claimed floor pickups between multiplayer runs.
        /// </summary>
        public static void ClearClaimedPickups()
        {
            claimedPickupIds.Clear();
        }

        public void RequestPickupItem(ulong netObjectId, string itemId, Vector3 worldPos)
        {
            if (!IsSpawned) return;
            RequestPickupServerRpc(netObjectId, itemId, worldPos, NetworkManager.Singleton.LocalClientId);
        }

        public void RequestPickupItem(string itemId, Vector3 worldPos)
        {
            RequestPickupItem(0, itemId, worldPos);
        }

        [Rpc(SendTo.Server)]
        private void RequestPickupServerRpc(ulong netObjectId, FixedString32Bytes itemId, Vector3 worldPos, ulong requesterClientId)
        {
            string idStr = itemId.ToString();
            TER.Items.ItemPickup serverMatch = null;
            NetworkObject netObj = null;

            // 1. Nếu có NetworkObjectId -> Tìm chính xác 100% bằng SpawnedObjects của Netcode
            if (netObjectId != 0 && NetworkManager.Singleton != null &&
                NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(netObjectId, out var foundObj))
            {
                netObj = foundObj;
                serverMatch = foundObj.GetComponent<TER.Items.ItemPickup>();
            }

            // 2. Fallback nếu không có NetworkObjectId (tìm theo vị trí gần nhất trên Server)
            if (serverMatch == null)
            {
                serverMatch = FindClosestFloorPickup(idStr, worldPos);
                if (serverMatch != null)
                {
                    netObj = serverMatch.GetComponent<NetworkObject>();
                }
            }

            if (serverMatch == null)
            {
                // Món đồ không tồn tại hoặc đã bị người khác nhặt mất -> Từ chối!
                return;
            }

            int instanceId = serverMatch.gameObject.GetInstanceID();
            if (claimedPickupIds.Contains(instanceId))
            {
                // Đã có người bấm nhặt món này -> Chống duplicate tuyệt đối!
                return;
            }

            // Đánh dấu món này đã có chủ trên Server
            claimedPickupIds.Add(instanceId);

            if (netObj != null && netObj.IsSpawned)
            {
                StartCoroutine(DespawnNetworkObjectDelayed(netObj, 0.2f));
            }

            ConfirmPickupClientRpc(netObjectId, itemId, worldPos, requesterClientId);
        }

        private IEnumerator DespawnNetworkObjectDelayed(NetworkObject netObj, float delay)
        {
            if (delay > 0f)
                yield return new WaitForSeconds(delay);

            if (netObj != null && netObj.IsSpawned)
            {
                netObj.Despawn(true);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void ConfirmPickupClientRpc(ulong netObjectId, FixedString32Bytes itemId, Vector3 worldPos, ulong winnerClientId)
        {
            string idStr = itemId.ToString();
            TER.Items.ItemPickup bestMatch = null;

            // 1. Tìm bằng NetworkObjectId chính xác
            if (netObjectId != 0 && NetworkManager.Singleton != null &&
                NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(netObjectId, out var foundObj))
            {
                bestMatch = foundObj.GetComponent<TER.Items.ItemPickup>();
            }

            // 2. Fallback nếu không tìm thấy bằng NetId
            if (bestMatch == null)
            {
                bestMatch = FindClosestFloorPickup(idStr, worldPos);
            }

            // 3. Đăng ký mẫu 3D cho tất cả các nhân vật trước khi món đồ biến mất khỏi mặt đất
            if (bestMatch != null)
            {
                var allHeldControllers = FindObjectsByType<TER.TDKHOA.Items.HeldItemController>(FindObjectsSortMode.None);
                foreach (var hc in allHeldControllers)
                {
                    hc.RegisterTemplate(bestMatch);
                }
            }

            // 4. NẾU MÌNH LÀ NGƯỜI NHẶT ĐƯỢC DUYỆT (Winner) -> Vào Inventory
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == winnerClientId)
            {
                if (IsOwner)
                {
                    var interactor = GetComponent<TER.Interaction.PlayerInteractor>();
                    if (interactor != null)
                    {
                        if (bestMatch != null)
                        {
                            interactor.ExecuteConfirmedPickup(bestMatch);
                        }
                        else
                        {
                            // Fallback bảo vệ: Tự tìm ItemDefinition theo idStr và add vào Inventory
                            AddItemDirectlyToInventory(idStr);
                        }
                    }
                }
                return;
            }

            // 5. NẾU MÌNH LÀ ĐỒNG ĐỘI ĐỨNG NHÌN -> Xóa đồ dưới đất & phát animation cúi nhặt
            if (bestMatch != null)
            {
                NetworkObject no = bestMatch.GetComponent<NetworkObject>();
                if (no != null && no.IsSpawned)
                {
                    if (!IsServer)
                    {
                        bestMatch.gameObject.SetActive(false);
                    }
                }
                else
                {
                    Destroy(bestMatch.gameObject);
                }
            }

            if (OwnerClientId == winnerClientId)
            {
                var heldCtrl = GetComponent<TER.TDKHOA.Items.HeldItemController>();
                if (heldCtrl != null)
                {
                    heldCtrl.PlayPickupAnimation();
                }
            }
        }

        private void AddItemDirectlyToInventory(string itemId)
        {
            var inv = GetComponent<TER.TDKHOA.Items.Inventory>();
            if (inv == null) return;

            var allDefs = Resources.FindObjectsOfTypeAll<TER.Items.ItemDefinition>();
            foreach (var def in allDefs)
            {
                if (def != null && def.Id == itemId)
                {
                    if (!inv.TryAdd(def))
                        return;

                    var held = GetComponent<TER.TDKHOA.Items.HeldItemController>();
                    held?.PlayPickupAnimation();
                    break;
                }
            }
        }

        private TER.Items.ItemPickup FindClosestFloorPickup(string itemId, Vector3 worldPos)
        {
            TER.Items.ItemPickup[] allPickups = FindObjectsByType<TER.Items.ItemPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            TER.Items.ItemPickup bestMatch = null;
            float closestDist = 3.0f;

            foreach (var p in allPickups)
            {
                if (p == null || !p.gameObject.activeInHierarchy || p.Item == null || p.Item.Id != itemId) continue;
                if (p.transform.root.GetComponent<PlayerNetworkSync>() != null) continue; // Bỏ qua template trong người Player

                float d = Vector3.Distance(p.transform.position, worldPos);
                if (d < closestDist)
                {
                    closestDist = d;
                    bestMatch = p;
                }
            }
            return bestMatch;
        }

        [Rpc(SendTo.Server)]
        private void SyncItemPickupServerRpc(FixedString32Bytes itemId, Vector3 worldPos)
        {
            SyncItemPickupClientRpc(itemId, worldPos);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void SyncItemPickupClientRpc(FixedString32Bytes itemId, Vector3 worldPos)
        {
            if (IsOwner) return;

            string idStr = itemId.ToString();

            // 1. Xóa vật phẩm trên sàn của máy khác và đăng ký mẫu 3D
            TER.Items.ItemPickup[] allPickups = FindObjectsByType<TER.Items.ItemPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            TER.Items.ItemPickup bestMatch = null;
            float closestDist = 1.25f;

            foreach (var p in allPickups)
            {
                if (p == null || p.Item == null || p.Item.Id != idStr) continue;
                if (p.transform.root.GetComponent<PlayerNetworkSync>() != null) continue;

                float d = Vector3.Distance(p.transform.position, worldPos);
                if (d < closestDist)
                {
                    closestDist = d;
                    bestMatch = p;
                }
            }

            if (bestMatch != null)
            {
                var allHeldControllers = FindObjectsByType<TER.TDKHOA.Items.HeldItemController>(FindObjectsSortMode.None);
                foreach (var hc in allHeldControllers)
                {
                    hc.RegisterTemplate(bestMatch);
                }
                Destroy(bestMatch.gameObject);
            }

            // 2. Phát hoạt ảnh cúi nhặt đồ
            var heldCtrl = GetComponent<TER.TDKHOA.Items.HeldItemController>();
            if (heldCtrl != null)
            {
                heldCtrl.PlayPickupAnimation();
            }
        }

        private bool CanPerformServerAction()
        {
            var survival = GetComponent<PlayerSurvivalState>();
            return survival == null || survival.IsAlive;
        }

        private Vector3 ClampOriginNearPlayer(Vector3 requestedPos, float maxOffset = 2.5f)
        {
            Vector3 anchor = transform.position + Vector3.up * 1.4f;
            Vector3 delta = requestedPos - anchor;
            if (delta.sqrMagnitude > maxOffset * maxOffset)
            {
                return anchor + delta.normalized * maxOffset;
            }
            return requestedPos;
        }

        private static void ResolveAuthoritativeBombStats(
            GameObject prefab,
            float fallbackDamage,
            float fallbackRadius,
            out float authoritativeDamage,
            out float authoritativeRadius)
        {
            authoritativeDamage = Mathf.Clamp(fallbackDamage, 0f, 150f);
            authoritativeRadius = Mathf.Clamp(fallbackRadius, 0.5f, 12f);

            if (prefab == null) return;

            ItemPickup pickup = prefab.GetComponentInChildren<ItemPickup>(true);
            if (pickup != null && pickup.Item is BombItemDefinition bombDef)
            {
                authoritativeDamage = Mathf.Clamp(bombDef.explosionDamage, 0f, 300f);
                authoritativeRadius = Mathf.Clamp(bombDef.explosionRadius, 0.5f, 20f);
                return;
            }

            ThrowableBomb tb = prefab.GetComponentInChildren<ThrowableBomb>(true);
            if (tb != null)
            {
                authoritativeDamage = Mathf.Clamp(tb.ExplosionDamage, 0f, 300f);
                authoritativeRadius = Mathf.Clamp(tb.DamageRadius, 0.5f, 20f);
            }
        }

        // ====================================================
        // NÉM BOM & ĐỔ DẦU ĐỒNG BỘ MẠNG (GDD MỤC 5.5)
        // ====================================================
        [Rpc(SendTo.Server)]
        public void RequestThrowBombServerRpc(FixedString64Bytes prefabName, Vector3 spawnPos, Vector3 forward, float damage, float radius)
        {
            if (!CanPerformServerAction()) return;
            if (Time.time < nextServerBombActionTime) return;
            nextServerBombActionTime = Time.time + 0.35f;

            GameObject prefab = FindRegisteredPrefabByName(prefabName.ToString());
            if (prefab == null)
            {
                Debug.LogError($"[PlayerNetworkSync] Không tìm thấy Prefab Bom '{prefabName}' trong NetworkPrefabsList hoặc Resources!");
                return;
            }

            Vector3 safeSpawnPos = ClampOriginNearPlayer(spawnPos, 2.5f);
            Vector3 safeForward = forward.sqrMagnitude > 0.0001f ? forward.normalized : transform.forward;
            ResolveAuthoritativeBombStats(prefab, damage, radius, out float safeDamage, out float safeRadius);

            GameObject obj = Instantiate(prefab, safeSpawnPos, Quaternion.identity);
            var bomb = obj.GetComponent<ThrowableBomb>();
            if (bomb != null)
            {
                bomb.SetThrower(gameObject);
                bomb.ConfigureStats(safeDamage, safeRadius);
            }

            var netObj = obj.GetComponent<NetworkObject>();
            if (netObj != null)
                netObj.Spawn(true);

            obj.GetComponent<NetworkItemSync>()?.SetLifecycleOnServer(NetworkItemLifecycle.ThrownProjectile);
            bomb?.Throw(safeForward);
        }

        [Rpc(SendTo.Server)]
        public void RequestSpawnOilServerRpc(FixedString64Bytes prefabName, Vector3 spawnPos, Quaternion rot)
        {
            if (!CanPerformServerAction()) return;

            GameObject prefab = FindRegisteredPrefabByName(prefabName.ToString());
            if (prefab == null)
            {
                Debug.LogError($"[PlayerNetworkSync] Không tìm thấy Prefab Oil '{prefabName}' trong NetworkPrefabsList hoặc Resources!");
                return;
            }

            Vector3 safeSpawnPos = ClampOriginNearPlayer(spawnPos, 3.5f);
            GameObject obj = Instantiate(prefab, safeSpawnPos, rot);
            var netObj = obj.GetComponent<NetworkObject>();
            if (netObj != null)
                netObj.Spawn(true);
        }

        // ====================================================
        // SERVER-AUTHORITATIVE COMPONENT-BASED ITEM DROP & THROW
        // ====================================================
        private static int cachedNetworkManagerInstanceId;
        private static int cachedPrefabsCount = -1;
        private static readonly Dictionary<string, (ItemDefinition def, GameObject prefab)> registeredItemsById
            = new Dictionary<string, (ItemDefinition, GameObject)>();
        private static readonly HashSet<GameObject> registeredNetworkPrefabs = new HashSet<GameObject>();
        private static readonly HashSet<string> registeredNetworkPrefabNames = new HashSet<string>();

        private static void EnsureNetworkPrefabCache()
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.NetworkConfig?.Prefabs == null)
                return;

            int managerId = NetworkManager.Singleton.GetInstanceID();
            var list = NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs;
            if (managerId == cachedNetworkManagerInstanceId && list.Count == cachedPrefabsCount)
                return;

            cachedNetworkManagerInstanceId = managerId;
            cachedPrefabsCount = list.Count;
            registeredItemsById.Clear();
            registeredNetworkPrefabs.Clear();
            registeredNetworkPrefabNames.Clear();

            for (int i = 0; i < list.Count; i++)
            {
                GameObject prefab = list[i].Prefab;
                if (prefab == null) continue;

                registeredNetworkPrefabs.Add(prefab);
                registeredNetworkPrefabNames.Add(prefab.name);

                ItemPickup pickup = prefab.GetComponentInChildren<ItemPickup>(true);
                if (pickup != null && pickup.Item != null && !string.IsNullOrEmpty(pickup.Item.Id))
                {
                    if (!registeredItemsById.ContainsKey(pickup.Item.Id))
                    {
                        registeredItemsById[pickup.Item.Id] = (pickup.Item, prefab);
                    }
                }
            }
        }

        /// <summary>
        /// Returns true if the prefab has a NetworkObject and is registered in NetworkManager's NetworkPrefabsList.
        /// </summary>
        public static bool IsRegisteredNetworkPrefab(GameObject prefab)
        {
            if (prefab == null || prefab.GetComponent<NetworkObject>() == null)
                return false;

            EnsureNetworkPrefabCache();
            return registeredNetworkPrefabs.Contains(prefab) || registeredNetworkPrefabNames.Contains(prefab.name);
        }

        /// <summary>
        /// Auto-discovers a registered NetworkObject item prefab by its ItemDefinition.Id.
        /// Allows new items to work across the network simply by registering the prefab in DefaultNetworkPrefabs.
        /// </summary>
        public static bool TryFindRegisteredItemPrefabById(string itemId, out ItemDefinition itemDef, out GameObject prefab)
        {
            itemDef = null;
            prefab = null;
            if (string.IsNullOrWhiteSpace(itemId))
                return false;

            EnsureNetworkPrefabCache();
            if (registeredItemsById.TryGetValue(itemId, out var entry) && entry.prefab != null)
            {
                itemDef = entry.def;
                prefab = entry.prefab;
                return true;
            }

            return false;
        }

        // ====================================================
        // MULTIPLAYER SAVE / LOAD INVENTORY SYNC & RESTORATION
        // ====================================================
        private void PushLocalDisplayName()
        {
            if (!IsSpawned || !IsOwner)
            {
                return;
            }

            string name = (TER.Auth.AuthManager.Instance != null && !string.IsNullOrWhiteSpace(TER.Auth.AuthManager.Instance.Username))
                ? TER.Auth.AuthManager.Instance.Username.Trim()
                : $"Player_{OwnerClientId}";

            if (name.Length > 60)
            {
                name = name.Substring(0, 60);
            }

            netDisplayName.Value = new FixedString64Bytes(name);
        }

        private void SyncOwnerInventorySnapshot(bool force)
        {
            if (!IsSpawned || !IsOwner)
            {
                return;
            }

            if (hotbarInventory == null)
            {
                hotbarInventory = GetComponent<TER.TDKHOA.Items.Inventory>();
            }

            if (hotbarInventory != null)
            {
                inventoryCsvBuilder.Clear();
                IReadOnlyList<ItemDefinition> items = hotbarInventory.Items;
                for (int i = 0; i < items.Count; i++)
                {
                    ItemDefinition item = items[i];
                    if (item == null || string.IsNullOrWhiteSpace(item.Id))
                    {
                        continue;
                    }

                    if (inventoryCsvBuilder.Length > 0)
                    {
                        inventoryCsvBuilder.Append('|');
                    }

                    inventoryCsvBuilder.Append(item.Id.Trim());
                }

                string nextCsv = inventoryCsvBuilder.ToString();
                if (force || !string.Equals(nextCsv, lastSyncedInventoryCsv, System.StringComparison.Ordinal))
                {
                    lastSyncedInventoryCsv = nextCsv;
                    netInventoryCsv.Value = new FixedString512Bytes(nextCsv);
                }

                int selected = hotbarInventory.SelectedSlot;
                if (force || netSelectedSlot.Value != selected)
                {
                    netSelectedSlot.Value = selected;
                }
            }

            if (flashlightController != null && (force || Time.unscaledTime >= nextSaveMetaSyncTime))
            {
                nextSaveMetaSyncTime = Time.unscaledTime + 0.5f;
                float charge = flashlightController.Charge;
                if (force || Mathf.Abs(netFlashlightCharge.Value - charge) >= 1f)
                {
                    netFlashlightCharge.Value = charge;
                }
            }
        }

        /// <summary>
        /// Returns the player's latest inventory item IDs (directly from local Inventory on Owner,
        /// or from the Owner-synced NetworkVariable on Server for remote clients).
        /// </summary>
        public List<string> GetSyncedInventoryItemIds()
        {
            var result = new List<string>(TER.TDKHOA.Items.Inventory.MaxItems);

            if (IsOwner)
            {
                if (hotbarInventory == null)
                {
                    hotbarInventory = GetComponent<TER.TDKHOA.Items.Inventory>();
                }

                if (hotbarInventory != null)
                {
                    IReadOnlyList<ItemDefinition> items = hotbarInventory.Items;
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (items[i] != null && !string.IsNullOrWhiteSpace(items[i].Id))
                        {
                            result.Add(items[i].Id.Trim());
                        }
                    }

                    return result;
                }
            }

            string csv = netInventoryCsv.Value.ToString();
            if (!string.IsNullOrWhiteSpace(csv))
            {
                string[] parts = csv.Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(parts[i]))
                    {
                        result.Add(parts[i].Trim());
                    }
                }
            }

            return result;
        }

        public int GetSyncedSelectedSlot()
        {
            if (IsOwner)
            {
                if (hotbarInventory == null)
                {
                    hotbarInventory = GetComponent<TER.TDKHOA.Items.Inventory>();
                }

                if (hotbarInventory != null)
                {
                    return hotbarInventory.SelectedSlot;
                }
            }

            return netSelectedSlot.Value;
        }

        public float GetSyncedFlashlightCharge()
        {
            if (IsOwner && flashlightController != null)
            {
                return flashlightController.Charge;
            }

            return netFlashlightCharge.Value;
        }

        public float GetSyncedHealth()
        {
            if (playerHealth == null)
            {
                playerHealth = GetComponent<HealthComponent>();
            }

            return playerHealth != null ? playerHealth.CurrentHealth : netPlayerHealth.Value;
        }

        public string GetDisplayNameForSave()
        {
            string synced = netDisplayName.Value.ToString();
            if (!string.IsNullOrWhiteSpace(synced))
            {
                return synced.Trim();
            }

            if (IsOwner && TER.Auth.AuthManager.Instance != null && !string.IsNullOrWhiteSpace(TER.Auth.AuthManager.Instance.Username))
            {
                return TER.Auth.AuthManager.Instance.Username.Trim();
            }

            return $"Player_{OwnerClientId}";
        }

        /// <summary>
        /// Server-to-Owner RPC restoring a saved seat's full inventory, selected hotbar slot, and flashlight charge.
        /// </summary>
        [Rpc(SendTo.Owner)]
        public void ApplySavedInventoryOwnerRpc(
            FixedString512Bytes serializedIds,
            int selectedSlot,
            float flashlightCharge,
            bool hasFlashlightCharge)
        {
            if (hotbarInventory == null)
            {
                hotbarInventory = GetComponent<TER.TDKHOA.Items.Inventory>();
            }

            if (heldItemController == null)
            {
                heldItemController = GetComponent<HeldItemController>();
            }

            InventoryCatalog catalog = GetComponent<InventoryCatalog>();
            ItemDropController dropCtrl = GetComponent<ItemDropController>();

            if (hotbarInventory != null)
            {
                hotbarInventory.ClearInventory();

                string csv = serializedIds.ToString();
                if (!string.IsNullOrWhiteSpace(csv))
                {
                    string[] parts = csv.Split('|');
                    for (int i = 0; i < parts.Length; i++)
                    {
                        string id = parts[i] != null ? parts[i].Trim() : string.Empty;
                        if (string.IsNullOrEmpty(id))
                        {
                            continue;
                        }

                        ItemDefinition def = ResolveItemDefinitionForRestore(id, catalog, dropCtrl, out GameObject pickupPrefab);
                        if (def == null)
                        {
                            Debug.LogWarning($"[PlayerNetworkSync] Saved item '{id}' could not be resolved on client.");
                            continue;
                        }

                        if (pickupPrefab != null && heldItemController != null)
                        {
                            ItemPickup pickupComp = pickupPrefab.GetComponentInChildren<ItemPickup>(true);
                            if (pickupComp != null)
                            {
                                heldItemController.RegisterTemplate(pickupComp);
                            }
                        }

                        hotbarInventory.TryAdd(def);
                    }
                }

                if (selectedSlot >= 0 && selectedSlot < hotbarInventory.Items.Count)
                {
                    hotbarInventory.SelectSlot(selectedSlot);
                }
                else
                {
                    hotbarInventory.SelectSlot(-1);
                }

                heldItemController?.PlayPickupAnimation();
            }

            if (hasFlashlightCharge && flashlightController != null)
            {
                flashlightController.SetCharge(flashlightCharge);
            }

            SyncOwnerInventorySnapshot(force: true);
        }

        private static ItemDefinition ResolveItemDefinitionForRestore(
            string itemId,
            InventoryCatalog catalog,
            ItemDropController dropCtrl,
            out GameObject pickupPrefab)
        {
            pickupPrefab = null;

            if (TryFindRegisteredItemPrefabById(itemId, out ItemDefinition netDef, out GameObject netPrefab))
            {
                pickupPrefab = netPrefab;
                if (netDef != null)
                {
                    return netDef;
                }
            }

            if (dropCtrl != null && dropCtrl.TryResolveDrop(itemId, out ItemDefinition dropDef, out GameObject dropPrefab))
            {
                if (pickupPrefab == null) pickupPrefab = dropPrefab;
                if (dropDef != null)
                {
                    return dropDef;
                }
            }

            if (catalog != null)
            {
                ItemDefinition catDef = catalog.Find(itemId);
                if (catDef != null)
                {
                    return catDef;
                }
            }

            ItemDefinition[] allDefs = Resources.FindObjectsOfTypeAll<ItemDefinition>();
            for (int i = 0; i < allDefs.Length; i++)
            {
                if (allDefs[i] != null && string.Equals(allDefs[i].Id, itemId, System.StringComparison.Ordinal))
                {
                    return allDefs[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Spawns a saved pickup item on the Server near the spawn area (used when loading with fewer players than saved seats).
        /// </summary>
        public bool TrySpawnSavedPickupOnServer(string itemId, Vector3 spawnPos)
        {
            if (!IsServer || string.IsNullOrWhiteSpace(itemId))
            {
                return false;
            }

            string normalized = itemId.Trim();
            GameObject prefab = null;

            if (TryFindRegisteredItemPrefabById(normalized, out _, out GameObject netPrefab))
            {
                prefab = netPrefab;
            }
            else
            {
                ItemDropController dropCtrl = GetComponent<ItemDropController>();
                if (dropCtrl != null && dropCtrl.TryResolveDrop(normalized, out _, out GameObject dropPrefab))
                {
                    prefab = dropPrefab;
                }
            }

            if (prefab != null && IsRegisteredNetworkPrefab(prefab))
            {
                GameObject spawned = Instantiate(prefab, spawnPos, Quaternion.identity);
                NetworkObject netObj = spawned.GetComponent<NetworkObject>();
                if (netObj != null)
                {
                    netObj.Spawn(true);
                }

                spawned.GetComponent<NetworkItemSync>()?.SetLifecycleOnServer(NetworkItemLifecycle.FloorPickup);
                return true;
            }

            // Fallback for non-networked pickup prefabs: spawn identically across Host and all Clients.
            SpawnFallbackSavedPickupClientRpc(new FixedString32Bytes(normalized), spawnPos);
            return true;
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void SpawnFallbackSavedPickupClientRpc(FixedString32Bytes itemId, Vector3 dropPos)
        {
            var dropCtrl = GetComponent<ItemDropController>();
            if (dropCtrl != null)
            {
                dropCtrl.SpawnRemoteDroppedItem(itemId.ToString(), dropPos, Quaternion.identity);
            }
        }

        public void RequestDropNetworkItem(string itemId, Vector3 dropPos, Quaternion dropRot)
        {
            if (!IsSpawned || string.IsNullOrWhiteSpace(itemId)) return;
            RequestDropNetworkItemServerRpc(itemId, dropPos, dropRot);
        }

        [Rpc(SendTo.Server)]
        private void RequestDropNetworkItemServerRpc(FixedString32Bytes itemId, Vector3 dropPos, Quaternion dropRot)
        {
            if (!CanPerformServerAction()) return;

            string idStr = itemId.ToString();
            ItemDefinition itemDef = null;
            GameObject prefab = null;

            var dropCtrl = GetComponent<ItemDropController>();
            if (dropCtrl == null || !dropCtrl.TryResolveDrop(idStr, out itemDef, out prefab))
            {
                TryFindRegisteredItemPrefabById(idStr, out itemDef, out prefab);
            }

            if (prefab == null || !IsRegisteredNetworkPrefab(prefab))
            {
                Debug.LogWarning($"[PlayerNetworkSync] Cannot network-drop item '{idStr}': prefab not registered in DefaultNetworkPrefabs.");
                return;
            }

            Vector3 safeDropPos = ClampOriginNearPlayer(dropPos, 3.5f);
            GameObject obj = Instantiate(prefab, safeDropPos, dropRot);
            NetworkObject netObj = obj.GetComponent<NetworkObject>();
            if (netObj == null)
            {
                Destroy(obj);
                return;
            }

            netObj.Spawn(true);

            NetworkItemSync itemSync = obj.GetComponent<NetworkItemSync>();
            if (itemSync != null)
            {
                itemSync.SetLifecycleOnServer(NetworkItemLifecycle.FloorPickup);
                itemSync.BroadcastDropSound(idStr, safeDropPos);
            }
            else
            {
                PlayFallbackDropSoundClientRpc(itemId, safeDropPos);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void PlayFallbackDropSoundClientRpc(FixedString32Bytes itemId, Vector3 dropPos)
        {
            if (AudioManager.Instance == null) return;

            var dropCtrl = GetComponent<ItemDropController>();
            ItemDefinition itemDef = null;
            if (dropCtrl == null || !dropCtrl.TryResolveDrop(itemId.ToString(), out itemDef, out _))
            {
                TryFindRegisteredItemPrefabById(itemId.ToString(), out itemDef, out _);
            }

            if (itemDef != null && itemDef.DropItemSound != null)
            {
                AudioManager.Instance.PlaySFX_3D(itemDef.DropItemSound, dropPos, 1f, AudioType.SFX);
            }
        }

        public void RequestThrowNetworkItem(string itemId, Vector3 origin, Quaternion rotation, Vector3 velocity, float cookedRemainingFuse = -1f)
        {
            if (!IsSpawned || string.IsNullOrWhiteSpace(itemId)) return;
            RequestThrowNetworkItemServerRpc(itemId, origin, rotation, velocity, cookedRemainingFuse);
        }

        [Rpc(SendTo.Server)]
        private void RequestThrowNetworkItemServerRpc(
            FixedString32Bytes itemId,
            Vector3 origin,
            Quaternion rotation,
            Vector3 velocity,
            float cookedRemainingFuse = -1f)
        {
            if (!CanPerformServerAction()) return;

            string idStr = itemId.ToString();
            ItemDefinition itemDef = null;
            GameObject prefab = null;

            var dropCtrl = GetComponent<ItemDropController>();
            if (dropCtrl == null || !dropCtrl.TryResolveDrop(idStr, out itemDef, out prefab))
            {
                TryFindRegisteredItemPrefabById(idStr, out itemDef, out prefab);
            }

            if (prefab == null || !IsRegisteredNetworkPrefab(prefab))
            {
                Debug.LogWarning($"[PlayerNetworkSync] Cannot network-throw item '{idStr}': prefab not registered in DefaultNetworkPrefabs.");
                return;
            }

            // Clamp throw origin, velocity, and optional cooked fuse on Server for anti-cheat safety.
            Vector3 safeOrigin = ClampOriginNearPlayer(origin, 2.5f);
            Vector3 safeVelocity = Vector3.ClampMagnitude(velocity, 35f);
            float safeCookedFuse = cookedRemainingFuse > 0f ? Mathf.Clamp(cookedRemainingFuse, 0.05f, 10f) : -1f;

            var throwCtrl = GetComponent<ItemThrowController>();
            if (throwCtrl != null)
            {
                throwCtrl.SpawnNetworkedProjectileOnServer(itemDef, prefab, safeOrigin, rotation, safeVelocity, safeCookedFuse);
            }
        }

        /// <summary>
        /// Requests server-authoritative detonation when a cooked bomb explodes in a player's hands.
        /// </summary>
        public void RequestDetonateHeldBomb(string bombPrefabName, Vector3 explosionPos, float damage, float radius)
        {
            if (!IsSpawned) return;
            RequestDetonateHeldBombServerRpc(bombPrefabName ?? string.Empty, explosionPos, damage, radius);
        }

        [Rpc(SendTo.Server)]
        private void RequestDetonateHeldBombServerRpc(
            FixedString64Bytes bombPrefabName,
            Vector3 explosionPos,
            float damage,
            float radius)
        {
            if (!CanPerformServerAction()) return;
            if (Time.time < nextServerBombActionTime) return;
            nextServerBombActionTime = Time.time + 0.5f;

            GameObject prefab = FindRegisteredPrefabByName(bombPrefabName.ToString());
            ResolveAuthoritativeBombStats(prefab, damage, radius, out float safeDamage, out float safeRadius);

            // Compute explosion center near the authoritative player position to prevent spoofing.
            Vector3 serverCenter = (transform.position + Vector3.up * 1.2f);
            if ((explosionPos - serverCenter).sqrMagnitude <= 4f)
            {
                serverCenter = explosionPos;
            }

            Collider[] hits = Physics.OverlapSphere(serverCenter, safeRadius);
            HashSet<HealthComponent> damagedTargets = new HashSet<HealthComponent>();

            for (int i = 0; i < hits.Length; i++)
            {
                HealthComponent hc = hits[i].GetComponentInParent<HealthComponent>();
                if (hc != null && !hc.IsDead && damagedTargets.Add(hc))
                {
                    hc.TakeDamage(safeDamage, gameObject);
                }
            }

            // Include remote networked players whose solid CharacterController is disabled on Server.
            ThrowableBomb.ApplyExplosionDamageToActivePlayers(
                serverCenter,
                safeRadius,
                safeDamage,
                ~0,
                gameObject,
                damagedTargets);

            // Ensure the bomb holder always takes damage even if colliders were excluded.
            if (playerHealth != null && !playerHealth.IsDead && damagedTargets.Add(playerHealth))
            {
                playerHealth.TakeDamage(safeDamage, gameObject);
            }

            PlayHeldBombExplosionClientRpc(bombPrefabName, serverCenter);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void PlayHeldBombExplosionClientRpc(FixedString64Bytes bombPrefabName, Vector3 explosionPos)
        {
            GameObject prefab = FindRegisteredPrefabByName(bombPrefabName.ToString());
            ThrowableBomb tb = prefab != null ? prefab.GetComponent<ThrowableBomb>() : null;
            if (tb == null) return;

            if (tb.ExplosionVFXPrefab != null)
            {
                GameObject vfx = Instantiate(tb.ExplosionVFXPrefab, explosionPos, Quaternion.identity);
                Destroy(vfx, 2.5f);
            }

            if (tb.ExplosionClip != null)
            {
                TER.EnemyAI.Base.EnemyBase.PlayClipAtPoint3D(tb.ExplosionClip, explosionPos, 1f, minDistance: 4f, maxDistance: 32f);
            }

            TER.PlayerSystems.CameraShakeController.Instance?.PlayExplosionShake(explosionPos, tb.DamageRadius, tb.ExplosionDamage);
        }

        private static GameObject FindRegisteredPrefabByName(string prefabName)
        {
            if (string.IsNullOrEmpty(prefabName))
                return null;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.NetworkConfig?.Prefabs != null)
            {
                var list = NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Prefab != null && list[i].Prefab.name == prefabName)
                        return list[i].Prefab;
                }
            }

            return Resources.Load<GameObject>(prefabName);
        }
    }
}