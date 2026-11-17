using System;
using TER.Combat;
using TER.Interaction;
using TER.Player.Core;
using TER.Player.Systems;
using TER.Player.Visibility;
using Unity.Netcode;
using UnityEngine;

namespace TER.Player.Survival
{
    public enum SurvivalStatus : byte
    {
        Alive = 0,
        Downed = 1,
        Dead = 2
    }

    /// <summary>
    /// Quản lý vòng đời Sinh tồn của Player trong Multiplayer (GDD Mục 3):
    /// Alive -> HP <= 0 -> Downed (Bò, khóa item, 40s đếm ngược) -> Dead (Spectator).
    /// Đồng đội có thể tiếp cận nhấn E để hồi sinh vô hạn lần.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerSurvivalState : NetworkBehaviour, IInteractable
    {
        [Header("Survival Settings (GDD Mục 3)")]
        [SerializeField] private float bleedOutDuration = 40f;
        [SerializeField] private float reviveHealth = 50f;
        [SerializeField] private float maxReviveDistance = 5f;
        [SerializeField] private string revivePrompt = "Nhấn E — Hồi sinh đồng đội";

        public NetworkVariable<SurvivalStatus> Status = new NetworkVariable<SurvivalStatus>(
            SurvivalStatus.Alive,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> BleedOutRemaining = new NetworkVariable<float>(
            40f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public static event Action OnAnySurvivalStateChanged;

        private HealthComponent healthComponent;
        private PlayerMovementController movementController;
        private PlayerVisibilityController visibilityController;
        private PlayerItemConsumer itemConsumer;
        private PlayerSpectatorController spectatorController;
        private CharacterController characterController;

        public SurvivalStatus CurrentStatus => Status.Value;
        public bool IsAlive => Status.Value == SurvivalStatus.Alive;
        public bool IsDowned => Status.Value == SurvivalStatus.Downed;
        public bool IsCompletelyDead => Status.Value == SurvivalStatus.Dead;

        public string Prompt => revivePrompt;

        private void Awake()
        {
            healthComponent = GetComponent<HealthComponent>();
            movementController = GetComponent<PlayerMovementController>();
            visibilityController = GetComponent<PlayerVisibilityController>();
            itemConsumer = GetComponent<PlayerItemConsumer>();
            spectatorController = GetComponent<PlayerSpectatorController>();
            characterController = GetComponent<CharacterController>();
        }

        public override void OnNetworkSpawn()
        {
            if (healthComponent != null)
            {
                healthComponent.interceptDeathWithDowned = true;
                healthComponent.OnBeforeDeath += HandleBeforeDeath;
            }

            Status.OnValueChanged += HandleStatusChanged;
            BleedOutRemaining.OnValueChanged += HandleTimerChanged;

            if (IsServer)
            {
                Status.Value = SurvivalStatus.Alive;
                BleedOutRemaining.Value = bleedOutDuration;
            }

            ApplyStatusLocally(Status.Value);
            OnAnySurvivalStateChanged?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            if (healthComponent != null)
            {
                healthComponent.OnBeforeDeath -= HandleBeforeDeath;
                healthComponent.interceptDeathWithDowned = false;
            }

            Status.OnValueChanged -= HandleStatusChanged;
            BleedOutRemaining.OnValueChanged -= HandleTimerChanged;

            if (IsServer)
            {
                CombatFloorDirector.Instance?.CheckWipeOutOnServer();
            }

            OnAnySurvivalStateChanged?.Invoke();
        }

        private void Update()
        {
            if (!IsServer || !IsSpawned)
                return;

            if (Status.Value != SurvivalStatus.Downed)
                return;

            // Khi đang ở Briefing hoặc đã kết thúc trận thì tạm dừng đếm ngược
            if (CombatFloorDirector.Instance != null &&
                CombatFloorDirector.Instance.phase.Value != CombatPhase.Combat &&
                CombatFloorDirector.Instance.phase.Value != CombatPhase.GoToElevator)
                return;

            float next = Mathf.Max(0f, BleedOutRemaining.Value - Time.deltaTime);
            if (Mathf.Abs(next - BleedOutRemaining.Value) >= 0.1f || next <= 0f)
            {
                BleedOutRemaining.Value = next;
            }

            if (next <= 0f)
            {
                TransitionToDeadOnServer();
            }
        }

        private bool HandleBeforeDeath()
        {
            if (!IsSpawned)
                return false;

            if (Status.Value == SurvivalStatus.Alive)
            {
                if (IsServer)
                {
                    TransitionToDownedOnServer();
                }
                else if (IsOwner)
                {
                    RequestDownedServerRpc();
                }
            }

            // Luôn trả về true để HealthComponent không tự Die() trước khi hết 40s
            return true;
        }

        [ServerRpc]
        private void RequestDownedServerRpc()
        {
            if (Status.Value == SurvivalStatus.Alive)
            {
                TransitionToDownedOnServer();
            }
        }

        private void TransitionToDownedOnServer()
        {
            if (!IsServer || Status.Value != SurvivalStatus.Alive)
                return;

            BleedOutRemaining.Value = bleedOutDuration;
            Status.Value = SurvivalStatus.Downed;
            CombatFloorDirector.Instance?.CheckWipeOutOnServer();
        }

        private void TransitionToDeadOnServer()
        {
            if (!IsServer || Status.Value == SurvivalStatus.Dead)
                return;

            Status.Value = SurvivalStatus.Dead;
            healthComponent?.ForceSetDeadState();
            CombatFloorDirector.Instance?.CheckWipeOutOnServer();
        }

        public void ResetSurvivalOnServer()
        {
            if (!IsServer || !IsSpawned)
                return;

            BleedOutRemaining.Value = bleedOutDuration;
            Status.Value = SurvivalStatus.Alive;
            healthComponent?.ResetHealth();
        }

        public bool CanInteract(InteractionContext context)
        {
            if (!IsSpawned || Status.Value != SurvivalStatus.Downed)
                return false;

            if (context == null || context.Player == null || context.Player == gameObject)
                return false;

            var reviverSurvival = context.Player.GetComponent<PlayerSurvivalState>();
            if (reviverSurvival != null && !reviverSurvival.IsAlive)
                return false;

            return true;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context))
                return;

            RequestReviveServerRpc();
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestReviveServerRpc(ServerRpcParams rpcParams = default)
        {
            if (Status.Value != SurvivalStatus.Downed)
                return;

            ulong reviverId = rpcParams.Receive.SenderClientId;
            if (!NetworkManager.ConnectedClients.TryGetValue(reviverId, out var reviverClient) ||
                reviverClient.PlayerObject == null)
                return;

            var reviverSurvival = reviverClient.PlayerObject.GetComponent<PlayerSurvivalState>();
            if (reviverSurvival != null && !reviverSurvival.IsAlive)
                return;

            float dist = Vector3.Distance(reviverClient.PlayerObject.transform.position, transform.position);
            if (dist > maxReviveDistance)
                return;

            // Hồi sinh vô hạn lần
            BleedOutRemaining.Value = bleedOutDuration;
            Status.Value = SurvivalStatus.Alive;
            healthComponent?.ReviveWithHealth(reviveHealth);
        }

        private void HandleStatusChanged(SurvivalStatus previous, SurvivalStatus next)
        {
            ApplyStatusLocally(next);
            OnAnySurvivalStateChanged?.Invoke();
        }

        private void HandleTimerChanged(float previous, float next)
        {
            OnAnySurvivalStateChanged?.Invoke();
        }

        private void ApplyStatusLocally(SurvivalStatus current)
        {
            bool inLobby = visibilityController != null && visibilityController.isInLobby;

            if (current == SurvivalStatus.Alive)
            {
                if (movementController != null)
                    movementController.SetDowned(false);

                if (IsOwner && spectatorController != null)
                    spectatorController.ExitSpectatorMode();

                visibilityController?.ApplyVisibility();
                return;
            }

            if (current == SurvivalStatus.Downed)
            {
                if (movementController != null)
                    movementController.SetDowned(true);

                if (itemConsumer != null)
                    itemConsumer.InterruptConsumption();

                var melee = GetComponent<PlayerMeleeAttack>();
                if (melee != null) melee.enabled = false;

                var interactor = GetComponent<PlayerInteractor>();
                if (interactor != null) interactor.enabled = false;

                return;
            }

            // SurvivalStatus.Dead
            if (current == SurvivalStatus.Dead)
            {
                healthComponent?.ForceSetDeadState();

                if (movementController != null)
                {
                    movementController.SetDowned(false);
                    movementController.enabled = false;
                }

                if (characterController != null)
                    characterController.enabled = false;

                var melee = GetComponent<PlayerMeleeAttack>();
                if (melee != null) melee.enabled = false;

                var interactor = GetComponent<PlayerInteractor>();
                if (interactor != null) interactor.enabled = false;

                var dropCtrl = GetComponent<TER.TDKHOA.Items.ItemDropController>();
                if (dropCtrl != null) dropCtrl.enabled = false;

                // Ẩn toàn bộ renderer thân nhân vật đã chết
                Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null) renderers[i].enabled = false;
                }

                if (IsOwner && !inLobby && spectatorController != null)
                {
                    spectatorController.EnterSpectatorMode();
                }
            }
        }
    }
}

