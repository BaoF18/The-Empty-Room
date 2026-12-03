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

        private PlayerInputReader inputReader;
        private Inventory inventory;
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
        }

        private void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.OnInteractPressed -= HandleInteract;
                inputReader.OnThrowBombPressed -= HandleActivateBomb;
            }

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

                // 1. NẾU ĐANG CHƠI MULTIPLAYER & LÀ VẬT PHẨM NHẶT ĐƯỢC -> Gửi yêu cầu lên Server duyệt
                if (pickupTarget != null && pickupTarget.Item != null && netSync != null && netSync.IsSpawned)
                {
                    var hotbar = GetComponent<TER.TDKHOA.Items.Inventory>();
                    if (hotbar != null && hotbar.IsFull)
                        return;

                    Unity.Netcode.NetworkObject no = pickupTarget.GetComponent<Unity.Netcode.NetworkObject>();
                    ulong netId = (no != null && no.IsSpawned) ? no.NetworkObjectId : 0;
                    netSync.RequestPickupItem(netId, pickupTarget.Item.Id, pickupTarget.transform.position);
                    return;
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

                // 2. NẾU CHƠI SINGLE-PLAYER HOẶC TƯƠNG TÁC KHÁC (Cửa, Puzzle, Story) -> Chạy lệnh gốc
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