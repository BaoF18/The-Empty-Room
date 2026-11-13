using System;
using System.Collections.Generic;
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
    /// Chế độ Khán giả (Spectator) cho người chơi đã chết hẳn (GDD Mục 3):
    /// - Chuyển Camera sang góc nhìn đồng đội.
    /// - Phím 1, 2, 3, 4 hoặc click UI để chuyển góc nhìn tương ứng.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerSpectatorController : NetworkBehaviour
    {
        public static PlayerSpectatorController LocalSpectator { get; private set; }
        public static event Action OnSpectatorChanged;

        private bool isSpectating;
        private ulong currentTargetClientId = ulong.MaxValue;
        private Camera activeSpectateCam;
        private AudioListener activeSpectateListener;

        private PlayerCameraController ownCameraController;
        private PlayerVisibilityController ownVisibility;

        public bool IsSpectating => isSpectating;
        public ulong CurrentTargetClientId => currentTargetClientId;

        private void Awake()
        {
            ownCameraController = GetComponent<PlayerCameraController>();
            ownVisibility = GetComponent<PlayerVisibilityController>();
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

            // Nếu đồng đội đang xem vừa thoát hoặc vừa chết hẳn -> tự chuyển sang người còn sống khác
            if (!IsTargetValidForSpectate(currentTargetClientId))
            {
                SwitchToFirstAvailableTeammate();
            }
        }

        public void EnterSpectatorMode()
        {
            if (!IsOwner || isSpectating)
                return;

            isSpectating = true;
            if (ownCameraController != null)
                ownCameraController.enabled = false;

            SwitchToFirstAvailableTeammate();
            OnSpectatorChanged?.Invoke();
        }

        public void ExitSpectatorMode()
        {
            if (!isSpectating)
                return;

            isSpectating = false;
            ClearCurrentSpectateCamera();
            currentTargetClientId = ulong.MaxValue;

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

            ClearCurrentSpectateCamera();
            currentTargetClientId = ulong.MaxValue;
            OnSpectatorChanged?.Invoke();
        }

        private void AttachToPlayer(PlayerVisibilityController target)
        {
            if (target == null)
                return;

            ClearCurrentSpectateCamera();

            // Tắt camera & listener của chính mình
            Camera ownCam = GetComponentInChildren<Camera>(true);
            AudioListener ownListener = GetComponentInChildren<AudioListener>(true);
            if (ownCam != null) ownCam.enabled = false;
            if (ownListener != null) ownListener.enabled = false;

            Camera targetCam = target.GetComponentInChildren<Camera>(true);
            AudioListener targetListener = target.GetComponentInChildren<AudioListener>(true);

            if (targetCam != null)
            {
                targetCam.gameObject.SetActive(true);
                targetCam.enabled = true;
                activeSpectateCam = targetCam;
            }

            if (targetListener != null)
            {
                targetListener.enabled = true;
                activeSpectateListener = targetListener;
            }

            currentTargetClientId = target.OwnerClientId;
            OnSpectatorChanged?.Invoke();
        }

        private void ClearCurrentSpectateCamera()
        {
            if (activeSpectateCam != null && activeSpectateCam.transform.root != transform)
            {
                activeSpectateCam.enabled = false;
            }
            if (activeSpectateListener != null && activeSpectateListener.transform.root != transform)
            {
                activeSpectateListener.enabled = false;
            }

            activeSpectateCam = null;
            activeSpectateListener = null;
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
                    BleedOutRemaining = survival != null ? survival.BleedOutRemaining.Value : 40f,
                    IsLocal = p.IsOwner,
                    IsBeingSpectated = p.OwnerClientId == spectateTarget
                });
            }

            return result;
        }
    }
}

