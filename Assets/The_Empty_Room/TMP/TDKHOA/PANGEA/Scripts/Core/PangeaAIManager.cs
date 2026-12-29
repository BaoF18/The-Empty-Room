using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace TER.TDKHOA.Pangea
{
    public class PangeaAIManager : MonoBehaviour
    {
        public static PangeaAIManager Instance { get; private set; }

        [SerializeField] private PangeaConfig config;

        [Header("Trade Quiz Prompt Settings")]
        [Tooltip("Prompt yêu cầu Gemini sinh ra 3 câu đố trắc nghiệm dạng JSON")]
        [TextArea(4, 10)]
        [SerializeField] private string tradeQuizPrompt =
            "Bạn là Pangea - thực thể AI bí ẩn trong game kinh dị The Empty Room.\n" +
            "Hãy tạo chính xác 3 câu đố ngắn bằng tiếng Việt về sinh tồn, logic tư duy hoặc bí ẩn căn phòng.\n" +
            "Yêu cầu bắt buộc trả về đúng định dạng JSON thuần túy (KHÔNG dùng markdown, KHÔNG viết ```json):\n" +
            "[{\"question\":\"Nội dung câu hỏi?\",\"options\":[\"Đáp án A\",\"Đáp án B\",\"Đáp án C\",\"Đáp án D\"],\"correctIndex\":0}, ...]";

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        public float RequestTimeoutSeconds => config != null ? config.TimeoutSeconds : 15f;

        /// <summary>
        /// Gửi tin nhắn đến Backend (/api/Pangea/chat) và nhận câu trả lời qua callback
        /// </summary>
        public void SendMessageToAI(string userMessage, IReadOnlyList<ChatMessage> history, Action<string> onResponse)
        {
            if (string.IsNullOrWhiteSpace(userMessage))
            {
                onResponse?.Invoke(GetOfflineFallbackReply(string.Empty));
                return;
            }

            StartCoroutine(CallBackendPangeaDetailedRoutine(userMessage, history, 250, (success, reply, _) =>
            {
                onResponse?.Invoke(success ? reply : GetOfflineFallbackReply(userMessage));
            }));
        }

        private string lastUsedModelName = string.Empty;

        private const string QuizJsonSystemPrompt =
            "You are a strict JSON generator for the game The Empty Room. " +
            "Return ONLY a valid JSON array containing exactly 3 concise Vietnamese multiple-choice quiz objects in this exact schema: " +
            "[{\"question\":\"...\",\"options\":[\"...\",\"...\",\"...\",\"...\"],\"correctIndex\":0}]. " +
            "Keep every question and option short on a single line. " +
            "Do not output markdown code fences, explanations, raw line breaks inside strings, or double quotes inside text values (use single quotes if needed).";

        private IEnumerator CallBackendPangeaDetailedRoutine(
            string userMessage,
            IReadOnlyList<ChatMessage> history,
            int maxOutputTokens,
            Action<bool, string, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason> onComplete,
            string systemPromptOverride = null,
            float temperature = 0.7f)
        {
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                Debug.LogWarning("[PangeaAI] No internet connection detected.");
                onComplete?.Invoke(false, null, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.NoInternet);
                yield break;
            }

            string url = $"{TER.Auth.AuthConfig.ApiBaseUrl}/api/Pangea/chat";
            int timeout = Mathf.Max(1, Mathf.RoundToInt(RequestTimeoutSeconds));

            var historyList = new List<PangeaChatTurnPayload>();
            if (history != null && history.Count > 0)
            {
                int startIdx = Mathf.Max(0, history.Count - 6);
                for (int i = startIdx; i < history.Count; i++)
                {
                    var msg = history[i];
                    string content = msg.Content != null ? msg.Content.Trim() : string.Empty;
                    if (string.IsNullOrEmpty(content)) continue;

                    historyList.Add(new PangeaChatTurnPayload
                    {
                        role = msg.Role == ChatRole.User ? "user" : "model",
                        content = content
                    });
                }
            }

            var requestPayload = new PangeaChatRequestPayload
            {
                userMessage = userMessage,
                systemPrompt = systemPromptOverride != null
                    ? systemPromptOverride
                    : (config != null ? config.SystemPrompt : string.Empty),
                modelName = config != null && !string.IsNullOrWhiteSpace(config.ModelName)
                    ? config.ModelName
                    : "gemini-flash-lite-latest",
                history = historyList,
                temperature = temperature,
                maxOutputTokens = maxOutputTokens
            };

            string requestJson = JsonUtility.ToJson(requestPayload);
            byte[] bodyRaw = Encoding.UTF8.GetBytes(requestJson);

            using (UnityWebRequest webRequest = new UnityWebRequest(url, "POST"))
            {
                webRequest.uploadHandler = new UploadHandlerRaw(bodyRaw);
                webRequest.downloadHandler = new DownloadHandlerBuffer();
                webRequest.SetRequestHeader("Content-Type", "application/json");
                webRequest.SetRequestHeader("Accept", "application/json");

                if (TER.Auth.AuthManager.Instance != null && !string.IsNullOrEmpty(TER.Auth.AuthManager.Instance.Token))
                {
                    webRequest.SetRequestHeader("Authorization", $"Bearer {TER.Auth.AuthManager.Instance.Token}");
                }

                webRequest.timeout = timeout;

                yield return webRequest.SendWebRequest();

                string responseText = webRequest.downloadHandler != null ? webRequest.downloadHandler.text : string.Empty;

                if (webRequest.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(responseText))
                {
                    try
                    {
                        var parsed = JsonUtility.FromJson<PangeaChatApiResponse>(responseText);
                        if (parsed != null && parsed.success && parsed.data != null && !string.IsNullOrWhiteSpace(parsed.data.reply))
                        {
                            lastUsedModelName = !string.IsNullOrWhiteSpace(parsed.data.modelUsed)
                                ? parsed.data.modelUsed
                                : requestPayload.modelName;
                            onComplete?.Invoke(true, parsed.data.reply.Trim(), TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.None);
                            yield break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[PangeaAI] Failed to parse backend response: {ex.Message}");
                    }

                    onComplete?.Invoke(false, null, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.InvalidResponse);
                    yield break;
                }

                var failureReason = ClassifyRequestFailure(webRequest);
                Debug.LogWarning($"[PangeaAI] Backend API error ({webRequest.responseCode}, {failureReason}): {webRequest.error} | {responseText}");
                onComplete?.Invoke(false, null, failureReason);
            }
        }

        private static TER.TDKHOA.PangeaTrade.QuizFetchFailureReason ClassifyRequestFailure(UnityWebRequest webRequest)
        {
            long status = webRequest.responseCode;
            string error = webRequest.error ?? string.Empty;

            if (status == 408 || status == 504 || error.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0)
                return TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.Timeout;

            if (status == 401 || status == 403)
                return TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.AuthOrTokenError;

            if (status == 429)
                return TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.QuotaExceeded;

            if (status >= 500)
                return TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.ServerError;

            return status > 0
                ? TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.ServerError
                : TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.NoInternet;
        }

        [Serializable]
        private class PangeaChatTurnPayload
        {
            public string role;
            public string content;
        }

        [Serializable]
        private class PangeaChatRequestPayload
        {
            public string userMessage;
            public string systemPrompt;
            public string modelName;
            public List<PangeaChatTurnPayload> history;
            public float temperature;
            public int maxOutputTokens;
        }

        [Serializable]
        private class PangeaChatDataPayload
        {
            public string reply;
            public string modelUsed;
        }

        [Serializable]
        private class PangeaChatApiResponse
        {
            public bool success;
            public string message;
            public PangeaChatDataPayload data;
        }

        private string GetOfflineFallbackReply(string userMessage)
        {
            string lower = userMessage.ToLower().Trim();

            // Phát hiện sơ bộ nếu người chơi hỏi bằng tiếng Anh
            bool isEnglish = lower.Contains("who ") || lower.Contains("what ") || lower.Contains("how ") || 
                             lower.Contains("where ") || lower.Contains("why ") || lower.Contains("you") || 
                             lower.Contains("help") || lower.Contains("key") || lower.Contains("door") || 
                             lower.Contains("exit") || lower.Contains("escape") || lower.Contains("sister");

            // Kiểm tra dấu tiếng Việt đặc trưng
            bool hasVietnameseDiacritics = lower.Contains("à") || lower.Contains("á") || lower.Contains("ạ") || 
                                           lower.Contains("ả") || lower.Contains("ã") || lower.Contains("â") || 
                                           lower.Contains("ă") || lower.Contains("đ") || lower.Contains("è") || 
                                           lower.Contains("é") || lower.Contains("ê") || lower.Contains("ì") || 
                                           lower.Contains("í") || lower.Contains("ò") || lower.Contains("ó") || 
                                           lower.Contains("ô") || lower.Contains("ơ") || lower.Contains("ù") || 
                                           lower.Contains("ú") || lower.Contains("ư") || lower.Contains("ỳ");

            if (isEnglish && !hasVietnameseDiacritics)
            {
                if (lower.Contains("key") || lower.Contains("door"))
                    return "The door to the truth requires forgotten pieces. Search for the three keys scattered in this realm.";
                if (lower.Contains("escape") || lower.Contains("exit") || lower.Contains("out"))
                    return "You wish to leave? The elevator is the only way out, but it will not open for one unready to face the truth.";
                if (lower.Contains("sister") || lower.Contains("kaine"))
                    return "Your sister is no longer here... Yet her whisper still lingers in the corners of this room. Do you hear it?";
                if (lower.Contains("who") || lower.Contains("pangea"))
                    return "I am Pangea, the silent architect beneath your fragile reality. Turn around, traveler—you stand too close to my edge.";

                return "There are no coincidences in this space. Everything you see is a reflection of your own fractured mind.";
            }

            // Phản hồi tiếng Việt
            if (lower.Contains("chìa") || lower.Contains("key") || lower.Contains("cửa"))
            {
                return "Cánh cửa dẫn đến sự thật luôn cần những mảnh ghép bị lãng quên. Hãy tìm 3 chiếc chìa khóa rải rác xung quanh.";
            }
            if (lower.Contains("thoát") || lower.Contains("ra ngoài") || lower.Contains("exit"))
            {
                return "Ngươi muốn rời khỏi đây? Thang máy là lối đi duy nhất, nhưng nó sẽ không mở cho kẻ chưa sẵn sàng đối mặt.";
            }
            if (lower.Contains("em gái") || lower.Contains("sister") || lower.Contains("kaine"))
            {
                return "Em gái ngươi không còn ở đây... Nhưng giọng nói ấy vẫn vang vọng trong từng góc phòng. Ngươi có nghe thấy không?";
            }
            if (lower.Contains("urania") || lower.Contains("ai") || lower.Contains("bạn là"))
            {
                return "Ta là Pangea, thực thể của The Backroom. Mọi thứ ngươi nhìn thấy nơi đây đều là sự phản chiếu của chính tâm trí ngươi.";
            }

            return "Không gian này không có lối rẽ ngẫu nhiên. Mọi thứ ngươi nhìn thấy đều là sự phản chiếu của chính tâm trí ngươi.";
        }

        #region TRADE QUIZ POOL DRAW (POST /api/questions/draw)

        [Serializable]
        private class DrawQuestionsRequestPayload
        {
            public int count;
            public string playSessionId;
            public List<string> excludeQuestionIds;
        }

        [Serializable]
        private class DrawnQuestionItemPayload
        {
            public string questionId;
            public string question;
            public string[] options;
            public int correctIndex;
        }

        [Serializable]
        private class DrawQuestionsDataPayload
        {
            public List<DrawnQuestionItemPayload> questions;
            public bool usedFallbackPool;
            public long remainingAvailableCount;
            public bool autoRefillTriggered;
        }

        [Serializable]
        private class DrawQuestionsApiResponse
        {
            public bool success;
            public string message;
            public string errorCode;
            public DrawQuestionsDataPayload data;
        }

        private bool isDrawingQuizFromPool;

        /// <summary>
        /// Draws 3 non-duplicate trade quiz questions from the Backend MongoDB question pool
        /// (POST /api/questions/draw), falling back cleanly to the offline bank if unavailable.
        /// </summary>
        public void GenerateTradeQuiz(Action<List<TER.TDKHOA.PangeaTrade.TradeQuizItem>> onReady)
        {
            GenerateTradeQuiz((questions, _) =>
            {
                if (questions != null && questions.Count >= 3)
                {
                    onReady?.Invoke(questions);
                }
                else
                {
                    var fallback = TER.TDKHOA.PangeaTrade.PangeaOfflineQuizBank.GetRandomQuestions(
                        3,
                        item => TER.TDKHOA.PangeaTrade.SingleplayerQuizSession.IsQuestionUsed(item.questionId, item.question));
                    TER.TDKHOA.PangeaTrade.SingleplayerQuizSession.MarkQuestionsUsed(fallback);
                    onReady?.Invoke(fallback);
                }
            });
        }

        /// <summary>
        /// Draws 3 trade quiz questions immediately from Backend POST /api/questions/draw
        /// using the current Singleplayer run's playSessionId and excludeQuestionIds.
        /// Never triggers direct AI generation from the client.
        /// </summary>
        public void GenerateTradeQuiz(
            Action<List<TER.TDKHOA.PangeaTrade.TradeQuizItem>, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason> onCompleted)
        {
            DrawTradeQuizFromPool(3, onCompleted);
        }

        public void DrawTradeQuizFromPool(
            int count,
            Action<List<TER.TDKHOA.PangeaTrade.TradeQuizItem>, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason> onCompleted)
        {
            if (this == null || !isActiveAndEnabled)
            {
                onCompleted?.Invoke(null, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.ManagerUnavailable);
                return;
            }

            if (isDrawingQuizFromPool)
            {
                Debug.LogWarning("[PangeaQuizPool] Ignored duplicate quiz draw request while another draw is in flight.");
                return;
            }

            StartCoroutine(DrawQuestionsFromPoolRoutine(Mathf.Clamp(count, 1, 10), onCompleted));
        }

        private IEnumerator DrawQuestionsFromPoolRoutine(
            int count,
            Action<List<TER.TDKHOA.PangeaTrade.TradeQuizItem>, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason> onCompleted)
        {
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                Debug.LogWarning("[PangeaQuizPool] No internet connection detected; falling back to offline quiz bank.");
                onCompleted?.Invoke(null, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.NoInternet);
                yield break;
            }

            string token = TER.Auth.AuthManager.Instance != null ? TER.Auth.AuthManager.Instance.Token : null;
            if (string.IsNullOrWhiteSpace(token))
            {
                Debug.Log("[PangeaQuizPool] Running Singleplayer without backend JWT session; using offline quiz bank.");
                onCompleted?.Invoke(null, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.AuthOrTokenError);
                yield break;
            }

            isDrawingQuizFromPool = true;
            string url = $"{TER.Auth.AuthConfig.ApiBaseUrl}/api/questions/draw";
            int timeout = Mathf.Max(1, Mathf.RoundToInt(RequestTimeoutSeconds));

            var requestPayload = new DrawQuestionsRequestPayload
            {
                count = count,
                playSessionId = TER.TDKHOA.PangeaTrade.SingleplayerQuizSession.PlaySessionId,
                excludeQuestionIds = TER.TDKHOA.PangeaTrade.SingleplayerQuizSession.GetUsedQuestionIdsSnapshot()
            };

            string requestJson = JsonUtility.ToJson(requestPayload);
            byte[] bodyRaw = Encoding.UTF8.GetBytes(requestJson);

            try
            {
                using (UnityWebRequest webRequest = new UnityWebRequest(url, "POST"))
                {
                    webRequest.uploadHandler = new UploadHandlerRaw(bodyRaw);
                    webRequest.downloadHandler = new DownloadHandlerBuffer();
                    webRequest.SetRequestHeader("Content-Type", "application/json");
                    webRequest.SetRequestHeader("Accept", "application/json");
                    webRequest.SetRequestHeader("Authorization", $"Bearer {token}");
                    webRequest.timeout = timeout;

                    yield return webRequest.SendWebRequest();

                    if (this == null)
                    {
                        yield break;
                    }

                    string responseText = webRequest.downloadHandler != null ? webRequest.downloadHandler.text : string.Empty;

                    if (webRequest.result == UnityWebRequest.Result.Success && !string.IsNullOrWhiteSpace(responseText))
                    {
                        List<TER.TDKHOA.PangeaTrade.TradeQuizItem> validQuestions = ParseDrawnQuestionsResponse(
                            responseText,
                            out bool usedFallbackPool,
                            out long remainingAvailable,
                            out bool autoRefillTriggered);

                        if (validQuestions != null && validQuestions.Count >= count)
                        {
                            var selected = validQuestions.GetRange(0, count);
                            TER.TDKHOA.PangeaTrade.SingleplayerQuizSession.MarkQuestionsUsed(selected);

                            Debug.Log(
                                $"[PangeaQuizPool] Drew {selected.Count} question(s) from DB pool " +
                                $"(session={requestPayload.playSessionId}, remainingAvailable={remainingAvailable}, " +
                                $"autoRefillTriggered={autoRefillTriggered}, usedServerFallback={usedFallbackPool}).");

                            onCompleted?.Invoke(selected, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.None);
                            yield break;
                        }

                        Debug.LogWarning("[PangeaQuizPool] Draw response contained fewer valid questions than required; using offline fallback.");
                        onCompleted?.Invoke(null, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.InvalidResponse);
                        yield break;
                    }

                    var failureReason = ClassifyRequestFailure(webRequest);
                    Debug.LogWarning($"[PangeaQuizPool] Draw API error ({webRequest.responseCode}, {failureReason}): {webRequest.error} | {responseText}");
                    onCompleted?.Invoke(null, failureReason);
                }
            }
            finally
            {
                isDrawingQuizFromPool = false;
            }
        }

        private static List<TER.TDKHOA.PangeaTrade.TradeQuizItem> ParseDrawnQuestionsResponse(
            string responseText,
            out bool usedFallbackPool,
            out long remainingAvailable,
            out bool autoRefillTriggered)
        {
            usedFallbackPool = false;
            remainingAvailable = 0;
            autoRefillTriggered = false;

            try
            {
                var parsed = JsonUtility.FromJson<DrawQuestionsApiResponse>(responseText);
                if (parsed == null || !parsed.success || parsed.data == null || parsed.data.questions == null)
                {
                    return null;
                }

                usedFallbackPool = parsed.data.usedFallbackPool;
                remainingAvailable = parsed.data.remainingAvailableCount;
                autoRefillTriggered = parsed.data.autoRefillTriggered;

                var validQuestions = new List<TER.TDKHOA.PangeaTrade.TradeQuizItem>(parsed.data.questions.Count);
                for (int i = 0; i < parsed.data.questions.Count; i++)
                {
                    var item = parsed.data.questions[i];
                    if (item == null ||
                        string.IsNullOrWhiteSpace(item.question) ||
                        item.options == null ||
                        item.options.Length < 2)
                    {
                        continue;
                    }

                    int safeIndex = (item.correctIndex >= 0 && item.correctIndex < item.options.Length)
                        ? item.correctIndex
                        : 0;

                    validQuestions.Add(new TER.TDKHOA.PangeaTrade.TradeQuizItem(
                        item.question.Trim(),
                        item.options,
                        safeIndex,
                        correctMask: null,
                        questionId: item.questionId));
                }

                return validQuestions;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PangeaQuizPool] Failed to parse /api/questions/draw response: {ex.Message}");
                return null;
            }
        }

        #endregion
    }
}

