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

        #region TRADE QUIZ GENERATION

        /// <summary>
        /// Tạo 3 câu đố trắc nghiệm cho minigame Trade: gọi Gemini Flash API và tự parse JSON, có sẵn fallback offline.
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
                    onReady?.Invoke(TER.TDKHOA.PangeaTrade.PangeaOfflineQuizBank.GetRandomQuestions(3));
                }
            });
        }

        private const int MaxInvalidResponseRetries = 1;

        /// <summary>
        /// Requests 3 trade quiz questions from Gemini via backend and reports any failure reason.
        /// Retries once automatically when Gemini returns truncated or malformed JSON.
        /// </summary>
        public void GenerateTradeQuiz(
            Action<List<TER.TDKHOA.PangeaTrade.TradeQuizItem>, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason> onCompleted)
        {
            string basePrompt = !string.IsNullOrWhiteSpace(tradeQuizPrompt)
                ? tradeQuizPrompt
                : "Hãy tạo chính xác 3 câu đố ngắn bằng tiếng Việt...";

            // Append strict formatting constraints at runtime so serialized prefab prompts also stay valid JSON.
            string prompt = basePrompt +
                "\nLưu ý quan trọng: Mỗi câu hỏi và đáp án phải ngắn gọn trên 1 dòng, tuyệt đối không xuống dòng hoặc dùng dấu ngoặc kép (\") bên trong nội dung chữ (hãy dùng dấu nháy đơn nếu cần). Chỉ trả về đúng mảng JSON hợp lệ gồm 3 phần tử.";

            RequestTradeQuizAttempt(prompt, MaxInvalidResponseRetries, onCompleted);
        }

        private void RequestTradeQuizAttempt(
            string prompt,
            int remainingRetries,
            Action<List<TER.TDKHOA.PangeaTrade.TradeQuizItem>, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason> onCompleted)
        {
            if (this == null || !isActiveAndEnabled)
            {
                onCompleted?.Invoke(null, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.ManagerUnavailable);
                return;
            }

            StartCoroutine(CallBackendPangeaDetailedRoutine(
                prompt,
                null,
                2048,
                (success, reply, failureReason) =>
                {
                    if (!success)
                    {
                        if (failureReason == TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.InvalidResponse && remainingRetries > 0)
                        {
                            Debug.LogWarning("[PANGEA AI] Invalid backend response for trade quiz; retrying once...");
                            RequestTradeQuizAttempt(prompt, remainingRetries - 1, onCompleted);
                            return;
                        }

                        onCompleted?.Invoke(null, failureReason);
                        return;
                    }

                    var questions = ParseQuizJson(reply);
                    if (questions != null && questions.Count >= 3)
                    {
                        var selectedQuestions = questions.GetRange(0, 3);
                        string modelLabel = !string.IsNullOrWhiteSpace(lastUsedModelName)
                            ? lastUsedModelName
                            : (config != null && !string.IsNullOrWhiteSpace(config.ModelName) ? config.ModelName : "gemini-flash-lite-latest");
                        Debug.Log($"[PANGEA AI] Successfully fetched {selectedQuestions.Count} quiz questions from Gemini API (model={modelLabel}, endpoint={TER.Auth.AuthConfig.ApiBaseUrl}/api/Pangea/chat).");
                        onCompleted?.Invoke(selectedQuestions, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.None);
                    }
                    else if (remainingRetries > 0)
                    {
                        Debug.LogWarning("[PANGEA AI] Failed to parse Gemini quiz JSON; retrying once...");
                        RequestTradeQuizAttempt(prompt, remainingRetries - 1, onCompleted);
                    }
                    else
                    {
                        Debug.LogWarning("[PANGEA AI] Lỗi parse JSON đố vui từ Gemini.");
                        onCompleted?.Invoke(null, TER.TDKHOA.PangeaTrade.QuizFetchFailureReason.InvalidResponse);
                    }
                },
                QuizJsonSystemPrompt,
                0.4f));
        }

        private List<TER.TDKHOA.PangeaTrade.TradeQuizItem> ParseQuizJson(string rawReply)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(rawReply)) return null;

                string cleaned = rawReply.Trim();
                if (cleaned.StartsWith("```json", StringComparison.OrdinalIgnoreCase)) cleaned = cleaned.Substring(7);
                else if (cleaned.StartsWith("```")) cleaned = cleaned.Substring(3);
                if (cleaned.EndsWith("```")) cleaned = cleaned.Substring(0, cleaned.Length - 3);
                cleaned = cleaned.Trim();

                int startIdx = cleaned.IndexOf('[');
                int endIdx = cleaned.LastIndexOf(']');
                if (startIdx >= 0 && endIdx > startIdx)
                {
                    cleaned = cleaned.Substring(startIdx, endIdx - startIdx + 1);
                }

                cleaned = SanitizeJsonControlChars(cleaned);

                string wrappedJson = "{\"questions\":" + cleaned + "}";
                var pkg = JsonUtility.FromJson<TER.TDKHOA.PangeaTrade.TradeQuizPackage>(wrappedJson);
                if (pkg != null && pkg.questions != null)
                {
                    var validQuestions = new List<TER.TDKHOA.PangeaTrade.TradeQuizItem>();
                    for (int i = 0; i < pkg.questions.Count; i++)
                    {
                        var item = pkg.questions[i];
                        if (item == null || string.IsNullOrWhiteSpace(item.question) || item.options == null || item.options.Length < 2)
                            continue;

                        if (item.correctIndex < 0 || item.correctIndex >= item.options.Length)
                            item.correctIndex = 0;

                        validQuestions.Add(item);
                    }

                    if (validQuestions.Count >= 3)
                        return validQuestions;
                }
            }
            catch (Exception ex)
            {
                string preview = rawReply != null && rawReply.Length > 400
                    ? rawReply.Substring(0, 200) + " ... " + rawReply.Substring(rawReply.Length - 200)
                    : rawReply;
                Debug.LogWarning($"[PANGEA AI] Parse quiz exception: {ex.Message} | rawLen={(rawReply != null ? rawReply.Length : 0)} | raw={preview}");
            }
            return null;
        }

        private static string SanitizeJsonControlChars(string json)
        {
            var sb = new StringBuilder(json.Length);
            bool inString = false;
            bool escaped = false;

            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (escaped)
                    {
                        sb.Append(c);
                        escaped = false;
                        continue;
                    }

                    if (c == '\\')
                    {
                        sb.Append(c);
                        escaped = true;
                        continue;
                    }

                    if (c == '"')
                    {
                        inString = false;
                        sb.Append(c);
                        continue;
                    }

                    if (c == '\r' || c == '\n' || c == '\t')
                    {
                        sb.Append(' ');
                        continue;
                    }
                }
                else if (c == '"')
                {
                    inString = true;
                }

                sb.Append(c);
            }

            return sb.ToString();
        }

        #endregion
    }
}

