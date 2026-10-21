using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using TER.Player.Core;
using TER.Player.Input;
using TER.Player.Visibility;
using TER.TDKHOA.Items;
using TER.Flashlight;
using TER.Items;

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

        [Header("Cấu hình Tối ưu Mạng")]
        [SerializeField] private float syncInterval = 0.05f; // 20 ticks/giây
        [SerializeField] private float remoteLerpSpeed = 15f;

        private PlayerVisibilityController visibility;
        private PlayerMovementController movement;
        private PlayerInputReader inputReader;
        private Animator animator;
        private Camera playerCam;
        private HeldItemController heldItemController;
        private FlashlightController flashlightController;
        private RadarSystem radarSystem;

        private float syncTimer;
        private readonly int speedHash = Animator.StringToHash("Speed");
        private readonly int groundedHash = Animator.StringToHash("IsGrounded");
        private readonly int crouchHash = Animator.StringToHash("IsCrouching");
        private readonly int jumpHash = Animator.StringToHash("Jump");
        private readonly int backwardHash = Animator.StringToHash("IsMovingBackward");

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
        }

        public override void OnNetworkSpawn()
        {
            if (IsOwner)
            {
                if (inputReader != null)
                {
                    inputReader.OnJumpPressed += OnLocalJump;
                }
            }
            else
            {
                netEquipment.OnValueChanged += OnEquipmentChanged;
                ApplyEquipmentToRemote(netEquipment.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsOwner && inputReader != null)
            {
                inputReader.OnJumpPressed -= OnLocalJump;
            }
            else
            {
                netEquipment.OnValueChanged -= OnEquipmentChanged;
            }
        }

        private void Update()
        {
            if (!IsSpawned) return;

            // Khi đang đứng ở Sảnh chờ thì giữ nguyên vị trí xếp hàng
            if (visibility != null && visibility.isInLobby) return;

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
            EquipmentSyncData currentEquip = new EquipmentSyncData
            {
                HeldItemId = heldItemController != null ? heldItemController.DisplayedItemId : string.Empty,
                FlashlightOn = flashlightController != null && flashlightController.IsOn,
                RadarOn = radarSystem != null && radarSystem.IsRadarActive
            };

            if (!currentEquip.Equals(netEquipment.Value))
            {
                netEquipment.Value = currentEquip;
            }

            // Kiểm tra Chuyển động theo nhịp 20Hz
            syncTimer += Time.deltaTime;
            if (syncTimer < syncInterval) return;
            syncTimer = 0f;

            float pitch = playerCam != null ? NormalizeAngle(playerCam.transform.localEulerAngles.x) : 0f;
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

            // Nội suy Vị trí & Góc xoay thân
            transform.position = Vector3.Lerp(transform.position, state.Position, Time.deltaTime * remoteLerpSpeed);
            float smoothedYaw = Mathf.LerpAngle(transform.eulerAngles.y, state.Yaw, Time.deltaTime * remoteLerpSpeed);
            transform.rotation = Quaternion.Euler(0f, smoothedYaw, 0f);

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
                float targetSpeed = state.AnimSpeedTier;
                float currentAnimSpeed = animator.GetFloat(speedHash);
                animator.SetFloat(speedHash, Mathf.Lerp(currentAnimSpeed, targetSpeed, Time.deltaTime * 10f));

                bool isGrounded = (state.StateFlags & (1 << 0)) != 0;
                bool isCrouching = (state.StateFlags & (1 << 1)) != 0;
                bool isBackward = (state.StateFlags & (1 << 2)) != 0;

                animator.SetBool(groundedHash, isGrounded);
                animator.SetBool(crouchHash, isCrouching);
                animator.SetBool(backwardHash, isBackward);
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

        public void NotifyItemPickedUp(string itemId, Vector3 worldPos)
        {
            if (!IsSpawned) return;
            SyncItemPickupServerRpc(itemId, worldPos);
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
    }
}