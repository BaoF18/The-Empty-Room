using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using TER.Cheats;
using TER.Items;
using TER.TDKHOA.Pangea;
using TER.TDKHOA.NPC;

namespace TER.TDKHOA.PangeaTrade
{
    /// <summary>
    /// Component quản lý Minigame Đố Vui AI (Gemini + Offline Fallback) và trao thưởng.
    /// Gắn trên GameObject NPC Pangea.
    /// </summary>
    public class PangeaQuizHandler : MonoBehaviour
    {
        [Header("References (Kéo thả từ Inspector)")]
        [SerializeField] private PangeaTraderController controller;
        [SerializeField] private NPCDialogueUI dialogueUI;
        [Tooltip("Optional dedicated TMP_Text pinned at the bottom of DialoguePanel for the quiz countdown.")]
        [SerializeField] private TMP_Text quizTimerText;
        [SerializeField] private TradingDesk tradingDesk;
        [FormerlySerializedAs("secretKnifeReward")]
        [SerializeField] private ItemDefinition secretReward;
        [Tooltip("Optional world pickup prefab used when dropping the secret reward if the player's inventory is full. Auto-resolved from ItemDropController / DefaultNetworkPrefabs when left empty.")]
        [SerializeField] private GameObject secretRewardPickupPrefab;
        [Tooltip("Optional world drop point for the secret reward when inventory is full. Defaults to the floor in front of the player.")]
        [SerializeField] private Transform secretRewardDropPoint;
        [SerializeField] private PangeaQuizFallbackProvider fallbackProvider;

        [Header("Reward Option Settings")]
        [Tooltip("Display label for the desk-item reward option shown after winning the quiz.")]
        [SerializeField] private string deskRewardOptionName = "Chọn 1 trong 3 vật phẩm trên bàn";
        [TextArea(2, 4)]
        [Tooltip("Reply line shown after choosing the desk-item reward.")]
        [SerializeField] private string deskRewardReplyLine = "Được thôi! Các lồng kính chắn trên bàn đã được mở ra. Hãy ra bàn và chọn đúng 1 món ngươi muốn!";
        [Tooltip("Exit button label shown after the desk-item reply line.")]
        [SerializeField] private string deskRewardExitOption = "Tôi sẽ ra bàn lấy (Rời đi)";

        [Tooltip("Display label for the secret reward option shown after winning the quiz.")]
        [SerializeField] private string secretRewardOptionName = "[ĐẶC BIỆT] Tôi muốn con dao trên tay cậu!";
        [TextArea(2, 4)]
        [Tooltip("Reply line shown after choosing the secret reward. Supports {itemName} placeholder.")]
        [SerializeField] private string secretRewardReplyLine = "Cầm lấy {itemName} này đi. Cuộc giao dịch hoàn tất!";
        [Tooltip("Exit button label shown after the secret reward reply line.")]
        [SerializeField] private string secretRewardExitOption = "Cảm ơn! (Rời đi)";

        [Header("Quiz Timer Settings")]
        [Tooltip("Thời gian tối đa để trả lời mỗi câu đố (giây)")]
        [SerializeField] private float questionTimeLimit = 15f;
        [Tooltip("Extra buffer seconds before falling back if AI fetch stalls")]
        [SerializeField] private float fetchTimeoutBufferSeconds = 3f;

        [Header("Cheat")]
        [Tooltip("Letters and digits only, no spaces (e.g., win or 9999). Leave empty to disable.")]
        [SerializeField] private string winCheatCode = "win";

        [Header("Dialogue Feedback Lines")]
        [TextArea(2, 4)]
        [SerializeField] private string quizRulesLine = "Luật chơi rất đơn giản: Trả lời đúng 2 trên 3 câu hỏi của ta thì ngươi được quyền chọn 1 món đồ. Còn nếu sai... ta sẽ lấy mạng ngươi để đổi lại!";

        [TextArea(2, 4)]
        [SerializeField] private string correctFeedbackLine = "Khá lắm! Ngươi trả lời chính xác.";

        [TextArea(2, 4)]
        [SerializeField] private string wrongFeedbackLine = "Sai rồi! Hãy cẩn thận cái đầu của ngươi...";

        [TextArea(2, 4)]
        [SerializeField] private string winRewardLine = "Ngươi làm ta bất ngờ đấy! Giữ đúng lời hứa, hãy chọn một món ngươi muốn:";

        // Trạng thái Quiz
        public static bool hasCompletedTradeQuiz = false;
        public static int quizDefeatAttempts = 0;

        public bool IsQuizPlaying { get; private set; } = false;

        private List<TradeQuizItem> activeQuizQuestions = new List<TradeQuizItem>();
        private int currentQuestionIndex = 0;
        private int correctAnswersCount = 0;
        private int wrongAnswersCount = 0;
        private Coroutine timerCoroutine;
        private Coroutine fetchTimeoutCoroutine;
        private float remainingTimer;

        private Transform playerTransform;
        private TER.TDKHOA.Items.Inventory playerInventory;
        private Action<bool> onQuizCompletedCallback;
        private int quizSessionVersion;
        private bool isFetchingQuiz;
        private IDisposable winCheat;

        private void Awake()
        {
            HideQuizTimerText();
        }

        private void OnEnable()
        {
            if (dialogueUI != null)
                dialogueUI.Closed += StopQuestionTimer;
        }

        private void OnDisable()
        {
            if (dialogueUI != null)
                dialogueUI.Closed -= StopQuestionTimer;
            quizSessionVersion++;
            isFetchingQuiz = false;
            StopFetchTimeout();
            StopQuestionTimer();
            ReleaseCheats();
            IsQuizPlaying = false;
        }

        private void OnDestroy()
        {
            ReleaseCheats();
        }

        /// <summary>
        /// Bắt đầu Minigame Đố Vui
        /// </summary>
        public void StartQuizMode(Transform player, TER.TDKHOA.Items.Inventory inventory, Action<bool> onComplete)
        {
            InitializeQuizSession(player, inventory, onComplete);

            string intro = !string.IsNullOrEmpty(quizRulesLine) ? quizRulesLine : "Luật chơi rất đơn giản: Trả lời đúng 2 trên 3 câu hỏi của ta thì ngươi được quyền chọn 1 món đồ. Còn nếu sai... ta sẽ lấy mạng ngươi để đổi lại!";

            if (dialogueUI != null)
            {
                dialogueUI.SetLine(intro, () =>
                {
                    FetchQuizPackageAndStart();
                });
            }
        }

        /// <summary>
        /// Bắt đầu thẳng phần nạp câu hỏi và đố vui sau khi NPCInteraction đã hiển thị node luật chơi.
        /// </summary>
        public void StartQuizAfterRulesNode(
            Transform player,
            TER.TDKHOA.Items.Inventory inventory,
            Action<bool> onComplete,
            string speakerName = "Pangea")
        {
            InitializeQuizSession(player, inventory, onComplete);

            if (dialogueUI == null) return;

            if (!dialogueUI.IsOpen)
            {
                dialogueUI.Open(speakerName, "Đang tập trung suy nghĩ câu đố...", null);
            }
            else
            {
                dialogueUI.SetLine("Đang tập trung suy nghĩ câu đố...", null);
            }

            BeginQuizPackageFetch();
        }

        private void InitializeQuizSession(Transform player, TER.TDKHOA.Items.Inventory inventory, Action<bool> onComplete)
        {
            playerTransform = player;
            playerInventory = inventory;
            onQuizCompletedCallback = onComplete;

            quizSessionVersion++;
            isFetchingQuiz = false;
            StopQuestionTimer();
            StopFetchTimeout();

            IsQuizPlaying = true;
            correctAnswersCount = 0;
            wrongAnswersCount = 0;
            currentQuestionIndex = 0;

            if (dialogueUI != null)
                dialogueUI.AllowExit = false; // Khóa không cho thoát giữa chừng

            BindCheats();
        }

        private void BindCheats()
        {
            ReleaseCheats();
            winCheat = CheatCodes.Register(winCheatCode, ForceWin);
        }

        private void ReleaseCheats()
        {
            if (winCheat != null)
                winCheat.Dispose();

            winCheat = null;
        }

        private void ForceWin()
        {
            if (!IsQuizPlaying)
                return;

            Debug.Log("[PANGEA QUIZ] Cheat win triggered.");
            correctAnswersCount = 2;
            wrongAnswersCount = 0;
            EvaluateQuizOutcome();
        }

        private void FetchQuizPackageAndStart()
        {
            if (dialogueUI == null) return;

            dialogueUI.ShowOptions(new string[] { "Tôi đã sẵn sàng, ra câu đố đi!" }, (choice) =>
            {
                dialogueUI.SetLine("Đang tập trung suy nghĩ câu đố...", null);
                BeginQuizPackageFetch();
            }, "");
        }

        private void BeginQuizPackageFetch()
        {
            if (isFetchingQuiz)
            {
                return;
            }

            StopFetchTimeout();

            if (PangeaAIManager.Instance == null)
            {
                UseFallbackQuestions(QuizFetchFailureReason.ManagerUnavailable);
                return;
            }

            isFetchingQuiz = true;
            bool fetchHandled = false;
            int sessionVersion = quizSessionVersion;
            float timeoutLimit = Mathf.Max(1f, PangeaAIManager.Instance.RequestTimeoutSeconds + fetchTimeoutBufferSeconds);

            if (gameObject.activeInHierarchy)
            {
                fetchTimeoutCoroutine = StartCoroutine(QuizFetchTimeoutRoutine(timeoutLimit, () =>
                {
                    if (this == null || fetchHandled || sessionVersion != quizSessionVersion || !IsQuizPlaying) return;
                    fetchHandled = true;
                    isFetchingQuiz = false;
                    UseFallbackQuestions(QuizFetchFailureReason.Timeout);
                }));
            }

            // Draw 3 non-duplicate questions from Backend MongoDB question_pool (POST /api/questions/draw).
            PangeaAIManager.Instance.GenerateTradeQuiz((questions, failureReason) =>
            {
                if (this == null || fetchHandled || sessionVersion != quizSessionVersion || !IsQuizPlaying) return;
                fetchHandled = true;
                isFetchingQuiz = false;
                StopFetchTimeout();

                if (failureReason == QuizFetchFailureReason.None && questions != null && questions.Count >= 3)
                {
                    activeQuizQuestions = questions;
                    SingleplayerQuizSession.MarkQuestionsUsed(activeQuizQuestions);
                    AskCurrentQuestion();
                }
                else
                {
                    var reason = failureReason != QuizFetchFailureReason.None
                        ? failureReason
                        : QuizFetchFailureReason.InvalidResponse;
                    UseFallbackQuestions(reason);
                }
            });
        }

        private IEnumerator QuizFetchTimeoutRoutine(float seconds, Action onTimeout)
        {
            yield return new WaitForSeconds(seconds);
            fetchTimeoutCoroutine = null;
            onTimeout?.Invoke();
        }

        private void StopFetchTimeout()
        {
            if (fetchTimeoutCoroutine != null)
            {
                StopCoroutine(fetchTimeoutCoroutine);
                fetchTimeoutCoroutine = null;
            }
        }

        private void UseFallbackQuestions(QuizFetchFailureReason reason)
        {
            if (fallbackProvider == null)
                fallbackProvider = GetComponent<PangeaQuizFallbackProvider>();

            if (fallbackProvider != null)
            {
                activeQuizQuestions = fallbackProvider.GetFallbackQuestions(reason, 3);
            }
            else
            {
                activeQuizQuestions = PangeaOfflineQuizBank.GetRandomQuestions(
                    3,
                    item => SingleplayerQuizSession.IsQuestionUsed(item.questionId, item.question));
                SingleplayerQuizSession.MarkQuestionsUsed(activeQuizQuestions);
            }

            AskCurrentQuestion();
        }

        private void AskCurrentQuestion()
        {
            StopQuestionTimer();

            if (activeQuizQuestions == null || activeQuizQuestions.Count == 0)
            {
                Debug.LogWarning("[PANGEA QUIZ] activeQuizQuestions rỗng -> Tự động nạp Offline fallback!");
                activeQuizQuestions = PangeaOfflineQuizBank.GetRandomQuestions(3);
            }

            if (currentQuestionIndex >= activeQuizQuestions.Count)
            {
                EvaluateQuizOutcome();
                return;
            }

            var q = activeQuizQuestions[currentQuestionIndex];
            string baseQuestionText = $"[Câu {currentQuestionIndex + 1}/3]: {q.question}\n(Tỷ số: Đúng {correctAnswersCount} | Sai {wrongAnswersCount})";

            if (dialogueUI == null) return;

            // Hiển thị chữ chạy câu hỏi. Sau khi text hiện hết mới bắt đầu đếm giờ và hiện nút chọn
            dialogueUI.SetLine(baseQuestionText, () =>
            {
                StartQuestionTimer(baseQuestionText);

                dialogueUI.ShowOptions(q.options, (selectedOptionIndex) =>
                {
                    StopQuestionTimer();

                    bool isCorrect = q.IsCorrectOption(selectedOptionIndex);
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
            if (questionTimeLimit > 0f && gameObject.activeInHierarchy)
            {
                timerCoroutine = StartCoroutine(QuestionTimerRoutine(baseText));
            }
        }

        public void StopQuestionTimer()
        {
            if (timerCoroutine != null)
            {
                StopCoroutine(timerCoroutine);
                timerCoroutine = null;
            }

            HideQuizTimerText();
        }

        private void HideQuizTimerText()
        {
            if (quizTimerText != null)
            {
                quizTimerText.text = string.Empty;
                quizTimerText.gameObject.SetActive(false);
            }
        }

        private IEnumerator QuestionTimerRoutine(string baseText)
        {
            remainingTimer = questionTimeLimit;
            while (remainingTimer > 0f)
            {
                string timerMarkup = $"<color=#FF4444><b>[Thời gian còn lại: {Mathf.CeilToInt(remainingTimer)}s]</b></color>";
                if (quizTimerText != null)
                {
                    if (!quizTimerText.gameObject.activeSelf)
                        quizTimerText.gameObject.SetActive(true);
                    quizTimerText.text = timerMarkup;
                }
                else if (dialogueUI != null)
                {
                    dialogueUI.UpdateDialogueText($"{baseText}\n{timerMarkup}");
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

            Debug.Log("[PANGEA QUIZ] Hết thời gian trả lời câu đố -> Tính là 1 câu sai!");

            if (dialogueUI != null)
            {
                dialogueUI.SetLine("Hết giờ rồi! Ngươi đã quá chậm chạp... (Tính là 1 câu sai)", () =>
                {
                    currentQuestionIndex++;
                    CheckNextOrEndQuiz();
                });
            }
        }

        private void CheckNextOrEndQuiz()
        {
            // Đúng 2 câu -> Thắng sớm
            if (correctAnswersCount >= 2)
            {
                EvaluateQuizOutcome();
                return;
            }

            // Sai 2 câu -> Thua sớm
            if (wrongAnswersCount >= 2)
            {
                EvaluateQuizOutcome();
                return;
            }

            AskCurrentQuestion();
        }

        private void EvaluateQuizOutcome()
        {
            quizSessionVersion++;
            isFetchingQuiz = false;
            StopFetchTimeout();
            StopQuestionTimer();
            ReleaseCheats();
            IsQuizPlaying = false;

            if (correctAnswersCount >= 2)
            {
                HandleQuizVictory();
            }
            else
            {
                HandleQuizDefeat();
            }
        }

        private void HandleQuizVictory()
        {
            string baseWin = !string.IsNullOrEmpty(winRewardLine) ? winRewardLine : "Ngươi làm ta bất ngờ đấy! Giữ đúng lời hứa, hãy chọn một phần thưởng:";
            string winText = $"{baseWin} (Đúng {correctAnswersCount}/3 câu)";

            string deskOption = !string.IsNullOrWhiteSpace(deskRewardOptionName)
                ? deskRewardOptionName
                : "Chọn 1 trong 3 vật phẩm trên bàn";

            string secretOption = !string.IsNullOrWhiteSpace(secretRewardOptionName)
                ? secretRewardOptionName
                : "[ĐẶC BIỆT] Tôi muốn con dao trên tay cậu!";

            List<string> rewardOptions = new List<string>
            {
                deskOption,
                secretOption
            };

            if (dialogueUI != null)
            {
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
                            ClaimSecretReward();
                        }
                    }, "");
                });
            }
        }

        private void ClaimSecretReward()
        {
            ItemDefinition chosen = secretReward;
            if (playerInventory == null && playerTransform != null)
            {
                playerInventory = playerTransform.GetComponent<TER.TDKHOA.Items.Inventory>()
                    ?? playerTransform.GetComponentInChildren<TER.TDKHOA.Items.Inventory>()
                    ?? playerTransform.GetComponentInParent<TER.TDKHOA.Items.Inventory>();
            }

            string itemName = chosen != null && !string.IsNullOrWhiteSpace(chosen.DisplayName)
                ? chosen.DisplayName
                : "vật phẩm đặc biệt";

            if (chosen == null)
            {
                Debug.LogWarning("[PANGEA QUIZ] Secret reward ItemDefinition is not assigned in Inspector.");
                ShowSecretRewardUnavailableFallback();
                return;
            }

            bool addedToInventory = playerInventory != null && playerInventory.TryAdd(chosen);
            if (addedToInventory)
            {
                Debug.Log($"[PANGEA QUIZ] Granted secret reward to inventory: {itemName}.");
            }
            else
            {
                bool droppedToWorld = TryDropSecretRewardToWorld(chosen);
                if (!droppedToWorld)
                {
                    Debug.LogWarning($"[PANGEA QUIZ] Inventory is full and no pickup prefab could be resolved for secret reward '{itemName}' (Id='{chosen.Id}').");
                    ShowSecretRewardUnavailableFallback();
                    return;
                }

                Debug.Log($"[PANGEA QUIZ] Inventory full; dropped secret reward '{itemName}' to ground for player pickup.");
            }

            hasCompletedTradeQuiz = true;

            string replyTemplate = !string.IsNullOrWhiteSpace(secretRewardReplyLine)
                ? secretRewardReplyLine
                : "Cầm lấy {itemName} này đi. Cuộc giao dịch hoàn tất!";

            string line = replyTemplate.Replace("{itemName}", itemName);
            string exitLabel = !string.IsNullOrWhiteSpace(secretRewardExitOption)
                ? secretRewardExitOption
                : "Cảm ơn! (Rời đi)";

            if (dialogueUI != null)
            {
                dialogueUI.SetLine(line, () =>
                {
                    dialogueUI.ShowOptions(new string[] { exitLabel }, (c) =>
                    {
                        CloseDialogueAndEndQuiz(true);
                    }, "");
                });
            }
        }

        private bool TryDropSecretRewardToWorld(ItemDefinition item)
        {
            GameObject pickupPrefab = ResolveSecretRewardPickupPrefab(item);
            if (pickupPrefab == null)
                return false;

            Vector3 dropPosition = ResolveSecretRewardDropPosition();
            var netSync = playerTransform != null
                ? playerTransform.GetComponent<TER.Player.Networking.PlayerNetworkSync>()
                : null;

            bool isNetworked = netSync != null && netSync.IsSpawned;
            if (isNetworked && TER.Player.Networking.PlayerNetworkSync.IsRegisteredNetworkPrefab(pickupPrefab))
            {
                netSync.RequestDropNetworkItem(item.Id, dropPosition, pickupPrefab.transform.rotation);
                return true;
            }

            GameObject spawned = Instantiate(pickupPrefab, dropPosition, pickupPrefab.transform.rotation);
            if (spawned == null)
                return false;

            ItemPickup pickup = spawned.GetComponentInChildren<ItemPickup>(true);
            if (pickup == null)
                pickup = spawned.AddComponent<ItemPickup>();
            if (pickup.Item == null)
                pickup.Item = item;

            if (item.DropItemSound != null && AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySFX_3D(item.DropItemSound, dropPosition, 1f, AudioType.SFX);
            }

            return true;
        }

        private GameObject ResolveSecretRewardPickupPrefab(ItemDefinition item)
        {
            if (item == null)
                return null;

            if (secretRewardPickupPrefab != null)
                return secretRewardPickupPrefab;

            var dropController = playerTransform != null
                ? playerTransform.GetComponent<TER.TDKHOA.Items.ItemDropController>()
                : null;
            if (dropController == null && playerInventory != null)
                dropController = playerInventory.GetComponent<TER.TDKHOA.Items.ItemDropController>();

            if (dropController != null)
            {
                GameObject mappedPrefab = dropController.GetDropPrefab(item);
                if (mappedPrefab != null)
                    return mappedPrefab;
            }

            if (TER.Player.Networking.PlayerNetworkSync.TryFindRegisteredItemPrefabById(item.Id, out _, out GameObject netPrefab) && netPrefab != null)
                return netPrefab;

            if (item is BombItemDefinition bombDef && bombDef.bombPrefab != null)
                return bombDef.bombPrefab;

            return null;
        }

        private Vector3 ResolveSecretRewardDropPosition()
        {
            Vector3 candidate;
            if (secretRewardDropPoint != null)
            {
                candidate = secretRewardDropPoint.position;
            }
            else if (playerTransform != null)
            {
                Vector3 toPangea = Vector3.ProjectOnPlane(transform.position - playerTransform.position, Vector3.up);
                float horizontalDist = toPangea.magnitude;
                Vector3 dir = horizontalDist > 0.05f
                    ? toPangea / horizontalDist
                    : Vector3.ProjectOnPlane(playerTransform.forward, Vector3.up).normalized;
                if (dir.sqrMagnitude < 0.001f)
                    dir = Vector3.forward;

                float dropDistance = horizontalDist > 0.05f
                    ? Mathf.Clamp(horizontalDist * 0.5f, 0.6f, 1.1f)
                    : 1.0f;
                candidate = playerTransform.position + dir * dropDistance;
            }
            else
            {
                Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                if (forward.sqrMagnitude < 0.001f)
                    forward = Vector3.forward;
                candidate = transform.position + forward * 1.2f;
            }

            // Snap to the nearest non-character floor/surface beneath the candidate position.
            Vector3 rayStart = candidate + Vector3.up * 1.5f;
            RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTransform = hits[i].collider.transform;
                if (playerTransform != null && hitTransform.IsChildOf(playerTransform))
                    continue;
                if (hitTransform.IsChildOf(transform))
                    continue;
                if (hits[i].collider.GetComponentInParent<GlassBarrierBlocker>() != null)
                    continue;

                return hits[i].point + hits[i].normal * 0.05f;
            }

            return candidate;
        }

        private void ShowSecretRewardUnavailableFallback()
        {
            if (dialogueUI == null)
                return;

            string deskOption = !string.IsNullOrWhiteSpace(deskRewardOptionName)
                ? deskRewardOptionName
                : "Chọn 1 trong 3 vật phẩm trên bàn";

            dialogueUI.SetLine("Túi đồ của ngươi đã đầy và ta chưa thể đặt vật phẩm này xuống! Hãy chọn phần thưởng trên bàn.", () =>
            {
                dialogueUI.ShowOptions(new string[] { deskOption }, (choiceIndex) =>
                {
                    ClaimDeskItemReward();
                }, "");
            });
        }

        private void ClaimDeskItemReward()
        {
            hasCompletedTradeQuiz = true;

            string line = !string.IsNullOrWhiteSpace(deskRewardReplyLine)
                ? deskRewardReplyLine
                : "Được thôi! Các lồng kính chắn trên bàn đã được mở ra. Hãy ra bàn và chọn đúng 1 món ngươi muốn!";
            string exitLabel = !string.IsNullOrWhiteSpace(deskRewardExitOption)
                ? deskRewardExitOption
                : "Tôi sẽ ra bàn lấy (Rời đi)";

            if (dialogueUI != null)
            {
                dialogueUI.SetLine(line, () =>
                {
                    dialogueUI.ShowOptions(new string[] { exitLabel }, (c) =>
                    {
                        CloseDialogueAndEndQuiz(true);

                        TradingDesk desk = tradingDesk != null ? tradingDesk : TradingDesk.Instance;
                        if (desk != null)
                        {
                            desk.UnlockDeskForReward(() =>
                            {
                                Debug.Log("[PANGEA QUIZ] Người chơi đã nhặt xong 1 món -> Đã khóa các món còn lại.");
                            });
                        }
                    }, "");
                });
            }
        }

        private void HandleQuizDefeat()
        {
            quizDefeatAttempts++;

            string loseText = "Ngươi đã sai quá nhiều... Ta cảnh cáo ngươi bằng một nhát dao! Hãy cẩn thận!";
            string optionText = "Khoan đã... Á Á Á!";

            if (dialogueUI != null)
            {
                dialogueUI.SetLine(loseText, () =>
                {
                    dialogueUI.ShowOptions(new string[] { optionText }, (c) =>
                    {
                        CloseDialogueAndEndQuiz(false);
                    }, "");
                });
            }
        }

        private void CloseDialogueAndEndQuiz(bool isWin)
        {
            quizSessionVersion++;
            isFetchingQuiz = false;
            StopFetchTimeout();
            StopQuestionTimer();
            ReleaseCheats();
            IsQuizPlaying = false;

            if (dialogueUI != null)
            {
                dialogueUI.AllowExit = true;
                dialogueUI.Close();
            }

            onQuizCompletedCallback?.Invoke(isWin);
        }
    }
}

