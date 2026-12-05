using System;
using UnityEngine;
using UnityEngine.AI;
using TER.Player.Core;
using TER.TDKHOA.NPC;

namespace TER.TDKHOA.PangeaTrade
{
    public enum TraderState
    {
        IdleAtDesk,
        Talking,
        QuizPlaying,
        RewardSelection,
        ChasingPlayer,
        Attacking,
        ReturningToDesk,
        CompanionWaiting,
        CompanionFollow,
        RepairingElevator
    }

    /// <summary>
    /// Bộ não điều phối chính của Thương Nhân Pangea:
    /// - Kết nối với NPCInteraction (hội thoại node-based) qua các NPCDialogueOption trigger.
    /// - Điều phối các Sub-Handlers: PangeaQuizHandler, PangeaCombatHandler, PangeaCompanionHandler.
    /// - Quản lý trạng thái State Machine tổng thể.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class PangeaTraderController : MonoBehaviour
    {
        // Cờ đánh dấu đã hoàn thành quiz
        public static bool hasCompletedTradeQuiz => PangeaQuizHandler.hasCompletedTradeQuiz;
        public static int quizDefeatAttempts => PangeaQuizHandler.quizDefeatAttempts;

        [Header("Sub-Handlers (Kéo thả từ Inspector)")]
        [SerializeField] private PangeaQuizHandler quizHandler;
        [SerializeField] private NPCCombatHandler combatHandler;
        [SerializeField] private NPCCompanionHandler companionHandler;
        [SerializeField] private PangeaElevatorHandler elevatorHandler;

        [Header("Core NPC Components (Kéo thả Inspector)")]
        [SerializeField] private NPCInteraction npcInteraction;
        [SerializeField] private NPCDialogueUI dialogueUI;
        [SerializeField] private NPCMovement movement;
        [SerializeField] private NPCStateAnimation stateAnimation;
        [SerializeField] private Animator animator;
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private string speakerName = "Pangea";

        [Header("NPCInteraction Companion Override (Con2)")]
        [Tooltip("Conversation mở khi Pangea đang ở trạng thái đồng hành (sau khi pick Option 3)")]
        [SerializeField] private NPCConversationDefinition companionConversation;

        [Header("Dialogue Option Triggers (Kéo thả Inspector)")]
        [Tooltip("Option trên Node luật chơi để bắt đầu ngay Minigame Đố Vui")]
        [SerializeField] private NPCDialogueOptionDefinition startQuizOption;
        [Tooltip("Option chấp nhận nhiệm vụ tìm 3 linh kiện sửa thang máy")]
        [SerializeField] private NPCDialogueOptionDefinition acceptRepairQuestOption;
        [Tooltip("Option đón Pangea đi theo sửa thang máy (khi đủ 3 linh kiện)")]
        [SerializeField] private NPCDialogueOptionDefinition startCompanionFollowOption;

        [Header("Flag / Signal Names (Dùng cho điều kiện ẩn/hiện Option)")]
        [SerializeField] private string quizWonFlag = "pangea_quiz_won";
        [SerializeField] private string elevatorPartsReadyFlag = "elevator_parts_collected";

        // Trạng thái hiện tại
        private TraderState currentState = TraderState.IdleAtDesk;
        public TraderState State => currentState;

        // Vị trí gốc sau bàn giao dịch
        private Vector3 initialDeskPosition;
        private Quaternion initialDeskRotation;

        // References
        private Transform playerTransform;
        private TER.Items.Inventory playerInventory;
        private TER.Flags.GameFlagStore cachedFlagStore;
        private float nextReferenceResolveTime;

        // Cursor & Player Lock cho giai đoạn Quiz
        private CursorLockMode savedCursorLock;
        private bool savedCursorVisible;
        private bool ownsLock;
        private bool pendingCompanionFollowAfterDialogue;

        private void Awake()
        {
            // Reset cờ quiz khi bắt đầu play session mới
            PangeaQuizHandler.hasCompletedTradeQuiz = false;
            PangeaQuizHandler.quizDefeatAttempts = 0;

            initialDeskPosition = transform.position;
            initialDeskRotation = transform.rotation;

            if (agent == null)
                agent = GetComponent<NavMeshAgent>();

            if (npcInteraction == null)
                npcInteraction = GetComponent<NPCInteraction>();

            if (elevatorHandler == null)
                elevatorHandler = GetComponent<PangeaElevatorHandler>();
        }

        private void Start()
        {
            if (dialogueUI != null)
            {
                dialogueUI.ChoiceSelected += HandleDialogueChoiceSelected;
            }

            if (companionHandler != null)
            {
                companionHandler.CompanionFollowStateChanged += HandleCompanionFollowStateChanged;
            }

            SyncNpcInteractionState();
        }

        private void OnDestroy()
        {
            if (dialogueUI != null)
            {
                dialogueUI.ChoiceSelected -= HandleDialogueChoiceSelected;
            }

            if (companionHandler != null)
            {
                companionHandler.CompanionFollowStateChanged -= HandleCompanionFollowStateChanged;
            }

            if (npcInteraction != null)
            {
                npcInteraction.OnConversationEnded.RemoveListener(HandlePendingCompanionFollowOnConversationEnded);
            }

            ReleasePlayerInteractionLock();
        }

        private void HandleCompanionFollowStateChanged(bool isFollowing)
        {
            if (currentState == TraderState.QuizPlaying ||
                currentState == TraderState.ChasingPlayer ||
                currentState == TraderState.Attacking ||
                currentState == TraderState.RepairingElevator)
            {
                return;
            }

            currentState = isFollowing ? TraderState.CompanionFollow : TraderState.CompanionWaiting;
            SyncNpcInteractionState();
        }

        private void Update()
        {
            // Ủy thác Combat cập nhật
            if (combatHandler != null && (currentState == TraderState.ChasingPlayer || currentState == TraderState.Attacking || currentState == TraderState.ReturningToDesk))
            {
                combatHandler.UpdateCombatBehavior();

                if (combatHandler.IsAttacking)
                    currentState = TraderState.Attacking;
                else if (combatHandler.IsReturningToDesk)
                    currentState = TraderState.ReturningToDesk;
                else if (combatHandler.IsChasing)
                    currentState = TraderState.ChasingPlayer;
                else if (currentState != TraderState.IdleAtDesk)
                    ResetToDesk();
            }
            // Ủy thác Companion cập nhật
            else if (companionHandler != null && currentState == TraderState.CompanionFollow)
            {
                companionHandler.UpdateCompanionBehavior();
            }

            SyncNpcInteractionState();
        }

        #region NPCINTERACTION BRIDGE

        private void SyncNpcInteractionState()
        {
            if (cachedFlagStore == null && Time.unscaledTime >= nextReferenceResolveTime)
            {
                cachedFlagStore = TER.Flags.GameFlagStore.FindActiveStore();
                if (cachedFlagStore == null)
                    nextReferenceResolveTime = Time.unscaledTime + 0.5f;
            }

            if (cachedFlagStore != null)
            {
                if (hasCompletedTradeQuiz && !string.IsNullOrWhiteSpace(quizWonFlag) && !cachedFlagStore.Has(quizWonFlag))
                {
                    cachedFlagStore.Set(quizWonFlag);
                }

                // Skip inventory scan once the parts-ready flag is already set
                if (!string.IsNullOrWhiteSpace(elevatorPartsReadyFlag) && !cachedFlagStore.Has(elevatorPartsReadyFlag))
                {
                    if (playerInventory == null && Time.unscaledTime >= nextReferenceResolveTime)
                    {
                        ResolvePlayerReferences();
                        if (playerInventory == null)
                            nextReferenceResolveTime = Time.unscaledTime + 0.25f;
                    }

                    if (playerInventory != null && HasAllElevatorParts())
                    {
                        cachedFlagStore.Set(elevatorPartsReadyFlag);
                    }
                }
            }

            if (npcInteraction == null) return;

            bool isRepairingElevator = currentState == TraderState.RepairingElevator ||
                                       (elevatorHandler != null && elevatorHandler.IsRepairingElevator);

            bool canTalk = currentState != TraderState.QuizPlaying &&
                           currentState != TraderState.ChasingPlayer &&
                           currentState != TraderState.Attacking &&
                           currentState != TraderState.ReturningToDesk &&
                           !isRepairingElevator &&
                           !ElevatorBrokenTrigger.isElevatorRepaired;

            if (npcInteraction.CanInteractFlag != canTalk)
                npcInteraction.CanInteractFlag = canTalk;

            bool isCompanionMode = currentState == TraderState.CompanionFollow ||
                                   currentState == TraderState.CompanionWaiting;

            if (isCompanionMode && companionConversation != null)
            {
                if (npcInteraction.OverrideConversation != companionConversation)
                    npcInteraction.SetOverrideConversation(companionConversation);
            }
            else if (npcInteraction.OverrideConversation == companionConversation && companionConversation != null)
            {
                npcInteraction.ClearOverrideConversation();
            }
        }

        private void HandleDialogueChoiceSelected(NPCDialogueChoice choice)
        {
            if (choice == null || choice.Option == null) return;

            if (currentState == TraderState.QuizPlaying ||
                currentState == TraderState.ChasingPlayer ||
                currentState == TraderState.Attacking ||
                currentState == TraderState.RepairingElevator)
            {
                return;
            }

            NPCDialogueOptionDefinition selectedOption = choice.Option;

            if (startQuizOption != null && selectedOption == startQuizOption)
            {
                ResolvePlayerReferences();
                BeginQuizFromDialogueNode();
                return;
            }

            if (acceptRepairQuestOption != null && selectedOption == acceptRepairQuestOption)
            {
                if (elevatorHandler != null)
                {
                    elevatorHandler.AcceptRepairQuest();
                }

                if (choice.NextNode == null && npcInteraction != null)
                {
                    npcInteraction.EndInteraction();
                }
                return;
            }

            if (startCompanionFollowOption != null && selectedOption == startCompanionFollowOption)
            {
                ResolvePlayerReferences();
                if (!HasAllElevatorParts())
                {
                    Debug.LogWarning("[PANGEA] Chưa đủ 3 linh kiện thang máy để bắt đầu sửa.");
                    return;
                }

                if (elevatorHandler != null)
                {
                    elevatorHandler.enabled = true;
                    elevatorHandler.AcceptRepairQuest();
                }

                if (choice.NextNode != null && npcInteraction != null)
                {
                    pendingCompanionFollowAfterDialogue = true;
                    npcInteraction.OnConversationEnded.RemoveListener(HandlePendingCompanionFollowOnConversationEnded);
                    npcInteraction.OnConversationEnded.AddListener(HandlePendingCompanionFollowOnConversationEnded);
                    return;
                }

                if (npcInteraction != null)
                {
                    npcInteraction.EndInteraction();
                }

                StartCompanionFollow(snapNearPlayer: true);
            }
        }

        private void HandlePendingCompanionFollowOnConversationEnded()
        {
            if (npcInteraction != null)
            {
                npcInteraction.OnConversationEnded.RemoveListener(HandlePendingCompanionFollowOnConversationEnded);
            }

            if (!pendingCompanionFollowAfterDialogue)
                return;

            pendingCompanionFollowAfterDialogue = false;
            StartCompanionFollow(snapNearPlayer: true);
        }

        private void ResolvePlayerReferences()
        {
            if (playerTransform == null)
            {
                playerTransform = GameObject.FindGameObjectWithTag("Player")?.transform;
            }

            if (playerInventory == null)
            {
                playerInventory = playerTransform?.GetComponent<TER.Items.Inventory>() ??
                                  playerTransform?.GetComponentInChildren<TER.Items.Inventory>() ??
                                  playerTransform?.GetComponentInParent<TER.Items.Inventory>() ??
                                  PangeaElevatorHandler.FindPlayerInventory();
            }
        }

        private void BeginQuizFromDialogueNode()
        {
            if (quizHandler == null)
            {
                Debug.LogWarning("[PANGEA] Chưa gán PangeaQuizHandler!");
                return;
            }

            // Kết thúc phiên NPCInteraction sạch sẽ trước khi QuizHandler tiếp quản NPCDialogueUI
            if (npcInteraction != null)
            {
                npcInteraction.EndInteraction();
            }

            AcquirePlayerInteractionLock();
            StartQuizSession(skipRulesNode: true);
        }

        private void StartQuizSession(bool skipRulesNode)
        {
            if (quizHandler == null)
            {
                Debug.LogWarning("[PANGEA] Chưa gán PangeaQuizHandler!");
                ReleasePlayerInteractionLock();
                return;
            }

            currentState = TraderState.QuizPlaying;
            SyncNpcInteractionState();

            var khoaInventory = playerInventory as TER.TDKHOA.Items.Inventory ??
                                playerTransform?.GetComponent<TER.TDKHOA.Items.Inventory>() ??
                                FindFirstObjectByType<TER.TDKHOA.Items.Inventory>();

            Action<bool> onComplete = (isWin) =>
            {
                ReleasePlayerInteractionLock();

                if (isWin)
                {
                    currentState = TraderState.RewardSelection;
                    SyncNpcInteractionState();
                    Debug.Log("[PANGEA] Người chơi chiến thắng Quiz!");
                }
                else
                {
                    // Thua -> Ủy thác CombatHandler đâm cảnh cáo 35 HP
                    if (combatHandler != null)
                    {
                        currentState = TraderState.ChasingPlayer;
                        SyncNpcInteractionState();
                        combatHandler.StartPunishmentAttack(playerTransform, initialDeskPosition, initialDeskRotation, () =>
                        {
                            ResetToDesk();
                        });
                    }
                    else
                    {
                        ResetToDesk();
                    }
                }
            };

            if (skipRulesNode)
            {
                quizHandler.StartQuizAfterRulesNode(playerTransform, khoaInventory, onComplete, speakerName);
            }
            else
            {
                quizHandler.StartQuizMode(playerTransform, khoaInventory, onComplete);
            }
        }

        private void StartCompanionFollow(bool snapNearPlayer = true)
        {
            ResolvePlayerReferences();

            if (companionHandler != null && playerTransform != null)
            {
                currentState = TraderState.CompanionFollow;
                companionHandler.StartCompanionFollow(playerTransform, snapNearPlayer);

                if (snapNearPlayer)
                {
                    elevatorHandler?.ConsumeAllElevatorParts(playerInventory);
                    TER.Flags.GameFlagStore.FindActiveStore()?.Set("pangea_companion_started");
                    FindFirstObjectByType<MissionManager>()?.ReceiveSignal("pangea_companion_started");
                }
            }

            if (dialogueUI != null && dialogueUI.IsOpen)
                dialogueUI.Close();

            ReleasePlayerInteractionLock();
            SyncNpcInteractionState();
        }

        private void AcquirePlayerInteractionLock()
        {
            if (!ownsLock)
            {
                savedCursorLock = Cursor.lockState;
                savedCursorVisible = Cursor.visible;
                PlayerInteractionLock.SetBusy(true);
                ownsLock = true;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void ReleasePlayerInteractionLock()
        {
            if (ownsLock)
            {
                PlayerInteractionLock.SetBusy(false);
                ownsLock = false;
                Cursor.lockState = savedCursorLock;
                Cursor.visible = savedCursorVisible;
            }
        }

        public void ResetToDesk()
        {
            currentState = TraderState.IdleAtDesk;

            if (quizHandler != null)
                quizHandler.StopQuestionTimer();

            if (combatHandler != null)
                combatHandler.StopCombat();

            ReleasePlayerInteractionLock();

            if (movement != null)
                movement.StopMoving();

            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();

                // Warp to the nearest valid NavMesh point at the desk so Pangea stays navigable after returning.
                var filter = new NavMeshQueryFilter
                {
                    agentTypeID = agent.agentTypeID,
                    areaMask = agent.areaMask
                };
                if (NavMesh.SamplePosition(initialDeskPosition, out NavMeshHit hit, 5f, filter))
                    agent.Warp(hit.position);
                else
                    transform.position = initialDeskPosition;
            }
            else
            {
                transform.position = initialDeskPosition;
            }

            transform.rotation = initialDeskRotation;

            if (stateAnimation != null)
                stateAnimation.ReturnToIdle();

            SyncNpcInteractionState();
        }

        public bool IsElevatorCurrentlyBroken()
        {
            return PangeaElevatorHandler.IsElevatorBrokenFound;
        }

        public bool HasAllElevatorParts()
        {
            if (elevatorHandler != null)
                return elevatorHandler.HasAllElevatorParts(playerInventory);
            return false;
        }

        #endregion
    }
}
