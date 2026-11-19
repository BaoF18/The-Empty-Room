using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TER.Interaction;
using TER.Player.Core;
using TER.Items;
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
    /// - Quản lý tương tác phím [E] và Menu phân nhánh hội thoại.
    /// - Điều phối các Sub-Handlers: PangeaQuizHandler, PangeaCombatHandler, PangeaCompanionHandler.
    /// - Quản lý trạng thái State Machine tổng thể.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class PangeaTraderController : MonoBehaviour, IInteractable
    {
        // Cờ đánh dấu phát hiện thang máy bị hỏng (Mốc 1: false, Mốc 2: true)
        public static bool isElevatorBrokenFound = false;

        // Cờ đánh dấu đã hoàn thành quiz
        public static bool hasCompletedTradeQuiz => PangeaQuizHandler.hasCompletedTradeQuiz;
        public static int quizDefeatAttempts => PangeaQuizHandler.quizDefeatAttempts;

        [Header("Sub-Handlers (Kéo thả từ Inspector)")]
        [SerializeField] private PangeaQuizHandler quizHandler;
        [SerializeField] private PangeaCombatHandler combatHandler;
        [SerializeField] private PangeaCompanionHandler companionHandler;

        [Header("Core NPC Components (Kéo thả Inspector)")]
        [SerializeField] private NPCDialogueUI dialogueUI;
        [SerializeField] private NPCMovement movement;
        [SerializeField] private NPCStateAnimation stateAnimation;
        [SerializeField] private Animator animator;
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private string speakerName = "Pangea";

        [Header("Camera & Focus Settings")]
        [Tooltip("Điểm nhìn vào mặt/đầu của Pangea (TargetPoint) khi camera khóa hội thoại")]
        [SerializeField] private Transform faceTarget;

        [Header("Trading Desk & Position")]
        [Tooltip("Bàn giao dịch. Nếu để trống, script sẽ tự động tìm và snap tới TradingDesk khi WorldGenerator sinh phòng.")]
        [SerializeField] private TradingDesk tradingDesk;

        [Header("Dialogue Script Lines")]
        [TextArea(2, 4)]
        [SerializeField] private string greetingNormal = "Ngươi muốn đổi chác sao? Hãy cẩn thận với những gì ngươi mong ước...";

        [TextArea(2, 4)]
        [SerializeField] private string greetingElevatorBroken = "Thang máy đã bị hỏng rồi sao? Ngươi cần sự giúp đỡ của ta, hay vẫn muốn thử vận may đổi chác?";

        [TextArea(2, 4)]
        [SerializeField] private string elevatorQuestLine = "Thang máy đó cần 3 linh kiện điều khiển phụ. Hãy đi tìm và gom đủ 3 món về đây, ta sẽ đi cùng ngươi để sửa nó!";

        // Trạng thái hiện tại
        private TraderState currentState = TraderState.IdleAtDesk;
        public TraderState State => currentState;

        // Vị trí gốc sau bàn giao dịch
        private Vector3 initialDeskPosition;
        private Quaternion initialDeskRotation;

        // References
        private Transform playerTransform;
        private TER.Items.Inventory playerInventory;

        // Camera & Cursor Lock
        private Camera conversationCamera;
        private Quaternion savedCameraRotation;
        private CursorLockMode savedCursorLock;
        private bool savedCursorVisible;
        private bool ownsLock;

        #region IInteractable Implementation

        public string Prompt
        {
            get
            {
                if (currentState == TraderState.QuizPlaying) return "Đang trả lời câu đố...";
                if (currentState == TraderState.ChasingPlayer || currentState == TraderState.Attacking) return "Pangea đang giận dữ!";
                if (currentState == TraderState.CompanionFollow) return "[E] Nói chuyện với Pangea";
                return "[E] Giao dịch / Nói chuyện";
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            if (currentState == TraderState.QuizPlaying ||
                currentState == TraderState.ChasingPlayer ||
                currentState == TraderState.Attacking ||
                currentState == TraderState.RepairingElevator)
            {
                return false;
            }
            return true;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context)) return;

            if (context?.Player != null)
            {
                playerTransform = context.Player.transform;
            }

            if (playerTransform == null)
            {
                playerTransform = GameObject.FindGameObjectWithTag("Player")?.transform;
            }

            playerInventory = context?.Inventory ??
                              context?.Player?.GetComponent<TER.Items.Inventory>() ??
                              context?.Player?.GetComponentInChildren<TER.Items.Inventory>() ??
                              context?.Player?.GetComponentInParent<TER.Items.Inventory>() ??
                              PangeaCompanionHandler.FindPlayerInventory();

            StartConversation();
        }

        #endregion

        private void Awake()
        {
            // Reset cờ static khi bắt đầu play session mới
            isElevatorBrokenFound = false;
            PangeaCompanionHandler.isElevatorBrokenFound = false;
            PangeaCompanionHandler.isRepairQuestAccepted = false;
            PangeaQuizHandler.hasCompletedTradeQuiz = false;
            PangeaQuizHandler.quizDefeatAttempts = 0;

            initialDeskPosition = transform.position;
            initialDeskRotation = transform.rotation;

            if (agent == null)
                agent = GetComponent<NavMeshAgent>();

            // Tắt agent khi Pangea ở quầy để tránh lỗi NavMesh chưa sẵn sàng lúc map khởi tạo
            if (agent != null)
            {
                agent.enabled = false;
            }

            // Đăng ký nhận sự kiện khi TradingDesk được sinh ra tại Runtime bởi WorldGenerator
            TradingDesk.OnTradingDeskSpawned += HandleTradingDeskSpawned;

            if (TradingDesk.Instance != null)
            {
                HandleTradingDeskSpawned(TradingDesk.Instance);
            }
            else if (tradingDesk != null)
            {
                HandleTradingDeskSpawned(tradingDesk);
            }
        }

        private void Start()
        {
            if (dialogueUI != null)
            {
                dialogueUI.ExitRequested += HandleDialogueClosed;
                dialogueUI.Closed += HandleDialogueClosed;
            }

            // Fallback: nếu WorldGenerator chưa kịp gọi event thì coroutine sẽ quét tìm bàn
            if (tradingDesk == null)
            {
                StartCoroutine(WaitForTradingDeskRoutine());
            }
        }

        private void OnDestroy()
        {
            TradingDesk.OnTradingDeskSpawned -= HandleTradingDeskSpawned;

            if (dialogueUI != null)
            {
                dialogueUI.ExitRequested -= HandleDialogueClosed;
                dialogueUI.Closed -= HandleDialogueClosed;
            }
        }

        private void HandleTradingDeskSpawned(TradingDesk desk)
        {
            if (desk == null) return;
            tradingDesk = desk;

            Vector3 targetPos = desk.StandPosition;
            Quaternion targetRot = desk.StandRotation;

            // Snap an toàn lên sàn NavMesh nếu đã có
            if (UnityEngine.AI.NavMesh.SamplePosition(targetPos, out UnityEngine.AI.NavMeshHit hit, 2.5f, UnityEngine.AI.NavMesh.AllAreas))
            {
                targetPos = hit.position;
            }

            initialDeskPosition = targetPos;
            initialDeskRotation = targetRot;

            // Nếu Pangea đang ở quầy giao dịch thì teleport tới đúng vị trí bên trái bàn mới sinh
            if (currentState == TraderState.IdleAtDesk)
            {
                transform.position = initialDeskPosition;
                transform.rotation = initialDeskRotation;
                Debug.Log($"<color=cyan>[PANGEA]</color> Đã tự động kết nối và định vị Pangea đứng BÊN TRÁI chiếc bàn TradingDesk tại {initialDeskPosition}");
            }
        }

        private IEnumerator WaitForTradingDeskRoutine()
        {
            while (tradingDesk == null)
            {
                TradingDesk foundDesk = FindFirstObjectByType<TradingDesk>();
                if (foundDesk != null)
                {
                    HandleTradingDeskSpawned(foundDesk);
                    yield break;
                }
                yield return null;
            }
        }

        private void Update()
        {
            // Ủy thác Combat cập nhật
            if (combatHandler != null && (currentState == TraderState.ChasingPlayer || currentState == TraderState.Attacking || currentState == TraderState.ReturningToDesk))
            {
                combatHandler.UpdateCombatBehavior();
            }
            // Ủy thác Companion cập nhật
            else if (companionHandler != null && currentState == TraderState.CompanionFollow)
            {
                companionHandler.UpdateCompanionBehavior();
            }

            // Xoay mặt khi đang nói chuyện
            if (currentState == TraderState.Talking && playerTransform != null)
            {
                FacePlayer();
            }
        }

        #region DIALOGUE & INTERACTION SYSTEM

        private void StartConversation()
        {
            currentState = TraderState.Talking;

            if (stateAnimation != null)
                stateAnimation.PlayTalking();

            FacePlayer();

            // Khóa di chuyển & chuột của Player
            PlayerInteractionLock.SetBusy(true);
            ownsLock = true;

            conversationCamera = FindPlayerCamera(playerTransform != null ? playerTransform.gameObject : null);
            if (conversationCamera != null)
            {
                savedCameraRotation = conversationCamera.transform.localRotation;
            }

            savedCursorLock = Cursor.lockState;
            savedCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            OpenMainMenuDialogue();
        }

        private void OpenMainMenuDialogue()
        {
            if (dialogueUI == null) return;

            dialogueUI.AllowExit = true;

            bool isElevatorBroken = IsElevatorCurrentlyBroken();
            bool isQuestAccepted = PangeaCompanionHandler.IsRepairQuestAccepted;

            if (playerInventory == null)
            {
                playerInventory = PangeaCompanionHandler.FindPlayerInventory();
            }

            bool hasParts = companionHandler != null && companionHandler.HasAllElevatorParts(playerInventory);
            int partsCount = companionHandler != null ? companionHandler.GetElevatorPartsCount(playerInventory) : 0;

            // TRƯỜNG HỢP 1: ĐANG TRONG TRẠNG THÁI ĐỒNG HÀNH (ĐANG ĐI THEO)
            if (companionHandler != null && companionHandler.IsCompanionFollowActive)
            {
                string greeting = "Chúng ta đang trên đường tới thang máy. Đừng để lũ quái vật tiếp cận ta nhé!";
                List<string> followOptions = new List<string>
                {
                    "Tiếp tục đi nào!",
                    "Đứng đợi tôi ở đây một chút"
                };

                dialogueUI.Open(speakerName, greeting, () =>
                {
                    dialogueUI.ShowOptions(followOptions, (choice) =>
                    {
                        if (choice == 0)
                        {
                            dialogueUI.Close();
                            ReleasePlayerInteractionLock();
                        }
                        else if (choice == 1)
                        {
                            companionHandler.StopCompanionFollow();
                            dialogueUI.Close();
                            ReleasePlayerInteractionLock();
                        }
                    }, "Đóng");
                });
                return;
            }

            // TRƯỜNG HỢP 2: ĐÃ GOM ĐỦ 3 LINH KIỆN (BẤT KỂ TRƯỚC ĐÓ ĐÃ NHẬN QUEST HAY CHƯA)
            // Khi đủ 3 linh kiện: PANGEA LUÔN LUÔN HIỆN TÙY CHỌN BẮT ĐẦU HỘ TỐNG
            if (hasParts)
            {
                string greeting = "Ngươi đã gom đủ cả 3 linh kiện thang máy rồi sao? Giỏi lắm! Hãy dẫn đường tới thang máy, ta sẽ đi cùng ngươi để sửa nó.";
                List<string> options = new List<string> { "Đón Pangea đi sửa thang máy (Bắt đầu hộ tống)" };

                dialogueUI.Open(speakerName, greeting, () =>
                {
                    dialogueUI.ShowOptions(options, (choice) =>
                    {
                        dialogueUI.Close();
                        if (companionHandler != null)
                        {
                            companionHandler.AcceptRepairQuest();
                        }
                        StartCompanionFollow();
                    }, "Tạm biệt (Rời đi)");
                });
                return;
            }

            // TRƯỜNG HỢP 3: ĐÃ NHẬN QUEST NHƯNG CHƯA ĐỦ 3 LINH KIỆN
            if (isQuestAccepted)
            {
                string greeting = $"Ngươi hiện mới tìm được {partsCount}/3 linh kiện điều khiển thang máy. Hãy lần theo tín hiệu radar và tìm đủ các món còn lại nhé!";
                List<string> options = new List<string>();
                if (!hasCompletedTradeQuiz)
                    options.Add("Trong lúc này, tôi muốn trade đố vui với cậu");

                dialogueUI.Open(speakerName, greeting, () =>
                {
                    dialogueUI.ShowOptions(options, (choice) =>
                    {
                        if (choice == 0 && !hasCompletedTradeQuiz)
                            StartQuizSession();
                    }, "Tôi sẽ tiếp tục đi tìm (Rời đi)");
                });
                return;
            }

            // TRƯỜNG HỢP 4: THOẠI BAN ĐẦU (CHƯA NHẬN QUEST)
            string currentGreeting = isElevatorBroken ? greetingElevatorBroken : greetingNormal;
            List<string> menuOptions = new List<string>();

            if (!hasCompletedTradeQuiz)
            {
                menuOptions.Add("Trade đồ với tôi (Minigame Đố vui)");
            }

            if (isElevatorBroken)
            {
                menuOptions.Add("Thang máy bị hỏng rồi, cậu sửa được không? (Nhận nhiệm vụ)");
            }

            dialogueUI.Open(speakerName, currentGreeting, () =>
            {
                dialogueUI.ShowOptions(menuOptions, (choiceIndex) =>
                {
                    string chosenOption = menuOptions[choiceIndex];

                    if (chosenOption.StartsWith("Trade đồ"))
                    {
                        StartQuizSession();
                    }
                    else if (chosenOption.StartsWith("Thang máy bị hỏng"))
                    {
                        StartRepairQuest();
                    }
                }, "Tạm biệt (Rời đi)");
            });
        }

        private void StartQuizSession()
        {
            if (quizHandler == null)
            {
                Debug.LogWarning("[PANGEA] Chưa gán PangeaQuizHandler!");
                return;
            }

            currentState = TraderState.QuizPlaying;
            var khoaInventory = playerInventory as TER.TDKHOA.Items.Inventory ??
                                playerTransform?.GetComponent<TER.TDKHOA.Items.Inventory>() ??
                                FindFirstObjectByType<TER.TDKHOA.Items.Inventory>();
            quizHandler.StartQuizMode(playerTransform, khoaInventory, (isWin) =>
            {
                if (isWin)
                {
                    currentState = TraderState.RewardSelection;
                    Debug.Log("[PANGEA] Người chơi chiến thắng Quiz!");
                }
                else
                {
                    // Thua -> Ủy thác CombatHandler đâm cảnh cáo 35 HP
                    if (combatHandler != null)
                    {
                        currentState = TraderState.ChasingPlayer;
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
            });
        }

        private void StartRepairQuest()
        {
            if (companionHandler != null)
            {
                companionHandler.AcceptRepairQuest();
            }

            string replyLine = !string.IsNullOrEmpty(elevatorQuestLine)
                ? elevatorQuestLine
                : "Thang máy đó cần 3 linh kiện điều khiển phụ. Ta đã bật tín hiệu radar định vị cho ngươi. Hãy gom đủ 3 món về đây, ta sẽ đi cùng ngươi để sửa nó!";

            dialogueUI.SetLine(replyLine, () =>
            {
                dialogueUI.ShowOptions(new string[] { "Được, tôi sẽ đi gom linh kiện ngay!" }, (c) =>
                {
                    dialogueUI.Close();
                    ReleasePlayerInteractionLock();
                }, "");
            });
        }

        private void StartCompanionFollow()
        {
            if (playerTransform == null)
            {
                playerTransform = GameObject.FindGameObjectWithTag("Player")?.transform;
            }

            if (companionHandler != null && playerTransform != null)
            {
                currentState = TraderState.CompanionFollow;
                companionHandler.StartCompanionFollow(playerTransform);
            }

            if (dialogueUI != null)
                dialogueUI.Close();

            ReleasePlayerInteractionLock();
        }

        private void HandleDialogueClosed()
        {
            if (currentState == TraderState.QuizPlaying) return;

            ReleasePlayerInteractionLock();

            if (currentState == TraderState.Talking)
            {
                if (stateAnimation != null)
                    stateAnimation.ReturnToIdle();

                if (companionHandler != null && companionHandler.IsCompanionFollowActive)
                {
                    currentState = TraderState.CompanionFollow;
                }
                else
                {
                    ResetToDesk();
                }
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
            }

            transform.position = initialDeskPosition;
            transform.rotation = initialDeskRotation;

            if (stateAnimation != null)
                stateAnimation.ReturnToIdle();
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

        public bool IsElevatorCurrentlyBroken()
        {
            return isElevatorBrokenFound ||
                   PangeaCompanionHandler.IsElevatorBrokenFound ||
                   (TER.Flags.GameFlagStore.FindActiveStore()?.Has("elevator_broken_discovered") ?? false) ||
                   (TER.Flags.GameFlagStore.FindActiveStore()?.Has("elevator_broken_found") ?? false);
        }

        public bool HasAllElevatorParts()
        {
            if (companionHandler != null)
                return companionHandler.HasAllElevatorParts(playerInventory);
            return false;
        }

        #endregion
    }
}
