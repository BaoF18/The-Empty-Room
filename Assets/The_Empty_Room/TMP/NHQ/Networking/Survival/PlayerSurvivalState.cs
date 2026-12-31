using System;
using System.Collections.Generic;
using TER.Combat;
using TER.Interaction;
using TER.Items;
using TER.Player.Core;
using TER.Player.Systems;
using TER.Player.Visibility;
using TER.TDKHOA.Items;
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
    /// Alive -> HP về 0 -> Downed (bò, 40 giây) -> Dead (xem camera đồng đội).
    /// Đồng đội giữ E 3 giây trong tầm 3 m để cứu, không giới hạn lần. Sát thương lúc gục bị bỏ qua.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerSurvivalState : NetworkBehaviour, IInteractable
    {
        [Header("Survival Settings")]
        [SerializeField] private float bleedOutDuration = 40f;
        [SerializeField] private float reviveHealth = 50f;
        [SerializeField] private float maxReviveDistance = 3f;
        [SerializeField] private float reviveHoldDuration = 3f;
        [SerializeField] private string revivePrompt = "Giữ E — Hồi sinh đồng đội";

        const float ReviveBodySlack = 1f;
        const float BleedWriteInterval = 0.1f;

        public NetworkVariable<SurvivalStatus> Status = new NetworkVariable<SurvivalStatus>(
            SurvivalStatus.Alive,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> BleedOutRemaining = new NetworkVariable<float>(
            40f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> ReviveProgress = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public static event Action OnAnySurvivalStateChanged;

        readonly Dictionary<ulong, float> reviveHolds = new Dictionary<ulong, float>();
        readonly List<ulong> reviveHoldIds = new List<ulong>();
        readonly List<Renderer> hiddenByDeath = new List<Renderer>();

        HealthComponent healthComponent;
        PlayerMovementController movementController;
        PlayerVisibilityController visibilityController;
        PlayerItemConsumer itemConsumer;
        PlayerSpectatorController spectatorController;
        CharacterController characterController;
        TER.TDKHOA.Items.Inventory hotbarInventory;
        HeldItemController heldItemController;
        CapsuleCollider reviveTrigger;
        float bleedAccum;
        float bleedAnchor;
        float bleedAnchorTime;
        bool bleedAnchorReady;

        public SurvivalStatus CurrentStatus => Status.Value;
        public bool IsAlive => Status.Value == SurvivalStatus.Alive;
        public bool IsDowned => Status.Value == SurvivalStatus.Downed;
        public bool IsCompletelyDead => Status.Value == SurvivalStatus.Dead;
        public float ReviveHealth => reviveHealth;
        public float ReviveHoldDuration => reviveHoldDuration;
        public float MaxReviveDistance => maxReviveDistance;
        public float MaxServerReviveDistance => maxReviveDistance + ReviveBodySlack;

        public bool IsReviveHoldComplete(float holdSeconds) => holdSeconds >= reviveHoldDuration;
        public bool IsReviveDistanceValid(float distance) => distance >= 0f && distance <= maxReviveDistance + ReviveBodySlack;

        public string Prompt => revivePrompt;

        /// <summary>
        /// Số giây để vẽ HUD. Đếm tiếp từ mốc server vừa gửi. Không dùng số này để chuyển Dead.
        /// </summary>
        public float DisplayedBleedRemaining
        {
            get
            {
                if (!bleedAnchorReady || Status.Value != SurvivalStatus.Downed)
                    return BleedOutRemaining.Value;

                return Mathf.Max(0f, bleedAnchor - (Time.time - bleedAnchorTime));
            }
        }

        void Awake()
        {
            healthComponent = GetComponent<HealthComponent>();
            movementController = GetComponent<PlayerMovementController>();
            visibilityController = GetComponent<PlayerVisibilityController>();
            itemConsumer = GetComponent<PlayerItemConsumer>();
            spectatorController = GetComponent<PlayerSpectatorController>();
            characterController = GetComponent<CharacterController>();
            hotbarInventory = GetComponent<TER.TDKHOA.Items.Inventory>();
            heldItemController = GetComponent<HeldItemController>();

            // Arm downed interception early in multiplayer so first-frame hits cannot bypass Downed state.
            if (healthComponent != null && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                healthComponent.interceptDeathWithDowned = true;
            }

            EnsureReviveTrigger();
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
                SetBleedFullOnServer();
                ReviveProgress.Value = 0f;
            }

            NoteBleedSample(BleedOutRemaining.Value);

            ApplyStatusLocally(Status.Value);
            OnAnySurvivalStateChanged?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            if (healthComponent != null)
            {
                healthComponent.OnBeforeDeath -= HandleBeforeDeath;
                healthComponent.interceptDeathWithDowned = false;
                healthComponent.ignoreFurtherDamage = false;
            }

            Status.OnValueChanged -= HandleStatusChanged;
            BleedOutRemaining.OnValueChanged -= HandleTimerChanged;

            if (IsServer)
            {
                ClearReviveHolds();
                CombatFloorDirector.Instance?.CheckWipeOutOnServer(OwnerClientId);
            }

            OnAnySurvivalStateChanged?.Invoke();
        }

        void Update()
        {
            if (!IsServer || !IsSpawned || Status.Value != SurvivalStatus.Downed)
                return;

            // Process revive progress before bleed-out so frame-exact revives win and never race against 0s death.
            TickReviveHolds();
            if (Status.Value != SurvivalStatus.Downed)
                return;

            // Pause bleed-out countdown while at least one valid teammate is actively holding E to revive.
            if (reviveHolds.Count == 0)
                TickBleedOut();
        }

        void TickBleedOut()
        {
            if (CombatFloorDirector.Instance != null &&
                CombatFloorDirector.Instance.phase.Value != CombatPhase.Combat &&
                CombatFloorDirector.Instance.phase.Value != CombatPhase.GoToElevator)
                return;

            bleedAccum += Time.deltaTime;
            float remaining = BleedOutRemaining.Value;
            bool intervalElapsed = bleedAccum >= BleedWriteInterval;
            bool timeUp = remaining - bleedAccum <= 0f;
            if (!intervalElapsed && !timeUp)
                return;

            float next = Mathf.Max(0f, remaining - bleedAccum);
            bleedAccum = 0f;
            BleedOutRemaining.Value = next;

            if (next <= 0f)
                TransitionToDeadOnServer();
        }

        void SetBleedFullOnServer()
        {
            bleedAccum = 0f;
            BleedOutRemaining.Value = bleedOutDuration;
        }

        void TickReviveHolds()
        {
            if (Status.Value != SurvivalStatus.Downed || reviveHolds.Count == 0)
                return;

            reviveHoldIds.Clear();
            foreach (KeyValuePair<ulong, float> pair in reviveHolds)
                reviveHoldIds.Add(pair.Key);

            for (int i = 0; i < reviveHoldIds.Count; i++)
            {
                ulong reviverId = reviveHoldIds[i];
                if (!reviveHolds.ContainsKey(reviverId))
                    continue;

                if (!TryGetValidReviver(reviverId, out PlayerSurvivalState reviver))
                {
                    reviveHolds.Remove(reviverId);
                    SetHoldProgress(reviverId, 0f);
                    continue;
                }

                float next = reviveHolds[reviverId] + Time.deltaTime;
                if (IsReviveHoldComplete(next))
                {
                    CompleteReviveOnServer();
                    return;
                }

                reviveHolds[reviverId] = next;
                reviver.SetReviveProgressOnServer(next / reviveHoldDuration);
            }
        }

        bool HandleBeforeDeath()
        {
            if (!IsSpawned)
                return false;

            if (Status.Value == SurvivalStatus.Downed || Status.Value == SurvivalStatus.Dead)
                return true;

            if (Status.Value == SurvivalStatus.Alive)
            {
                if (IsServer)
                    TransitionToDownedOnServer();
                else if (IsOwner)
                    RequestDownedServerRpc();
            }

            return true;
        }

        [ServerRpc]
        void RequestDownedServerRpc()
        {
            // Server validates health is actually depleted before transitioning to Downed.
            if (Status.Value == SurvivalStatus.Alive &&
                healthComponent != null &&
                healthComponent.CurrentHealth <= 0f)
            {
                TransitionToDownedOnServer();
            }
        }

        void TransitionToDownedOnServer()
        {
            if (!IsServer || Status.Value != SurvivalStatus.Alive)
                return;

            if (healthComponent != null)
                healthComponent.ignoreFurtherDamage = true;

            ClearReviveHolds();
            SetBleedFullOnServer();
            Status.Value = SurvivalStatus.Downed;
            CombatFloorDirector.Instance?.CheckWipeOutOnServer();
        }

        void TransitionToDeadOnServer()
        {
            if (!IsServer || Status.Value == SurvivalStatus.Dead)
                return;

            ClearReviveHolds();
            bleedAccum = 0f;
            if (healthComponent != null)
                healthComponent.ignoreFurtherDamage = true;

            Status.Value = SurvivalStatus.Dead;
            healthComponent?.ForceSetDeadState();
            CombatFloorDirector.Instance?.CheckWipeOutOnServer();
        }

        public void ResetSurvivalOnServer()
        {
            if (!IsServer || !IsSpawned)
                return;

            ClearReviveHolds();
            SetReviveProgressOnServer(0f);
            SetBleedFullOnServer();

            if (healthComponent != null)
                healthComponent.ignoreFurtherDamage = false;

            healthComponent?.ResetHealth();

            if (Status.Value != SurvivalStatus.Alive)
                Status.Value = SurvivalStatus.Alive;
            else
                ApplyStatusLocally(SurvivalStatus.Alive);
        }

        /// <summary>
        /// Standing presentation for the lobby. Does not change the networked status by itself.
        /// </summary>
        public void PresentAliveForLobby()
        {
            if (healthComponent != null)
                healthComponent.ignoreFurtherDamage = false;

            movementController?.SetDowned(false);
            RestoreHiddenRenderers();

            if (characterController != null && !characterController.enabled)
                characterController.enabled = true;

            if (IsOwner && spectatorController != null)
                spectatorController.ExitSpectatorMode();
        }

        public bool CanInteract(InteractionContext context)
        {
            if (!IsSpawned || Status.Value != SurvivalStatus.Downed)
                return false;

            if (context == null || context.Player == null || context.Player == gameObject)
                return false;

            PlayerSurvivalState reviverSurvival = context.Player.GetComponent<PlayerSurvivalState>();
            if (reviverSurvival != null && !reviverSurvival.IsAlive)
                return false;

            return true;
        }

        public void Interact(InteractionContext context)
        {
        }

        public void SubmitReviveHold()
        {
            if (!IsSpawned || Status.Value != SurvivalStatus.Downed)
                return;

            BeginReviveHoldServerRpc();
        }

        public void SubmitReviveRelease()
        {
            if (!IsSpawned)
                return;

            CancelReviveHoldServerRpc();
        }

        [ServerRpc(RequireOwnership = false)]
        void BeginReviveHoldServerRpc(ServerRpcParams rpcParams = default)
        {
            if (Status.Value != SurvivalStatus.Downed)
                return;

            ulong reviverId = rpcParams.Receive.SenderClientId;
            if (!TryGetValidReviver(reviverId, out _))
                return;

            if (!reviveHolds.ContainsKey(reviverId))
                reviveHolds[reviverId] = 0f;
        }

        [ServerRpc(RequireOwnership = false)]
        void CancelReviveHoldServerRpc(ServerRpcParams rpcParams = default)
        {
            ulong reviverId = rpcParams.Receive.SenderClientId;
            if (!reviveHolds.Remove(reviverId))
                return;

            SetHoldProgress(reviverId, 0f);
        }

        void CompleteReviveOnServer()
        {
            ClearReviveHolds();
            SetBleedFullOnServer();

            if (healthComponent != null)
                healthComponent.ignoreFurtherDamage = false;

            Status.Value = SurvivalStatus.Alive;
            healthComponent?.ReviveWithHealth(reviveHealth);
        }

        bool TryGetValidReviver(ulong reviverId, out PlayerSurvivalState reviverSurvival)
        {
            reviverSurvival = null;
            if (reviverId == OwnerClientId)
                return false;

            if (NetworkManager == null ||
                !NetworkManager.ConnectedClients.TryGetValue(reviverId, out NetworkClient reviverClient) ||
                reviverClient.PlayerObject == null)
                return false;

            reviverSurvival = reviverClient.PlayerObject.GetComponent<PlayerSurvivalState>();
            if (reviverSurvival == null || !reviverSurvival.IsAlive)
                return false;

            float dist = Vector3.Distance(reviverClient.PlayerObject.transform.position, transform.position);
            return IsReviveDistanceValid(dist);
        }

        void SetHoldProgress(ulong clientId, float normalized)
        {
            if (NetworkManager == null ||
                !NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) ||
                client.PlayerObject == null)
                return;

            PlayerSurvivalState reviver = client.PlayerObject.GetComponent<PlayerSurvivalState>();
            reviver?.SetReviveProgressOnServer(normalized);
        }

        public void SetReviveProgressOnServer(float normalized)
        {
            if (!IsServer)
                return;

            float clamped = Mathf.Clamp01(normalized);
            if (clamped <= 0f)
            {
                if (ReviveProgress.Value != 0f)
                    ReviveProgress.Value = 0f;
                return;
            }

            if (Mathf.Abs(ReviveProgress.Value - clamped) < 0.01f)
                return;

            ReviveProgress.Value = clamped;
        }

        void ClearReviveHolds()
        {
            if (reviveHolds.Count == 0)
                return;

            reviveHoldIds.Clear();
            foreach (KeyValuePair<ulong, float> pair in reviveHolds)
                reviveHoldIds.Add(pair.Key);

            reviveHolds.Clear();
            for (int i = 0; i < reviveHoldIds.Count; i++)
                SetHoldProgress(reviveHoldIds[i], 0f);
        }

        void HandleStatusChanged(SurvivalStatus previous, SurvivalStatus next)
        {
            if (next != SurvivalStatus.Downed)
                bleedAnchorReady = false;

            ApplyStatusLocally(next);
            OnAnySurvivalStateChanged?.Invoke();
        }

        void HandleTimerChanged(float previous, float next)
        {
            NoteBleedSample(next);
            OnAnySurvivalStateChanged?.Invoke();
        }

        void NoteBleedSample(float serverValue)
        {
            bleedAnchor = serverValue;
            bleedAnchorTime = Time.time;
            bleedAnchorReady = true;
        }

        void ApplyStatusLocally(SurvivalStatus current)
        {
            bool inLobby = visibilityController != null && visibilityController.isInLobby;

            if (healthComponent != null)
                healthComponent.ignoreFurtherDamage = current != SurvivalStatus.Alive;

            if (reviveTrigger != null)
                reviveTrigger.enabled = current == SurvivalStatus.Downed;

            if (current == SurvivalStatus.Alive)
            {
                RestoreHiddenRenderers();

                if (movementController != null)
                {
                    movementController.SetDowned(false);
                    if (IsOwner)
                        movementController.enabled = true;
                }

                if (IsOwner && spectatorController != null)
                    spectatorController.ExitSpectatorMode();

                visibilityController?.ApplyVisibility();
                SetMeleeEnabled(IsOwner && !inLobby);
                if (IsOwner)
                    hotbarInventory?.RestoreHeldItemAfterRevive();
                return;
            }

            if (current == SurvivalStatus.Downed)
            {
                if (movementController != null)
                {
                    if (IsOwner)
                        movementController.enabled = true;
                    movementController.SetDowned(true);
                }

                InterruptItemConsumptionSafe();
                StashAndClearHeldItem();
                SetOwnerToolsEnabled(false);
                SetMeleeEnabled(false);
                return;
            }

            healthComponent?.ForceSetDeadState();

            if (movementController != null)
            {
                movementController.SetDowned(false);
                movementController.enabled = false;
            }

            if (characterController != null)
                characterController.enabled = false;

            InterruptItemConsumptionSafe();
            StashAndClearHeldItem();
            SetOwnerToolsEnabled(false);
            SetMeleeEnabled(false);
            HideRenderers();

            if (IsOwner && !inLobby && spectatorController != null)
                spectatorController.EnterSpectatorMode();
        }

        void StashAndClearHeldItem()
        {
            if (hotbarInventory == null)
                hotbarInventory = GetComponent<TER.TDKHOA.Items.Inventory>();
            if (heldItemController == null)
                heldItemController = GetComponent<HeldItemController>();

            if (IsOwner)
                hotbarInventory?.StashHeldItemForDowned();

            heldItemController?.ClearHeldImmediate();
        }

        void InterruptItemConsumptionSafe()
        {
            if (itemConsumer == null)
                itemConsumer = GetComponent<PlayerItemConsumer>();
            itemConsumer?.InterruptConsumption();
        }

        void SetOwnerToolsEnabled(bool enabled)
        {
            PlayerInteractor interactor = GetComponent<PlayerInteractor>();
            if (interactor != null)
                interactor.enabled = enabled;

            ItemDropController dropCtrl = GetComponent<ItemDropController>();
            if (dropCtrl != null)
                dropCtrl.enabled = enabled;

            ItemThrowController throwCtrl = GetComponent<ItemThrowController>();
            if (throwCtrl != null)
                throwCtrl.enabled = enabled;

            PlayerBombHandler bomb = GetComponent<PlayerBombHandler>();
            if (bomb != null)
                bomb.enabled = enabled;
        }

        void SetMeleeEnabled(bool enabled)
        {
            PlayerMeleeAttack melee = GetComponent<PlayerMeleeAttack>();
            if (melee != null)
                melee.enabled = enabled;
        }

        void HideRenderers()
        {
            hiddenByDeath.Clear();
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled)
                    continue;

                renderer.enabled = false;
                hiddenByDeath.Add(renderer);
            }
        }

        void RestoreHiddenRenderers()
        {
            for (int i = 0; i < hiddenByDeath.Count; i++)
            {
                if (hiddenByDeath[i] != null)
                    hiddenByDeath[i].enabled = true;
            }

            hiddenByDeath.Clear();
        }

        void EnsureReviveTrigger()
        {
            Transform existing = transform.Find("ReviveBody");
            GameObject body = existing != null ? existing.gameObject : new GameObject("ReviveBody");
            if (existing == null)
            {
                body.transform.SetParent(transform, false);
                body.layer = gameObject.layer;
            }

            reviveTrigger = body.GetComponent<CapsuleCollider>();
            if (reviveTrigger == null)
                reviveTrigger = body.AddComponent<CapsuleCollider>();

            if (characterController != null)
            {
                reviveTrigger.height = Mathf.Max(characterController.height, 1f);
                reviveTrigger.radius = Mathf.Max(characterController.radius, 0.3f);
                reviveTrigger.center = characterController.center;
            }
            else
            {
                reviveTrigger.height = 1.8f;
                reviveTrigger.radius = 0.4f;
                reviveTrigger.center = new Vector3(0f, 0.9f, 0f);
            }

            reviveTrigger.isTrigger = true;
            reviveTrigger.enabled = false;
        }
    }
}
