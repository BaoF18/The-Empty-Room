using System;
using System.Collections.Generic;
using TER.Combat;
using TER.Player.Core;
using TER.Player.Visibility;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TER.Player.Survival
{
    public struct PlayerSlotSnapshot
    {
        public int SlotIndex;
        public ulong ClientId;
        public string DisplayName;
        public SurvivalStatus Status;
        public float BleedOutRemaining;
        public bool IsLocal;
        public bool IsBeingSpectated;
    }

    /// <summary>
    /// Người đã chết xem bằng camera của mình, copy vị trí và hướng nhìn đã sync của đồng đội
    /// (Alive hoặc Downed). Phím 1–4 hoặc click slot. Hết người thì đứng yên tại chỗ chết.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)]
    public class PlayerSpectatorController : NetworkBehaviour
    {
        public static PlayerSpectatorController LocalSpectator { get; private set; }
        public static event Action OnSpectatorChanged;

        private bool isSpectating;
        private ulong currentTargetClientId = ulong.MaxValue;
        private Transform followCam;
        private PlayerVisibilityController followVisibility;

        private PlayerCameraController ownCameraController;
        private PlayerVisibilityController ownVisibility;
        private Camera ownCam;
        private Vector3 ownCamLocalPos;
        private Quaternion ownCamLocalRot;
        private bool ownCamPoseStored;

        public bool IsSpectating => isSpectating;
        public ulong CurrentTargetClientId => currentTargetClientId;

        private void Awake()
        {
            ownCameraController = GetComponent<PlayerCameraController>();
            ownVisibility = GetComponent<PlayerVisibilityController>();
            CacheOwnCamera();
        }

        public override void OnNetworkSpawn()
        {
            if (IsOwner)
                LocalSpectator = this;
        }

        public override void OnNetworkDespawn()
        {
            if (isSpectating)
                ExitSpectatorMode();

            if (LocalSpectator == this)
                LocalSpectator = null;
        }

        private void Update()
        {
            if (!IsOwner || !isSpectating)
                return;

            // Đọc phím 1, 2, 3, 4 để chuyển trực tiếp góc nhìn theo GDD Mục 3
            Keyboard kb = Keyboard.current;
            if (kb != null && !PlayerInteractionLock.IsBusy)
            {
                if (kb.digit1Key.wasPressedThisFrame) SpectateSlot(0);
                else if (kb.digit2Key.wasPressedThisFrame) SpectateSlot(1);
                else if (kb.digit3Key.wasPressedThisFrame) SpectateSlot(2);
                else if (kb.digit4Key.wasPressedThisFrame) SpectateSlot(3);
            }

            // Nếu đồng đội đang xem vừa thoát hoặc vừa chết hẳn -> tự chuyển sang người còn lại
            if (!IsTargetValidForSpectate(currentTargetClientId))
                SwitchToFirstAvailableTeammate();
        }

        private void LateUpdate()
        {
            if (!IsOwner || !isSpectating)
                return;

            if (ownCameraController != null)
                ownCameraController.enabled = false;

            if (followVisibility != null)
                followVisibility.SetSpectatorFirstPerson(true);

            if (followCam == null || ownCam == null)
                return;

            ownCam.transform.SetPositionAndRotation(followCam.position, followCam.rotation);
        }

        public void EnterSpectatorMode()
        {
            if (!IsOwner || isSpectating)
                return;

            isSpectating = true;
            CacheOwnCamera();
            if (ownCameraController != null)
                ownCameraController.enabled = false;

            EnableOwnCamera();
            SwitchToFirstAvailableTeammate();
            OnSpectatorChanged?.Invoke();
        }

        public void ExitSpectatorMode()
        {
            if (!isSpectating)
                return;

            isSpectating = false;
            ReleaseFollowTarget();
            currentTargetClientId = ulong.MaxValue;
            RestoreOwnCameraPose();

            if (ownCameraController != null && !IsModalPhase())
                ownCameraController.enabled = true;

            if (ownVisibility != null)
                ownVisibility.ApplyVisibility();

            OnSpectatorChanged?.Invoke();
        }

        public void SpectateSlot(int slotIndex)
        {
            if (!IsOwner || !isSpectating)
                return;

            List<PlayerVisibilityController> sorted = GetSortedPlayers();
            if (slotIndex < 0 || slotIndex >= sorted.Count)
                return;

            PlayerVisibilityController target = sorted[slotIndex];
            if (target == null || target.gameObject == gameObject)
                return;

            var survival = target.GetComponent<PlayerSurvivalState>();
            if (survival != null && survival.IsCompletelyDead)
                return;

            AttachToPlayer(target);
        }

        private void SwitchToFirstAvailableTeammate()
        {
            List<PlayerVisibilityController> sorted = GetSortedPlayers();
            for (int i = 0; i < sorted.Count; i++)
            {
                var p = sorted[i];
                if (p == null || p.gameObject == gameObject)
                    continue;

                var survival = p.GetComponent<PlayerSurvivalState>();
                if (survival == null || !survival.IsCompletelyDead)
                {
                    AttachToPlayer(p);
                    return;
                }
            }

            if (followCam == null && currentTargetClientId == ulong.MaxValue)
                return;

            ReleaseFollowTarget();
            RestoreOwnCameraPose();
            currentTargetClientId = ulong.MaxValue;
            OnSpectatorChanged?.Invoke();
        }

        private void AttachToPlayer(PlayerVisibilityController target)
        {
            if (target == null)
                return;

            ReleaseFollowTarget();
            CacheOwnCamera();
            EnableOwnCamera();

            Camera targetCam = target.ViewCamera;
            followCam = targetCam != null ? targetCam.transform : null;
            followVisibility = target;
            followVisibility.SetSpectatorFirstPerson(true);

            currentTargetClientId = target.OwnerClientId;
            OnSpectatorChanged?.Invoke();
        }

        private void ReleaseFollowTarget()
        {
            if (followVisibility != null)
                followVisibility.SetSpectatorFirstPerson(false);

            followVisibility = null;
            followCam = null;
        }

        private void CacheOwnCamera()
        {
            if (ownCam == null && ownVisibility != null)
                ownCam = ownVisibility.ViewCamera;
            if (ownCam == null)
                ownCam = GetComponentInChildren<Camera>(true);

            if (ownCam == null || ownCamPoseStored)
                return;

            ownCamLocalPos = ownCam.transform.localPosition;
            ownCamLocalRot = ownCam.transform.localRotation;
            ownCamPoseStored = true;
        }

        private void EnableOwnCamera()
        {
            CacheOwnCamera();
            if (ownCam == null)
                return;

            ownCam.gameObject.SetActive(true);
            ownCam.enabled = true;

            AudioListener listener = ownCam.GetComponent<AudioListener>();
            if (listener == null)
                listener = GetComponentInChildren<AudioListener>(true);
            if (listener != null)
                listener.enabled = true;
        }

        private void RestoreOwnCameraPose()
        {
            EnableOwnCamera();
            if (ownCam == null || !ownCamPoseStored)
                return;

            ownCam.transform.SetLocalPositionAndRotation(ownCamLocalPos, ownCamLocalRot);
        }

        static bool IsModalPhase()
        {
            CombatFloorDirector director = CombatFloorDirector.Instance;
            if (director == null || !director.IsSpawned)
                return false;

            CombatPhase phase = director.phase.Value;
            return phase == CombatPhase.Briefing || phase == CombatPhase.GameOver || phase == CombatPhase.Victory;
        }

        private bool IsTargetValidForSpectate(ulong clientId)
        {
            if (clientId == ulong.MaxValue)
                return false;

            var list = PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p == null || p.OwnerClientId != clientId || p.gameObject == gameObject)
                    continue;

                var survival = p.GetComponent<PlayerSurvivalState>();
                return survival == null || !survival.IsCompletelyDead;
            }

            return false;
        }

        public static List<PlayerVisibilityController> GetSortedPlayers()
        {
            var sorted = new List<PlayerVisibilityController>(PlayerVisibilityController.ActivePlayers);
            sorted.RemoveAll(p => p == null);
            sorted.Sort((a, b) => a.OwnerClientId.CompareTo(b.OwnerClientId));
            return sorted;
        }

        public static List<PlayerSlotSnapshot> GetPlayerSnapshots()
        {
            var result = new List<PlayerSlotSnapshot>(4);
            var sorted = GetSortedPlayers();

            ulong spectateTarget = LocalSpectator != null && LocalSpectator.IsSpectating
                ? LocalSpectator.CurrentTargetClientId
                : ulong.MaxValue;

            for (int i = 0; i < sorted.Count && i < 4; i++)
            {
                var p = sorted[i];
                var survival = p.GetComponent<PlayerSurvivalState>();
                var voiceSync = p.GetComponent<PlayerVoiceSync>();

                string name = voiceSync != null && !string.IsNullOrEmpty(voiceSync.networkPlayerName.Value.ToString())
                    ? voiceSync.networkPlayerName.Value.ToString()
                    : $"Player {p.OwnerClientId + 1}";

                result.Add(new PlayerSlotSnapshot
                {
                    SlotIndex = i,
                    ClientId = p.OwnerClientId,
                    DisplayName = name,
                    Status = survival != null ? survival.CurrentStatus : SurvivalStatus.Alive,
                    BleedOutRemaining = survival != null ? survival.DisplayedBleedRemaining : 40f,
                    IsLocal = p.IsOwner,
                    IsBeingSpectated = p.OwnerClientId == spectateTarget
                });
            }

            return result;
        }
    }
}

