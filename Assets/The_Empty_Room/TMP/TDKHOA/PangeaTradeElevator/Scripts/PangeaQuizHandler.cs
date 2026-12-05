using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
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
        [SerializeField] private ItemDefinition secretKnifeReward;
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
            StopQuestionTimer();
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

            StopQuestionTimer();
            StopFetchTimeout();

            IsQuizPlaying = true;
            correctAnswersCount = 0;
            wrongAnswersCount = 0;
            currentQuestionIndex = 0;

            if (dialogueUI != null)
                dialogueUI.AllowExit = false; // Khóa không cho thoát giữa chừng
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
            StopFetchTimeout();

            if (PangeaAIManager.Instance == null)
            {
                UseFallbackQuestions(QuizFetchFailureReason.ManagerUnavailable);
                return;
            }

            bool fetchHandled = false;
            float timeoutLimit = Mathf.Max(1f, PangeaAIManager.Instance.RequestTimeoutSeconds + fetchTimeoutBufferSeconds);

            if (gameObject.activeInHierarchy)
            {
                fetchTimeoutCoroutine = StartCoroutine(QuizFetchTimeoutRoutine(timeoutLimit, () =>
                {
                    if (fetchHandled) return;
                    fetchHandled = true;
                    UseFallbackQuestions(QuizFetchFailureReason.Timeout);
                }));
            }

            // Ủy thác cho PangeaAIManager gọi Gemini AI
            PangeaAIManager.Instance.GenerateTradeQuiz((questions, failureReason) =>
            {
                if (fetchHandled) return;
                fetchHandled = true;
                StopFetchTimeout();

                if (failureReason == QuizFetchFailureReason.None && questions != null && questions.Count >= 3)
                {
                    activeQuizQuestions = questions;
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

            activeQuizQuestions = fallbackProvider != null
                ? fallbackProvider.GetFallbackQuestions(reason, 3)
                : PangeaOfflineQuizBank.GetRandomQuestions(3);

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
            StopQuestionTimer();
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
                            ClaimKnifeReward();
                        }
                    }, "");
                });
            }
        }

        private void ClaimKnifeReward()
        {
            hasCompletedTradeQuiz = true;

            ItemDefinition chosen = secretKnifeReward;
            if (chosen != null && playerInventory != null)
            {
                playerInventory.Add(chosen);
                Debug.Log($"[PANGEA QUIZ] Đã trao thưởng con dao: {chosen.DisplayName} cho Player.");
            }

            string itemName = chosen?.DisplayName ?? "con dao";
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
            StopQuestionTimer();

            if (dialogueUI != null)
            {
                dialogueUI.AllowExit = true;
                dialogueUI.Close();
            }

            onQuizCompletedCallback?.Invoke(isWin);
        }
    }
}

