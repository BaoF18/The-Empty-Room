using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TER.Interaction;
using TER.Player.Core;
using TER.Items;
using TER.TDKHOA.Pangea;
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
        CompanionFollow,
        CompanionWaiting
    }

    /// <summary>
    /// Bộ não điều khiển Thương Nhân Pangea:
    /// - Quản lý tương tác bấm phím E
    /// - Tự động mở nhánh Thoại theo cờ Thang máy
    /// - Điều phối Minigame Đố Vui Gemini (kèm Fallback Offline)
    /// - Xử lý Thắng (chọn 1 trong 3 đồ trên bàn hoặc con dao)
    /// - Xử lý Thua (rút dao dí chém Player 1 nhát, sau đó đi thong thả về bàn)
    /// - Chế độ Companion đi theo sửa thang máy
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class PangeaTraderController : MonoBehaviour, IInteractable
    {
        // Mặc định lúc mở đầu game là đã phát hiện thang máy bị hỏng
        public static bool isElevatorBrokenFound = true;

        // Cờ đánh dấu đã hoàn thành cuộc chơi trade (chỉ chơi và nhận thưởng 1 lần duy nhất)
        public static bool hasCompletedTradeQuiz = false;

        // Số lần người chơi thất bại trong quiz (Lần 1: đâm dằn mặt 1 phát rồi cho cơ hội lần 2; Lần 2: truy sát tới cùng)
        public static int quizDefeatAttempts = 0;

        [Header("Components (Gắn từ Inspector)")]
        [SerializeField] private NPCDialogueUI dialogueUI;
        [SerializeField] private NPCMovement movement;
        [SerializeField] private NPCStateAnimation stateAnimation;
        [SerializeField] private Animator animator;
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private string speakerName = "Pangea";

        [Header("Camera & Focus Settings (Giống Level 29)")]
        [Tooltip("Điểm nhìn vào mặt/đầu của Pangea (TargetPoint) khi camera khóa hội thoại")]
        [SerializeField] private Transform faceTarget;

        [Header("Conversation Definitions (Giống Urania Level 29)")]
        [Tooltip("Conversation ScriptableObject cho lúc bình thường")]
        [SerializeField] private NPCConversationDefinition normalConversation;
        [Tooltip("Conversation ScriptableObject cho lúc thang máy hỏng")]
        [SerializeField] private NPCConversationDefinition elevatorBrokenConversation;

        [Header("Direct Dialogue Nodes (Cấu hình Node như Level 29)")]
        [Tooltip("Node hội thoại mở đầu")]
        [SerializeField] private NPCDialogueNode greetingNode;
        [Tooltip("Node hội thoại khi thang máy hỏng")]
        [SerializeField] private NPCDialogueNode elevatorBrokenGreetingNode;

        [Header("Elevator Parts & Inventory Check")]
        [Tooltip("Danh sách 3 Item ID hoặc Tên vật phẩm linh kiện thang máy cần thu thập")]
        [SerializeField] private string[] elevatorPartItemIds = new string[] { "Elevator_Part_1", "Elevator_Part_2", "Elevator_Part_3" };

        [Header("Dialogue Script Lines (Kịch Bản Giao Tiếp)")]
        [TextArea(2, 4)]
        [SerializeField] private string greetingNormal = "Ngươi muốn đổi chác sao? Hãy cẩn thận với những gì ngươi mong ước...";

        [TextArea(2, 4)]
        [SerializeField] private string greetingElevatorBroken = "Thang máy đã bị hỏng rồi sao? Ngươi cần sự giúp đỡ của ta, hay vẫn muốn thử vận may đổi chác?";

        [TextArea(2, 4)]
        [SerializeField] private string quizRulesLine = "Luật chơi rất đơn giản: Trả lời đúng 2 trên 3 câu hỏi của ta thì ngươi được quyền chọn 1 món đồ. Còn nếu sai... ta sẽ lấy mạng ngươi để đổi lại!";

        [TextArea(2, 4)]
        [SerializeField] private string correctFeedbackLine = "Khá lắm! Ngươi trả lời chính xác.";

        [TextArea(2, 4)]
        [SerializeField] private string wrongFeedbackLine = "Sai rồi! Hãy cẩn thận cái đầu của ngươi...";

        [TextArea(2, 4)]
        [SerializeField] private string winRewardLine = "Ngươi làm ta bất ngờ đấy! Giữ đúng lời hứa, hãy chọn một món ngươi muốn:";

        [TextArea(2, 4)]
        [SerializeField] private string losePunishLine = "Ngươi đã sai quá nhiều... Ta đã cảnh báo là lấy mạng đổi mà!";

        [TextArea(2, 4)]
        [SerializeField] private string elevatorQuestLine = "Thang máy đó cần 3 linh kiện điều khiển phụ. Đi nào, ta sẽ đi cùng bảo vệ ngươi và chỉ chỗ tìm!";

        [Header("Trading Desk (Bàn Trade liên kết)")]
        [Tooltip("Bàn thương nhân chứa 3 vật phẩm và điểm đứng của Pangea")]
        [SerializeField] private TradingDesk tradingDesk;
        [SerializeField] private GameObject knifeInHand;
        [SerializeField] private ItemDefinition secretKnifeReward;

        [Header("Quiz Timer & Lockdown Settings")]
        [Tooltip("Thời gian tối đa để trả lời mỗi câu đố (giây)")]
        [SerializeField] private float questionTimeLimit = 15f;
        private Coroutine timerCoroutine;
        private Coroutine attackCoroutine;
        private float remainingTimer;

        [Header("Combat & Chase Settings")]
        [SerializeField] private float walkSpeed = 2.0f;
        [SerializeField] private float chaseSpeed = 5.0f;
        [SerializeField] private float attackRange = 1.8f;
        [SerializeField] private float attackDamage = 35f;

        [Header("Companion Settings")]
        [SerializeField] private float followDistance = 2.5f;

        // References
        private Transform playerTransform;
        private TER.TDKHOA.Items.Inventory playerInventory;
        private Vector3 initialDeskPosition;
        private Quaternion initialDeskRotation;

        // Camera & Cursor References (Giống Level 29)
        private Camera conversationCamera;
        private Quaternion savedCameraRotation;
        private CursorLockMode savedCursorLock;
        private bool savedCursorVisible;
        private bool ownsLock;

        // State Machine
        private TraderState currentState = TraderState.IdleAtDesk;
        private bool isFollowingCompanion = false;
        private bool isCompanionModeActive = false;
        private List<TradeQuizItem> activeQuizQuestions = new List<TradeQuizItem>();
        private int currentQuestionIndex = 0;
        private int correctAnswersCount = 0;
        private int wrongAnswersCount = 0;

        // Animator Hashes
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int IsHoldingKnifeHash = Animator.StringToHash("IsHoldingKnife");
        private static readonly int AttackTriggerHash = Animator.StringToHash("Attack");

        // IInteractable Implementation
        public string Prompt => "Nhấn E — Nói chuyện với Pangea";

        public bool CanInteract(InteractionContext context)
        {
            return isActiveAndEnabled &&
                   (currentState == TraderState.IdleAtDesk || currentState == TraderState.ReturningToDesk ||
                    currentState == TraderState.CompanionFollow || currentState == TraderState.CompanionWaiting) &&
                   !PlayerInteractionLock.IsBusy &&
                   (dialogueUI == null || !dialogueUI.IsOpen);
        }

        public bool HasAllElevatorParts()
        {
            if (playerInventory == null || playerInventory.Items == null) return false;
            if (elevatorPartItemIds == null || elevatorPartItemIds.Length == 0) return false;

            int foundCount = 0;
            foreach (var reqId in elevatorPartItemIds)
            {
                if (string.IsNullOrEmpty(reqId)) continue;
                bool hasThis = false;
                foreach (var item in playerInventory.Items)
                {
                    if (item != null && (item.Id == reqId || item.name == reqId || item.DisplayName == reqId))
                    {
                        hasThis = true;
                        break;
                    }
                }
                if (hasThis) foundCount++;
            }
            return foundCount >= elevatorPartItemIds.Length;
        }

        public bool IsElevatorCurrentlyBroken()
        {
            // Nếu inventory đã có đủ 3 linh kiện thang máy thì coi như đã sửa -> quay về Normal
            if (HasAllElevatorParts())
            {
                return false;
            }

            // Mặc định lúc mở đầu game là ElevatorBroken (true)
            return isElevatorBrokenFound;
        }

        private void Awake()
        {
            // Reset các cờ static để khi chạy thử lại trong Unity Editor không bị giữ trạng thái cũ
            quizDefeatAttempts = 0;
            hasCompletedTradeQuiz = false;
            isElevatorBrokenFound = true;
            isCompanionModeActive = false;

            if (agent == null) agent = GetComponent<NavMeshAgent>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (movement == null) movement = GetComponent<NPCMovement>();
            if (stateAnimation == null) stateAnimation = GetComponent<NPCStateAnimation>();

            initialDeskPosition = transform.position;
            initialDeskRotation = transform.rotation;

            if (tradingDesk == null)
                tradingDesk = FindFirstObjectByType<TradingDesk>();

            if (tradingDesk != null && tradingDesk.HasStandPoint)
            {
                initialDeskPosition = tradingDesk.StandPosition;
                initialDeskRotation = tradingDesk.StandRotation;
            }

            if (dialogueUI == null)
            {
                if (transform.parent != null)
                    dialogueUI = transform.parent.GetComponentInChildren<NPCDialogueUI>(true);
                if (dialogueUI == null)
                    dialogueUI = FindFirstObjectByType<NPCDialogueUI>(FindObjectsInactive.Include);
            }

            if (greetingNode == null && normalConversation != null)
                greetingNode = normalConversation.OpeningNode;
            if (elevatorBrokenGreetingNode == null && elevatorBrokenConversation != null)
                elevatorBrokenGreetingNode = elevatorBrokenConversation.OpeningNode;
        }

        private void Start()
        {
            if (dialogueUI != null)
            {
                dialogueUI.ExitRequested += HandleDialogueClosed;
                dialogueUI.Closed += HandleDialogueClosed;
            }

            SetHoldingKnife(false);
        }

        private void OnDestroy()
        {
            if (dialogueUI != null)
            {
                dialogueUI.ExitRequested -= HandleDialogueClosed;
                dialogueUI.Closed -= HandleDialogueClosed;
            }
        }

        private void Update()
        {
            // Cho phép người chơi nhấn Escape để đóng hội thoại nhanh khi đang trò chuyện
            if (currentState == TraderState.Talking && UnityEngine.Input.GetKeyDown(KeyCode.Escape))
            {
                HandleDialogueClosed();
            }

            // Cập nhật tốc độ di chuyển cho Animator
            if (animator != null && agent != null)
            {
                float currentSpeed = agent.velocity.magnitude;
                animator.SetFloat(SpeedHash, currentSpeed);
            }

            // Xử lý hành vi Rượt đuổi khi thua cuộc
            if (currentState == TraderState.ChasingPlayer && playerTransform != null)
            {
                UpdateChaseBehavior();
            }
            // Xử lý hành vi Đồng hành theo sau Player
            else if (currentState == TraderState.CompanionFollow && playerTransform != null)
            {
                UpdateCompanionBehavior();
            }
            // Xử lý hành vi Đứng đợi tại chỗ (không dịch chuyển, không đi đâu)
            else if (currentState == TraderState.CompanionWaiting)
            {
                if (agent != null && !agent.isStopped)
                {
                    agent.isStopped = true;
                    agent.ResetPath();
                }
            }
            // Xử lý hành vi Quay về bàn ngồi
            else if (currentState == TraderState.ReturningToDesk)
            {
                UpdateReturnBehavior();
            }
        }

        private void LateUpdate()
        {
            if (currentState == TraderState.Talking || currentState == TraderState.QuizPlaying || currentState == TraderState.RewardSelection)
            {
                FacePlayer();

                if (conversationCamera != null && conversationCamera.isActiveAndEnabled)
                {
                    Vector3 target = faceTarget != null
                        ? faceTarget.position
                        : transform.position + Vector3.up * 1.4f;

                    Vector3 direction = target - conversationCamera.transform.position;
                    if (direction.sqrMagnitude > 0.001f)
                    {
                        conversationCamera.transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
                    }
                }
            }
        }

        private static Camera FindPlayerCamera(GameObject playerObject)
        {
            if (playerObject == null) return Camera.main;
            foreach (Camera camera in playerObject.GetComponentsInChildren<Camera>())
            {
                if (camera.isActiveAndEnabled)
                    return camera;
            }
            return Camera.main;
        }

        private void FacePlayer()
        {
            if (playerTransform == null) return;
            Vector3 direction = playerTransform.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
            }
        }

        private void ReleasePlayerInteractionLock()
        {
            if (ownsLock)
            {
                PlayerInteractionLock.SetBusy(false);
                ownsLock = false;
            }

            if (conversationCamera != null)
            {
                conversationCamera.transform.localRotation = savedCameraRotation;
                conversationCamera = null;
            }

            Cursor.lockState = savedCursorLock;
            Cursor.visible = savedCursorVisible;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context)) return;

            // Nếu người chơi bắt chuyện khi Pangea đang trên đường đi bộ về bàn, lập tức dừng và snap về bàn
            if (currentState == TraderState.ReturningToDesk)
            {
                StopAttackRoutine();
                ResetToDesk();
            }

            if (context != null && context.Player != null)
            {
                playerTransform = context.Player.transform;
                playerInventory = context.Player.GetComponent<TER.TDKHOA.Items.Inventory>();
                if (playerInventory == null)
                    playerInventory = context.Player.GetComponentInChildren<TER.TDKHOA.Items.Inventory>();

                conversationCamera = FindPlayerCamera(context.Player);
                if (conversationCamera != null)
                {
                    savedCameraRotation = conversationCamera.transform.localRotation;
                }
            }

            savedCursorLock = Cursor.lockState;
            savedCursorVisible = Cursor.visible;

            ownsLock = true;
            PlayerInteractionLock.SetBusy(true);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // Nếu đang trong chế độ đồng hành (đang đi theo hoặc đang đứng đợi)
            if (isCompanionModeActive || currentState == TraderState.CompanionFollow || currentState == TraderState.CompanionWaiting)
            {
                if (movement != null)
                    movement.StopMoving();
                else if (agent != null)
                {
                    agent.isStopped = true;
                    agent.ResetPath();
                }

                currentState = TraderState.Talking;

                if (stateAnimation != null)
                    stateAnimation.PlayTalking();

                FacePlayer();
                ShowCompanionDialogue();
                return;
            }

            currentState = TraderState.Talking;

            if (stateAnimation != null)
                stateAnimation.PlayTalking();

            FacePlayer();
            ShowMainMenuDialogue();
        }

        #region DIALOGUE MAIN MENU

        private void ShowMainMenuDialogue()
        {
            if (dialogueUI == null)
            {
                if (transform.parent != null)
                    dialogueUI = transform.parent.GetComponentInChildren<NPCDialogueUI>(true);
                if (dialogueUI == null)
                    dialogueUI = FindFirstObjectByType<NPCDialogueUI>(FindObjectsInactive.Include);
            }
            if (dialogueUI == null) return;

            // Nếu đang trong trạng thái đồng hành theo người chơi
            if (isCompanionModeActive || isFollowingCompanion || currentState == TraderState.CompanionWaiting)
            {
                ShowCompanionDialogue();
                return;
            }

            // Kiểm tra trạng thái thang máy (mặc định mở đầu là hỏng, trừ khi inventory có đủ 3 linh kiện)
            bool elevatorBroken = IsElevatorCurrentlyBroken();

            // Nếu ĐÃ hoàn thành cuộc chơi trade -> KHÔNG BAO GIỜ hiển thị lựa chọn Trade nữa!
            if (hasCompletedTradeQuiz)
            {
                string postGreeting = elevatorBroken
                    ? "Cuộc giao dịch đã hoàn tất. Ngươi cần giúp gì về chiếc thang máy bị hỏng không?"
                    : "Cuộc giao dịch đã hoàn tất. Chúc ngươi may mắn sống sót thoát khỏi nơi này.";

                List<string> postOptions = new List<string>();
                if (elevatorBroken)
                {
                    postOptions.Add("Thang máy bị kẹt cứng rồi, cậu sửa được không?");
                }

                dialogueUI.Open(speakerName, postGreeting, () =>
                {
                    dialogueUI.ShowOptions(postOptions, (choiceIndex) =>
                    {
                        if (choiceIndex == 0 && elevatorBroken)
                        {
                            StartElevatorRepairQuestDirect();
                        }
                    }, "Tạm biệt (Rời đi)");
                });
                return;
            }

            // NẾU ĐÃ THẤT BẠI 1 LẦN -> CHO NGƯỜI CHƠI CƠ HỘI LẦN 2!
            if (quizDefeatAttempts == 1)
            {
                string secondChanceGreeting = "Vẫn còn lết về đây được sao? Ta cho ngươi CƠ HỘI THỨ HAI và cũng là cuối cùng. Nhưng nếu lần này ngươi còn thất bại, ta sẽ truy sát ngươi tới cùng trời cuối đất!";
                List<string> retryOptions = new List<string>
                {
                    "Trade đồ với tôi (Cơ hội lần 2)"
                };
                if (elevatorBroken)
                {
                    retryOptions.Add("Thang máy bị kẹt cứng rồi, cậu sửa được không?");
                }

                dialogueUI.Open(speakerName, secondChanceGreeting, () =>
                {
                    dialogueUI.ShowOptions(retryOptions, (choiceIndex) =>
                    {
                        if (choiceIndex == 0)
                        {
                            StartQuizMode();
                        }
                        else if (choiceIndex == 1 && elevatorBroken)
                        {
                            StartElevatorRepairQuestDirect();
                        }
                    }, "Tạm biệt (Rời đi)");
                });
                return;
            }

            // Nếu CHƯA hoàn thành cuộc chơi và chưa từng thất bại, có Node kịch bản (ScriptableObject) như Level 29
            NPCDialogueNode nodeToUse = elevatorBroken ? elevatorBrokenGreetingNode : greetingNode;
            if (nodeToUse != null && nodeToUse.IsConfigured)
            {
                dialogueUI.ChoiceSelected += HandleNodeChoiceSelected;
                dialogueUI.Open(speakerName, nodeToUse);
                return;
            }

            string greeting;
            List<string> options = new List<string>();

            if (!elevatorBroken)
            {
                greeting = !string.IsNullOrEmpty(greetingNormal) ? greetingNormal : "Ngươi muốn đổi chác sao? Hãy cẩn thận với những gì ngươi mong ước...";
                options.Add("Trade đồ với tôi (Bắt đầu đố vui)");
            }
            else
            {
                greeting = !string.IsNullOrEmpty(greetingElevatorBroken) ? greetingElevatorBroken : "Thang máy đã bị hỏng rồi sao? Ngươi cần sự giúp đỡ của ta, hay vẫn muốn thử vận may đổi chác?";
                options.Add("Trade đồ với tôi (Bắt đầu đố vui)");
                options.Add("Thang máy bị kẹt cứng rồi, cậu sửa được không?");
            }

            dialogueUI.Open(speakerName, greeting, () =>
            {
                dialogueUI.ShowOptions(options, (choiceIndex) =>
                {
                    if (choiceIndex == 0)
                    {
                        StartQuizMode();
                    }
                    else if (choiceIndex == 1 && elevatorBroken)
                    {
                        StartElevatorRepairQuestDirect();
                    }
                }, "Tạm biệt (Rời đi)");
            });
        }

        private void ShowCompanionDialogue()
        {
            if (dialogueUI == null) return;

            bool isWaiting = (currentState == TraderState.CompanionWaiting || !isFollowingCompanion);
            string line = isWaiting
                ? "Ta đang đứng đợi ở đây. Cần tìm đủ 3 linh kiện để sửa thang máy. Ngươi muốn ta tiếp tục đi cùng chứ?"
                : "Ta đang đi cùng ngươi đây. Cần tìm đủ 3 linh kiện để sửa thang máy.";

            List<string> options = new List<string>();
            if (isWaiting)
            {
                options.Add("Tiếp tục đi thôi!");
                options.Add("Cứ đứng đợi ở đây nhé");
            }
            else
            {
                options.Add("Tiếp tục đi thôi");
                options.Add("Đợi ở đây một chút");
            }

            // Chỉ cho phép đố vui nếu chưa hoàn thành cuộc chơi
            if (!hasCompletedTradeQuiz)
            {
                options.Add("Trade đồ với tôi (Bắt đầu đố vui)");
            }

            dialogueUI.Open(speakerName, line, () =>
            {
                dialogueUI.ShowOptions(options, (choiceIndex) =>
                {
                    if (choiceIndex == 0)
                    {
                        // Tiếp tục đồng hành theo người chơi
                        isFollowingCompanion = true;
                        currentState = TraderState.CompanionFollow;
                        if (movement != null && playerTransform != null)
                        {
                            movement.FollowPlayer(playerTransform);
                        }
                        else if (agent != null)
                        {
                            agent.isStopped = false;
                            agent.speed = walkSpeed;
                            agent.stoppingDistance = followDistance;
                        }
                        HandleDialogueClosed();
                    }
                    else if (choiceIndex == 1)
                    {
                        // Dừng đồng hành, đứng đợi ngay tại vị trí hiện tại! TUYỆT ĐỐI KHÔNG quay về bàn
                        isFollowingCompanion = false;
                        currentState = TraderState.CompanionWaiting;
                        if (movement != null) movement.StopMoving();
                        else if (agent != null)
                        {
                            agent.isStopped = true;
                            agent.ResetPath();
                        }
                        if (stateAnimation != null) stateAnimation.ReturnToIdle();
                        HandleDialogueClosed();
                    }
                    else if (choiceIndex == 2 && !hasCompletedTradeQuiz)
                    {
                        StartQuizMode();
                    }
                }, "Tạm biệt");
            });
        }

        private void HandleNodeChoiceSelected(NPCDialogueChoice choice)
        {
            if (dialogueUI != null)
                dialogueUI.ChoiceSelected -= HandleNodeChoiceSelected;

            if (choice == null || choice.Option == null) return;

            // Kiểm tra Action trên Node (Ví dụ: FollowPlayer = 1)
            if (choice.Action == NPCDialogueChoiceAction.FollowPlayer)
            {
                StartElevatorRepairQuestDirect();
                return;
            }

            string optId = choice.Option.Id != null ? choice.Option.Id.ToLower() : "";
            string optName = choice.Option.DisplayName != null ? choice.Option.DisplayName.ToLower() : "";

            // 1. Nếu lựa chọn này có Node con tiếp theo -> Hiển thị Node tiếp theo!
            if (choice.NextNode != null && choice.NextNode.IsConfigured)
            {
                dialogueUI.ChoiceSelected += HandleNodeChoiceSelected;
                dialogueUI.ShowNode(choice.NextNode);
                return;
            }

            // 2. Nếu là Node lá: Bắt đầu đố vui (như sau khi đọc xong luật chơi)
            if (optId.Contains("ready") || optId.Contains("quiz") || optId.Contains("trade") ||
                optName.Contains("sẵn sàng") || optName.Contains("câu đố"))
            {
                StartQuizModeDirect();
            }
            // 3. Nếu là lựa chọn Sửa Thang Máy
            else if (optId.Contains("elevator") || optId.Contains("thang") || optId.Contains("follow") ||
                     optName.Contains("thang máy") || optName.Contains("sửa") || optName.Contains("đi thôi"))
            {
                StartElevatorRepairQuestDirect();
            }
            else
            {
                HandleDialogueClosed();
            }
        }

        private void StartQuizModeDirect()
        {
            StopQuestionTimer();
            StopAttackRoutine();

            currentState = TraderState.QuizPlaying;
            correctAnswersCount = 0;
            wrongAnswersCount = 0;
            currentQuestionIndex = 0;

            if (dialogueUI != null)
                dialogueUI.AllowExit = false;

            SetHoldingKnife(false); // Dao luôn tắt khi bắt đầu đố vui

            dialogueUI.SetLine("Đang tập trung suy nghĩ câu đố...", null);

            if (PangeaAIManager.Instance != null)
            {
                PangeaAIManager.Instance.GenerateTradeQuiz((questions) =>
                {
                    activeQuizQuestions = questions;
                    AskCurrentQuestion();
                });
            }
            else
            {
                activeQuizQuestions = PangeaOfflineQuizBank.GetRandomQuestions(3);
                AskCurrentQuestion();
            }
        }

        #endregion

        #region QUIZ SYSTEM (GEMINI + OFFLINE FALLBACK)

        private void StartQuizMode()
        {
            StopQuestionTimer();
            StopAttackRoutine();

            currentState = TraderState.QuizPlaying;
            correctAnswersCount = 0;
            wrongAnswersCount = 0;
            currentQuestionIndex = 0;

            // KHÓA THOÁT: Người chơi không thể tắt hội thoại giữa chừng!
            if (dialogueUI != null)
                dialogueUI.AllowExit = false;

            SetHoldingKnife(false); // Dao luôn tắt khi bắt đầu đố vui

            string intro = !string.IsNullOrEmpty(quizRulesLine) ? quizRulesLine : "Luật chơi rất đơn giản: Trả lời đúng 2 trên 3 câu hỏi của ta thì ngươi được quyền chọn 1 món đồ. Còn nếu sai... ta sẽ lấy mạng ngươi để đổi lại!";
            dialogueUI.SetLine(intro, () =>
            {
                FetchQuizPackageAndStart();
            });
        }

        private void FetchQuizPackageAndStart()
        {
            dialogueUI.ShowOptions(new string[] { "Tôi đã sẵn sàng, ra câu đố đi!" }, (choice) =>
            {
                dialogueUI.SetLine("Đang tập trung suy nghĩ câu đố...", null);

                // Ủy thác cho PangeaAIManager (trên Pangea_Manager) gọi Gemini và parse JSON câu đố
                if (PangeaAIManager.Instance != null)
                {
                    PangeaAIManager.Instance.GenerateTradeQuiz((questions) =>
                    {
                        activeQuizQuestions = questions;
                        AskCurrentQuestion();
                    });
                }
                else
                {
                    activeQuizQuestions = PangeaOfflineQuizBank.GetRandomQuestions(3);
                    AskCurrentQuestion();
                }
            }, "");
        }

        private void AskCurrentQuestion()
        {
            StopQuestionTimer();

            if (activeQuizQuestions == null || activeQuizQuestions.Count == 0)
            {
                Debug.LogWarning("[PANGEA] activeQuizQuestions rỗng -> Tự động nạp ngân hàng Offline fallback!");
                activeQuizQuestions = PangeaOfflineQuizBank.GetRandomQuestions(3);
            }

            if (currentQuestionIndex >= activeQuizQuestions.Count)
            {
                EvaluateQuizOutcome();
                return;
            }

            var q = activeQuizQuestions[currentQuestionIndex];
            string baseQuestionText = $"[Câu {currentQuestionIndex + 1}/3]: {q.question}\n(Tỷ số: Đúng {correctAnswersCount} | Sai {wrongAnswersCount})";

            // Hiển thị chữ chạy câu hỏi. CHỈ BẮT ĐẦU ĐẾM GIỜ VÀ HIỆN NÚT ĐÁP ÁN KHI DÒNG TEXT ĐÃ HIỆN HẾT
            dialogueUI.SetLine(baseQuestionText, () =>
            {
                // Bắt đầu đếm ngược 15s sau khi text câu hỏi đã xuất hiện hoàn toàn
                StartQuestionTimer(baseQuestionText);

                // Hiển thị 4 phương án trả lời A, B, C, D
                dialogueUI.ShowOptions(q.options, (selectedOptionIndex) =>
                {
                    StopQuestionTimer();

                    bool isCorrect = (selectedOptionIndex == q.correctIndex);
                    if (isCorrect)
                    {
                        correctAnswersCount++;
                        string fb = !string.IsNullOrEmpty(correctFeedbackLine) ? correctFeedbackLine : "Khá lắm! Ngươi trả lời chính xác.";
                        dialogueUI.SetLine(fb, () =>
                        {
                            currentQuestionIndex++;
                            CheckNextOrEndQuiz();
                        });
                    }
                    else
                    {
                        wrongAnswersCount++;
                        string fb = !string.IsNullOrEmpty(wrongFeedbackLine) ? wrongFeedbackLine : "Sai rồi! Hãy cẩn thận cái đầu của ngươi...";
                        dialogueUI.SetLine(fb, () =>
                        {
                            currentQuestionIndex++;
                            CheckNextOrEndQuiz();
                        });
                    }
                }, "");
            });
        }

        private void StartQuestionTimer(string baseText)
        {
            StopQuestionTimer();
            if (questionTimeLimit > 0f)
            {
                timerCoroutine = StartCoroutine(QuestionTimerRoutine(baseText));
            }
        }

        private void StopQuestionTimer()
        {
            if (timerCoroutine != null)
            {
                StopCoroutine(timerCoroutine);
                timerCoroutine = null;
            }
        }

        private IEnumerator QuestionTimerRoutine(string baseText)
        {
            remainingTimer = questionTimeLimit;
            while (remainingTimer > 0f)
            {
                if (dialogueUI != null)
                {
                    dialogueUI.UpdateDialogueText($"{baseText}\n\n⏱️ <color=#FF4444><b>[Thời gian còn lại: {Mathf.CeilToInt(remainingTimer)}s]</b></color>");
                }
                yield return new WaitForSeconds(1f);
                remainingTimer -= 1f;
            }

            OnQuestionTimeOut();
        }

        private void OnQuestionTimeOut()
        {
            StopQuestionTimer();
            wrongAnswersCount++;

            Debug.Log("[PANGEA] Người chơi đã hết thời gian trả lời câu đố -> Tính là 1 câu sai!");

            dialogueUI.SetLine("Hết giờ rồi! Ngươi đã quá chậm chạp... (Tính là 1 câu sai)", () =>
            {
                currentQuestionIndex++;
                CheckNextOrEndQuiz();
            });
        }

        private void CheckNextOrEndQuiz()
        {
            // Kiểm tra thắng sớm (đúng 2 câu)
            if (correctAnswersCount >= 2)
            {
                EvaluateQuizOutcome();
                return;
            }

            // Kiểm tra thua sớm (sai 2 câu)
            if (wrongAnswersCount >= 2)
            {
                EvaluateQuizOutcome();
                return;
            }

            AskCurrentQuestion();
        }

        private void EvaluateQuizOutcome()
        {
            StopQuestionTimer();

            if (correctAnswersCount >= 2)
            {
                HandleQuizVictory();
            }
            else
            {
                HandleQuizDefeat();
            }
        }

        #endregion

        #region VICTORY & REWARDS

        private void HandleQuizVictory()
        {
            currentState = TraderState.RewardSelection;
            SetHoldingKnife(false); // Dao luôn tắt khi chiến thắng

            string baseWin = !string.IsNullOrEmpty(winRewardLine) ? winRewardLine : "Ngươi làm ta bất ngờ đấy! Giữ đúng lời hứa, hãy chọn một phần thưởng:";
            string winText = $"{baseWin} (Đúng {correctAnswersCount}/3 câu)";

            List<string> rewardOptions = new List<string>
            {
                "Chọn 1 trong 3 vật phẩm trên bàn",
                "[ĐẶC BIỆT] Tôi muốn con dao trên tay cậu!"
            };

            dialogueUI.SetLine(winText, () =>
            {
                dialogueUI.ShowOptions(rewardOptions, (choiceIndex) =>
                {
                    if (choiceIndex == 0)
                    {
                        ClaimDeskItemReward();
                    }
                    else if (choiceIndex == 1)
                    {
                        ClaimKnifeReward();
                    }
                }, "");
            });
        }

        private void ClaimKnifeReward()
        {
            hasCompletedTradeQuiz = true;

            ItemDefinition chosen = secretKnifeReward;
            if (chosen != null && playerInventory != null)
            {
                playerInventory.Add(chosen);
                Debug.Log($"[PANGEA] Đã trao thưởng con dao: {chosen.DisplayName} cho Player.");
            }

            SetHoldingKnife(false);

            string line = $"Cầm lấy {chosen?.DisplayName ?? "con dao"} này đi. Cuộc giao dịch hoàn tất!";
            dialogueUI.SetLine(line, () =>
            {
                dialogueUI.ShowOptions(new string[] { "Cảm ơn! (Rời đi)" }, (c) =>
                {
                    if (dialogueUI != null)
                    {
                        dialogueUI.AllowExit = true;
                        dialogueUI.Close();
                    }
                    ReleasePlayerInteractionLock();
                    ResetToDesk();
                }, "");
            });
        }

        private void ClaimDeskItemReward()
        {
            hasCompletedTradeQuiz = true;

            string line = "Được thôi! Các lồng kính chắn trên bàn đã được mở ra. Hãy ra bàn và chọn đúng 1 món ngươi muốn!";
            dialogueUI.SetLine(line, () =>
            {
                dialogueUI.ShowOptions(new string[] { "Tôi sẽ ra bàn lấy (Rời đi)" }, (c) =>
                {
                    if (dialogueUI != null)
                    {
                        dialogueUI.AllowExit = true;
                        dialogueUI.Close();
                    }
                    ReleasePlayerInteractionLock();
                    ResetToDesk();

                    // Mở khóa bàn: hạ 3 cylinder xuống để người chơi tự nhặt 1 món
                    if (tradingDesk != null)
                    {
                        tradingDesk.UnlockDeskForReward(() =>
                        {
                            Debug.Log("[PANGEA] Người chơi đã nhặt xong 1 món trên bàn -> Các món còn lại đã bị khóa lồng kính lại!");
                        });
                    }
                }, "");
            });
        }

        #endregion

        #region DEFEAT & ATTACK CHASE

        private void HandleQuizDefeat()
        {
            StopQuestionTimer();
            quizDefeatAttempts++;

            string loseText;
            string optionText;

            if (quizDefeatAttempts == 1)
            {
                loseText = "Ngươi đã sai quá nhiều! Ta cảnh cáo trước bằng một nhát dao... Ngươi chỉ còn đúng MỘT CƠ HỘI CUỐI CÙNG!";
                optionText = "Khoan đã... Á Á Á!";
            }
            else
            {
                loseText = "Ngươi đã lãng phí cơ hội sống duy nhất... Giờ thì nộp mạng ở đây đi!";
                optionText = "Chạy mau!!!";
            }

            dialogueUI.SetLine(loseText, () =>
            {
                dialogueUI.ShowOptions(new string[] { optionText }, (c) =>
                {
                    dialogueUI.Close();
                    StartPunishmentAttack();
                }, "");
            });
        }

        private void StartPunishmentAttack()
        {
            currentState = TraderState.ChasingPlayer;
            SetHoldingKnife(true);
            ReleasePlayerInteractionLock();

            if (agent != null)
            {
                agent.isStopped = false;
                agent.speed = chaseSpeed;
                agent.stoppingDistance = attackRange * 0.8f;
            }
        }

        private void UpdateChaseBehavior()
        {
            if (playerTransform == null || agent == null) return;

            // Nếu người chơi đã chết thì ngừng truy sát và quay về bàn
            var health = playerTransform.GetComponent<HealthComponent>() ??
                         playerTransform.GetComponentInChildren<HealthComponent>() ??
                         playerTransform.GetComponentInParent<HealthComponent>();
            if (health != null && health.IsDead)
            {
                ReturnToDesk();
                return;
            }

            agent.isStopped = false;
            agent.SetDestination(playerTransform.position);

            float distance = Vector3.Distance(transform.position, playerTransform.position);
            if (distance <= attackRange)
            {
                PerformStabAttack();
            }
        }

        private void PerformStabAttack()
        {
            currentState = TraderState.Attacking;

            if (agent != null)
                agent.isStopped = true;

            if (animator != null)
                animator.SetTrigger(AttackTriggerHash);

            StopAttackRoutine();
            attackCoroutine = StartCoroutine(AttackRoutine());
        }

        private void StopAttackRoutine()
        {
            if (attackCoroutine != null)
            {
                StopCoroutine(attackCoroutine);
                attackCoroutine = null;
            }
        }

        private IEnumerator AttackRoutine()
        {
            yield return new WaitForSeconds(0.4f);

            // Gây sát thương lên người chơi
            if (playerTransform != null)
            {
                var damageable = playerTransform.GetComponent<IDamageable>() ??
                                 playerTransform.GetComponentInChildren<IDamageable>() ??
                                 playerTransform.GetComponentInParent<IDamageable>();
                if (damageable != null)
                {
                    damageable.TakeDamage(attackDamage, gameObject);
                    Debug.Log($"<color=#FF3333>[PANGEA]</color> Đã gây {attackDamage} sát thương lên người chơi qua IDamageable!");
                }
                else
                {
                    var health = playerTransform.GetComponent<HealthComponent>() ??
                                 playerTransform.GetComponentInChildren<HealthComponent>() ??
                                 playerTransform.GetComponentInParent<HealthComponent>();
                    if (health != null)
                    {
                        health.TakeDamage(attackDamage, gameObject);
                        Debug.Log($"<color=#FF3333>[PANGEA]</color> Đã gây {attackDamage} sát thương lên người chơi qua HealthComponent!");
                    }
                    else
                    {
                        Debug.LogWarning("[PANGEA] Không tìm thấy HealthComponent hoặc IDamageable trên Player để trừ máu! Hãy chắc chắn Player đã có script HealthComponent.");
                    }
                }
            }

            // Chờ animation đâm hoàn tất
            yield return new WaitForSeconds(1.0f);

            // NẾU LÀ THẤT BẠI LẦN 1: Đâm 1 nhát dằn mặt rồi thong thả quay về bàn (cho cơ hội lần 2)
            if (quizDefeatAttempts <= 1)
            {
                ReturnToDesk();
            }
            // NẾU LÀ THẤT BẠI LẦN 2 TRỞ ĐI: ĐUỔI THEO VÀ TẤN CÔNG TỚI CÙNG, KHÔNG CHẠY VỀ BÀN!
            else
            {
                var health = playerTransform != null
                    ? (playerTransform.GetComponent<HealthComponent>() ??
                       playerTransform.GetComponentInChildren<HealthComponent>() ??
                       playerTransform.GetComponentInParent<HealthComponent>())
                    : null;

                if (health != null && health.IsDead)
                {
                    Debug.Log("<color=#FF3333>[PANGEA]</color> Người chơi đã bị hạ gục! Pangea kết thúc cuộc săn và trở về bàn.");
                    ReturnToDesk();
                }
                else
                {
                    // Chờ thêm 0.5s hồi chiêu rồi tiếp tục lao vào rượt và đâm tiếp!
                    yield return new WaitForSeconds(0.5f);
                    currentState = TraderState.ChasingPlayer;
                    if (agent != null)
                    {
                        agent.isStopped = false;
                        agent.speed = chaseSpeed;
                        agent.stoppingDistance = attackRange * 0.8f;
                    }
                }
            }
        }

        private void ReturnToDesk()
        {
            currentState = TraderState.ReturningToDesk;
            SetHoldingKnife(false);

            if (movement != null)
            {
                movement.MoveTo(initialDeskPosition);
                return;
            }

            if (agent != null)
            {
                agent.isStopped = false;
                agent.speed = walkSpeed;
                agent.stoppingDistance = 0.2f;
                agent.SetDestination(initialDeskPosition);
            }
        }

        private void UpdateReturnBehavior()
        {
            if (movement != null)
            {
                float dist = Vector3.Distance(transform.position, initialDeskPosition);
                if (dist <= 0.6f)
                {
                    movement.StopMoving();
                    ResetToDesk();
                }
                return;
            }

            if (agent == null) return;

            if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.1f)
            {
                ResetToDesk();
            }
        }

        private void ResetToDesk()
        {
            currentState = TraderState.IdleAtDesk;

            StopQuestionTimer();
            StopAttackRoutine();
            ReleasePlayerInteractionLock();

            if (dialogueUI != null)
            {
                dialogueUI.ChoiceSelected -= HandleNodeChoiceSelected;
                dialogueUI.AllowExit = true;
                if (dialogueUI.IsOpen)
                {
                    dialogueUI.Close();
                }
            }

            if (movement != null)
                movement.StopMoving();

            if (agent != null)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            transform.position = initialDeskPosition;
            transform.rotation = initialDeskRotation;

            if (stateAnimation != null)
                stateAnimation.ReturnToIdle();

            SetHoldingKnife(false);
        }

        #endregion

        #region COMPANION ELEVATOR QUEST

        private void StartElevatorRepairQuestDirect()
        {
            isCompanionModeActive = true;
            isFollowingCompanion = true;
            currentState = TraderState.CompanionFollow;
            SetHoldingKnife(false);

            if (dialogueUI != null)
            {
                dialogueUI.ChoiceSelected -= HandleNodeChoiceSelected;
                dialogueUI.Close();
            }

            ReleasePlayerInteractionLock();

            if (movement != null && playerTransform != null)
            {
                movement.FollowPlayer(playerTransform);
            }
            else if (agent != null)
            {
                agent.isStopped = false;
                agent.speed = walkSpeed;
                agent.stoppingDistance = followDistance;
            }
        }

        private void StartElevatorRepairQuest()
        {
            StartElevatorRepairQuestDirect();
        }

        private void UpdateCompanionBehavior()
        {
            if (playerTransform == null) return;

            if (movement != null)
            {
                // NPCMovement đã tự động cập nhật pathing và animation khi FollowPlayer được kích hoạt
                return;
            }

            if (agent == null) return;

            float dist = Vector3.Distance(transform.position, playerTransform.position);
            if (dist > followDistance)
            {
                agent.isStopped = false;
                agent.SetDestination(playerTransform.position);
            }
            else
            {
                agent.isStopped = true;
            }
        }

        #endregion

        private void SetHoldingKnife(bool holding)
        {
            if (animator != null)
            {
                animator.SetBool(IsHoldingKnifeHash, holding);
            }

            if (knifeInHand != null)
            {
                knifeInHand.SetActive(holding);
            }
        }

        private void HandleDialogueClosed()
        {
            // Trong lúc đang Quiz, tuyệt đối không cho phép thoát giữa chừng!
            if (currentState == TraderState.QuizPlaying)
            {
                return;
            }

            if (dialogueUI != null)
            {
                dialogueUI.ChoiceSelected -= HandleNodeChoiceSelected;
                if (dialogueUI.IsOpen)
                {
                    dialogueUI.Close();
                }
            }

            ReleasePlayerInteractionLock();

            if (currentState == TraderState.Talking)
            {
                if (stateAnimation != null)
                    stateAnimation.ReturnToIdle();

                if (isCompanionModeActive)
                {
                    if (isFollowingCompanion)
                    {
                        currentState = TraderState.CompanionFollow;
                        if (movement != null && playerTransform != null)
                        {
                            movement.FollowPlayer(playerTransform);
                        }
                        else if (agent != null)
                        {
                            agent.isStopped = false;
                            agent.speed = walkSpeed;
                            agent.stoppingDistance = followDistance;
                        }
                    }
                    else
                    {
                        // ĐỨNG YÊN TẠI VỊ TRÍ HIỆN TẠI, TUYỆT ĐỐI KHÔNG GỌI ResetToDesk()
                        currentState = TraderState.CompanionWaiting;
                        if (movement != null) movement.StopMoving();
                        else if (agent != null)
                        {
                            agent.isStopped = true;
                            agent.ResetPath();
                        }
                    }
                }
                else
                {
                    ResetToDesk();
                }
            }
        }
    }
}

