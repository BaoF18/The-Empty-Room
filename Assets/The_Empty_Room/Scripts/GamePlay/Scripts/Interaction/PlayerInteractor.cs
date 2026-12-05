using System;
using System.Collections.Generic;
using TER.Flags;
using TER.Generator;
using TER.Items;
using TER.Player.Core;
using TER.Player.Input;
using TER.Player.Survival;
using TER.Story;
using UnityEngine;

namespace TER.Interaction
{
    public class PlayerInteractor : MonoBehaviour
    {
        [SerializeField] private float range = 3f;
        [SerializeField] private LayerMask hitMask = ~0;
        [SerializeField] private Transform view;

        [Header("Inventory Feedback")]
        [SerializeField] private TER.TDKHOA.Items.InventoryWarningUI inventoryWarningUi;

        private const float PendingPickupReservationSeconds = 0.6f;

        private PlayerInputReader inputReader;
        private Inventory inventory;
        private TER.TDKHOA.Items.Inventory hotbarInventory;
        private TER.TDKHOA.Items.InventoryToolbarUI inventoryToolbarUi;
        private GameFlagStore flags;
        private InteractionPromptUI promptUi;
        private LootGlanceUI lootGlance;
        private StorySubtitleUI subtitleUi;
        private StoryInspectUI inspectUi;
        private InteractionContext context;
        private IInteractable current;
        private TER.Player.Networking.PlayerNetworkSync netSync;
        private PlayerSurvivalState reviveTarget;
        private float nextRevivePulseTime;
        private readonly List<float> pendingPickupExpiries = new List<float>(2);

        /// <summary>
        /// Set by CombatMatchUI while its authored aim panel is assigned and the match is running.
        /// </summary>
        public static bool HasCustomReviveAimPanel { get; set; }

        /// <summary>
        /// Set by CombatMatchUI while its authored progress panel and percent label are assigned.
        /// </summary>
        public static bool HasCustomReviveProgressPanel { get; set; }

        public bool IsAimingAtDownedTeammate { get; private set; }
        public float CurrentReviveProgress { get; private set; }
        private readonly List<IInteractable> interactableBuffer = new List<IInteractable>(4);

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();
            inventory = GetComponent<Inventory>();
            hotbarInventory = GetComponent<TER.TDKHOA.Items.Inventory>();
            inventoryToolbarUi = GetComponent<TER.TDKHOA.Items.InventoryToolbarUI>();
            if (inventoryWarningUi == null)
                inventoryWarningUi = GetComponentInChildren<TER.TDKHOA.Items.InventoryWarningUI>(true);
            if (inventoryWarningUi == null)
                inventoryWarningUi = gameObject.AddComponent<TER.TDKHOA.Items.InventoryWarningUI>();
            flags = GetComponent<GameFlagStore>();
            promptUi = GetComponent<InteractionPromptUI>();
            lootGlance = GetComponent<LootGlanceUI>();
            if (lootGlance == null)
                lootGlance = gameObject.AddComponent<LootGlanceUI>();
            inspectUi = GetComponent<StoryInspectUI>();
            netSync = GetComponent<TER.Player.Networking.PlayerNetworkSync>();

            subtitleUi = StoryFeedback.EnsureUi(gameObject);
            if (inspectUi == null)
                inspectUi = gameObject.AddComponent<StoryInspectUI>();

            if (view == null)
            {
                Camera ownCamera = GetComponentInChildren<Camera>(true);
                if (ownCamera != null)
                    view = ownCamera.transform;
                else if (Camera.main != null)
                    view = Camera.main.transform;
            }

            context = new InteractionContext(gameObject, inventory, flags);
        }

        private void OnEnable()
        {
            if (inputReader != null)
            {
                inputReader.OnInteractPressed += HandleInteract;
                inputReader.OnThrowBombPressed += HandleActivateBomb;
            }

            if (hotbarInventory != null)
            {
                hotbarInventory.OnItemAdded += HandleInventoryItemAdded;
                hotbarInventory.OnInventoryFull += HandleInventoryFull;
            }
            else if (inventory != null)
            {
                inventory.OnInventoryFull += HandleInventoryFull;
            }
        }

        private void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.OnInteractPressed -= HandleInteract;
                inputReader.OnThrowBombPressed -= HandleActivateBomb;
            }

            if (hotbarInventory != null)
            {
                hotbarInventory.OnItemAdded -= HandleInventoryItemAdded;
                hotbarInventory.OnInventoryFull -= HandleInventoryFull;
            }
            else if (inventory != null)
            {
                inventory.OnInventoryFull -= HandleInventoryFull;
            }

            pendingPickupExpiries.Clear();
            ReleaseReviveHold();
            current = null;
            PublishReviveGlance();
        }

        private void Update()
        {
            if (view == null || !view.IsChildOf(transform))
            {
                Camera cam = GetComponentInChildren<Camera>(true);
                if (cam != null)
                    view = cam.transform;
            }

            if (PlayerInteractionLock.IsBusy)
            {
                current = null;
                ReleaseReviveHold();
                PublishReviveGlance();
                promptUi?.Hide();
                lootGlance?.Hide();
                return;
            }

            current = FindInteractable(out Vector3 glancePoint);
            TickReviveHold();
            PublishReviveGlance();

            ItemPickup pickup = current as ItemPickup;
            if (pickup != null && pickup.CanInteract(context))
            {
                promptUi?.Hide();
                Camera camera = GlanceCamera();
                lootGlance?.Show(pickup.Item, glancePoint, camera);
                return;
            }

            lootGlance?.Hide();
            if (current != null && current.CanInteract(context))
                promptUi?.Show(BuildPrompt(current));
            else
                promptUi?.Hide();
        }

        private void HandleInteract()
        {
            if (PlayerInteractionLock.IsBusy)
                return;

            if (current is PlayerSurvivalState)
                return;

            if (current != null && current.CanInteract(context))
            {
                ItemPickup pickupTarget = (current as Component)?.GetComponentInParent<ItemPickup>();

                // 1. Unified capacity check for both Multiplayer and Singleplayer before sending ServerRpc or picking up locally.
                if (pickupTarget != null && pickupTarget.Item != null && pickupTarget.AddToInventory)
                {
                    if (IsInventoryFull())
                    {
                        NotifyInventoryFull();
                        return;
                    }

                    // Multiplayer: send pickup request to Server only when local capacity allows it.
                    if (netSync != null && netSync.IsSpawned)
                    {
                        ReservePendingPickupSlot();
                        Unity.Netcode.NetworkObject no = pickupTarget.GetComponent<Unity.Netcode.NetworkObject>();
                        ulong netId = (no != null && no.IsSpawned) ? no.NetworkObjectId : 0;
                        netSync.RequestPickupItem(netId, pickupTarget.Item.Id, pickupTarget.transform.position);
                        return;
                    }
                }

                if (current is ItemInteractableMover mover && netSync != null && netSync.IsSpawned)
                {
                    MoverNetworkSync moverSync = MoverNetworkSync.Active;
                    if (moverSync != null && moverSync.IsSpawned)
                    {
                        moverSync.RequestToggle(mover.transform.position);
                        return;
                    }
                }

                // 2. Singleplayer pickup or other interactions (Door, Chest, Casino, Puzzle, Story).
                current.Interact(context);
                return;
            }

            if (subtitleUi != null && subtitleUi.TryAdvance())
                return;

            // 3. Use non-bomb consumable/utility items on E (bomb activation is bound separately to Right-Click).
            var hotbarComponent = GetComponent<TER.TDKHOA.Items.Inventory>();
            if (hotbarComponent != null && hotbarComponent.SelectedItem != null)
            {
                bool isBomb = hotbarComponent.SelectedItem is BombItemDefinition;
                bool isWeapon = hotbarComponent.SelectedItem is WeaponItemDefinition;

                if (!isBomb && (hotbarComponent.SelectedItem is RestorativeItemDefinition || !isWeapon))
                {
                    // Bấm E để sử dụng Medical Kit, Healbottle/Potion, Pin đèn pin, Thuốc tăng tốc...
                    hotbarComponent.UseSelectedItem();
                    return;
                }
            }

            TryInspectSelectedStoryItem();
        }

        /// <summary>
        /// Right-Click handler (ThrowBomb action): arms the currently held bomb without affecting E interactions.
        /// Left-Click (ItemThrowController) remains responsible for charging and throwing the bomb.
        /// </summary>
        private void HandleActivateBomb()
        {
            if (PlayerInteractionLock.IsBusy)
                return;

            var survival = GetComponent<PlayerSurvivalState>();
            if (survival != null && !survival.IsAlive)
                return;

            var hotbarComponent = GetComponent<TER.TDKHOA.Items.Inventory>();
            if (hotbarComponent == null || !(hotbarComponent.SelectedItem is BombItemDefinition bombDef))
                return;

            var bombHandler = GetComponent<TER.Items.PlayerBombHandler>();
            if (bombHandler == null)
                bombHandler = gameObject.AddComponent<TER.Items.PlayerBombHandler>();

            bombHandler.ActivateHeldBomb(bombDef);
        }

        // Hàm được PlayerNetworkSync gọi sau khi Server xác nhận món đồ chưa bị ai nhặt
        public void ExecuteConfirmedPickup(ItemPickup targetPickup)
        {
            if (targetPickup == null) return;

            IInteractable interactable = targetPickup.GetComponentInParent<IInteractable>();
            if (interactable != null && interactable.CanInteract(context))
            {
                interactable.Interact(context);
            }
        }

        private bool IsInventoryFull()
        {
            if (hotbarInventory == null)
                hotbarInventory = GetComponent<TER.TDKHOA.Items.Inventory>();

            if (hotbarInventory == null)
                return false;

            if (hotbarInventory.IsFull)
                return true;

            // Include in-flight Multiplayer pickup RPCs so rapid E-spam on the last free slot cannot despawn an extra item.
            PruneExpiredPendingPickups();
            return hotbarInventory.Items.Count + pendingPickupExpiries.Count >= TER.TDKHOA.Items.Inventory.MaxItems;
        }

        private void ReservePendingPickupSlot()
        {
            PruneExpiredPendingPickups();
            pendingPickupExpiries.Add(Time.unscaledTime + PendingPickupReservationSeconds);
        }

        private void PruneExpiredPendingPickups()
        {
            float now = Time.unscaledTime;
            for (int i = pendingPickupExpiries.Count - 1; i >= 0; i--)
            {
                if (pendingPickupExpiries[i] <= now)
                    pendingPickupExpiries.RemoveAt(i);
            }
        }

        private void HandleInventoryItemAdded(ItemDefinition _)
        {
            if (pendingPickupExpiries.Count > 0)
                pendingPickupExpiries.RemoveAt(0);
        }

        private void HandleInventoryFull(ItemDefinition _)
        {
            if (netSync != null && netSync.IsSpawned && !netSync.IsOwner)
                return;

            NotifyInventoryFull();
        }

        private void NotifyInventoryFull()
        {
            if (inventoryWarningUi == null)
                inventoryWarningUi = GetComponentInChildren<TER.TDKHOA.Items.InventoryWarningUI>(true);

            if (inventoryWarningUi == null)
                inventoryWarningUi = gameObject.AddComponent<TER.TDKHOA.Items.InventoryWarningUI>();

            inventoryWarningUi.ShowInventoryFullWarning();

            if (inventoryToolbarUi == null)
                inventoryToolbarUi = GetComponent<TER.TDKHOA.Items.InventoryToolbarUI>();

            inventoryToolbarUi?.ShowTemporarily();
        }

        private void TryInspectSelectedStoryItem()
        {
            TER.TDKHOA.Items.Inventory hotbar = GetComponent<TER.TDKHOA.Items.Inventory>();
            ItemDefinition selected = hotbar != null ? hotbar.SelectedItem : null;
            if (selected == null || selected.Kind != ItemKind.Story || selected.Story == null)
                return;

            inspectUi?.Open(selected.Story);
        }

        private IInteractable FindInteractable(out Vector3 point)
        {
            point = Vector3.zero;
            if (view == null)
                return null;

            Ray ray = new Ray(view.position, view.forward);
            RaycastHit[] hits = Physics.RaycastAll(
                ray,
                range,
                hitMask,
                QueryTriggerInteraction.Collide);

            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            for (int i = 0; i < hits.Length; i++)
            {
                Collider collider = hits[i].collider;
                if (collider == null)
                    continue;

                if (collider.transform == transform || collider.transform.IsChildOf(transform))
                    continue;

                // Skip disabled Behaviour-based interactables so inactive components do not shadow active ones.
                interactableBuffer.Clear();
                collider.GetComponentsInParent(false, interactableBuffer);
                for (int j = 0; j < interactableBuffer.Count; j++)
                {
                    IInteractable interactable = interactableBuffer[j];
                    if (interactable == null)
                        continue;

                    if (interactable is Behaviour behaviour && !behaviour.isActiveAndEnabled)
                        continue;

                    point = hits[i].point;
                    return interactable;
                }
            }

            return null;
        }

        private Camera GlanceCamera()
        {
            if (view != null)
            {
                Camera onView = view.GetComponent<Camera>();
                if (onView != null)
                    return onView;
            }

            return Camera.main;
        }

        void TickReviveHold()
        {
            PlayerSurvivalState downed = current as PlayerSurvivalState;
            bool holding = downed != null && downed.CanInteract(context) && inputReader != null && inputReader.IsInteractHeld;
            if (!holding)
            {
                ReleaseReviveHold();
                return;
            }

            if (reviveTarget != null && reviveTarget != downed)
                ReleaseReviveHold();

            reviveTarget = downed;

            PlayerSurvivalState self = GetComponent<PlayerSurvivalState>();
            bool channelActive = self != null && self.ReviveProgress.Value > 0.001f;
            if (!channelActive && Time.time >= nextRevivePulseTime)
            {
                downed.SubmitReviveHold();
                nextRevivePulseTime = Time.time + 0.2f;
            }
        }

        void ReleaseReviveHold()
        {
            if (reviveTarget == null)
                return;

            reviveTarget.SubmitReviveRelease();
            reviveTarget = null;
        }

        void PublishReviveGlance()
        {
            PlayerSurvivalState self = GetComponent<PlayerSurvivalState>();
            CurrentReviveProgress = self != null ? self.ReviveProgress.Value : 0f;

            PlayerSurvivalState downed = current as PlayerSurvivalState;
            IsAimingAtDownedTeammate = downed != null && downed.CanInteract(context);
        }

        string BuildPrompt(IInteractable interactable)
        {
            if (interactable is PlayerSurvivalState)
            {
                if (CurrentReviveProgress > 0.01f)
                {
                    if (HasCustomReviveProgressPanel)
                        return string.Empty;

                    return $"Đang hồi sinh… {Mathf.RoundToInt(CurrentReviveProgress * 100f)}%";
                }

                if (HasCustomReviveAimPanel)
                    return string.Empty;
            }

            return interactable.Prompt;
        }
    }
}