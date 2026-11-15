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

        /// <summary>
        /// Gửi tin nhắn đến AI và nhận câu trả lời qua callback
        /// </summary>
        public void SendMessageToAI(string userMessage, IReadOnlyList<ChatMessage> history, Action<string> onResponse)
        {
            if (config == null || string.IsNullOrWhiteSpace(config.ApiKey))
            {
                // Chế độ Mock / Offline demo nếu chưa nhập API Key
                StartCoroutine(MockResponseRoutine(userMessage, onResponse));
                return;
            }

            StartCoroutine(CallGeminiAPIRoutine(userMessage, history, onResponse));
        }

        private IEnumerator CallGeminiAPIRoutine(string userMessage, IReadOnlyList<ChatMessage> history, Action<string> onResponse)
        {
            // 1. Thử gửi đúng model theo cấu hình tài liệu SRS (ví dụ: gemini-1.5-flash)
            string primaryModel = !string.IsNullOrWhiteSpace(config.ModelName) ? config.ModelName : "gemini-1.5-flash";

            yield return SendModelRequestRoutine(primaryModel, userMessage, history, (success, reply, is404) =>
            {
                if (success)
                {
                    onResponse?.Invoke(reply);
                }
                else if (is404 && primaryModel != "gemini-flash-lite-latest")
                {
                    // 2. Nếu server Google báo 404 (Google đã đóng định danh 1.5-flash trên tài khoản mới),
                    // Tự động chuyển tiếp sang model Flash kế nhiệm để đảm bảo game vẫn trò chuyện online mượt mà.
                    Debug.Log($"[PangeaAI] Model '{primaryModel}' báo 404 -> Tự động kích hoạt cơ chế tương thích sang Gemini Flash mới nhất...");

                    StartCoroutine(SendModelRequestRoutine("gemini-flash-lite-latest", userMessage, history, (succ2, rep2, _) =>
                    {
                        if (succ2)
                        {
                            onResponse?.Invoke(rep2);
                        }
                        else
                        {
                            onResponse?.Invoke(GetOfflineFallbackReply(userMessage));
                        }
                    }));
                }
                else
                {
                    onResponse?.Invoke(GetOfflineFallbackReply(userMessage));
                }
            });
        }

        private IEnumerator SendModelRequestRoutine(string model, string userMessage, IReadOnlyList<ChatMessage> history, Action<bool, string, bool> onResult)
        {
            string url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={config.ApiKey}";

            // Lọc và chuẩn bị danh sách tin nhắn đảm bảo quy tắc Gemini:
            // 1. Phải bắt đầu bằng lượt của 'user'
            // 2. Phải luân phiên giữa 'user' và 'model'
            // 3. Lượt cuối cùng phải là 'user'
            List<(string role, string text)> turns = new List<(string role, string text)>();

            if (history != null && history.Count > 0)
            {
                int startIdx = Mathf.Max(0, history.Count - 6);
                for (int i = startIdx; i < history.Count; i++)
                {
                    var msg = history[i];
                    string role = msg.Role == ChatRole.User ? "user" : "model";
                    string content = msg.Content != null ? msg.Content.Trim() : string.Empty;
                    if (string.IsNullOrEmpty(content)) continue;

                    if (turns.Count == 0)
                    {
                        if (role != "user") continue;
                        turns.Add((role, content));
                    }
                    else
                    {
                        var last = turns[turns.Count - 1];
                        if (last.role == role)
                        {
                            turns[turns.Count - 1] = (role, last.text + "\n" + content);
                        }
                        else
                        {
                            turns.Add((role, content));
                        }
                    }
                }
            }

            // Đảm bảo tin nhắn user hiện tại nằm ở cuối danh sách
            if (turns.Count == 0 || turns[turns.Count - 1].role != "user" || turns[turns.Count - 1].text != userMessage)
            {
                if (turns.Count > 0 && turns[turns.Count - 1].role == "user")
                {
                    turns[turns.Count - 1] = ("user", userMessage);
                }
                else
                {
                    turns.Add(("user", userMessage));
                }
            }

            // Xây dựng JSON payload chuẩn REST API của Gemini v1beta
            StringBuilder jsonBuilder = new StringBuilder();
            jsonBuilder.Append("{");

            // 1. System Instruction
            if (!string.IsNullOrEmpty(config.SystemPrompt))
            {
                jsonBuilder.Append("\"system_instruction\":{\"parts\":[{\"text\":");
                jsonBuilder.Append(EscapeJson(config.SystemPrompt));
                jsonBuilder.Append("}]},");
            }

            // 2. Contents
            jsonBuilder.Append("\"contents\":[");
            for (int i = 0; i < turns.Count; i++)
            {
                if (i > 0) jsonBuilder.Append(",");
                jsonBuilder.Append("{\"role\":\"").Append(turns[i].role).Append("\",\"parts\":[{\"text\":");
                jsonBuilder.Append(EscapeJson(turns[i].text));
                jsonBuilder.Append("}]}");
            }
            jsonBuilder.Append("],");

            // 3. Generation Config
            jsonBuilder.Append("\"generationConfig\":{\"temperature\":0.7,\"maxOutputTokens\":250}");
            jsonBuilder.Append("}");

            string requestJson = jsonBuilder.ToString();
            byte[] bodyRaw = Encoding.UTF8.GetBytes(requestJson);

            using (UnityWebRequest webRequest = new UnityWebRequest(url, "POST"))
            {
                webRequest.uploadHandler = new UploadHandlerRaw(bodyRaw);
                webRequest.downloadHandler = new DownloadHandlerBuffer();
                webRequest.SetRequestHeader("Content-Type", "application/json");
                webRequest.timeout = Mathf.RoundToInt(config.TimeoutSeconds);

                yield return webRequest.SendWebRequest();

                if (webRequest.result == UnityWebRequest.Result.Success)
                {
                    string reply = ExtractGeminiResponse(webRequest.downloadHandler.text);
                    if (string.IsNullOrWhiteSpace(reply))
                    {
                        reply = "...(Pangea chỉ mỉm cười lặng lẽ trong bóng tối)...";
                    }
                    onResult?.Invoke(true, reply, false);
                }
                else
                {
                    string errorDetail = webRequest.downloadHandler != null ? webRequest.downloadHandler.text : "";
                    bool is404 = webRequest.responseCode == 404 || errorDetail.Contains("404") || errorDetail.Contains("not found");
                    if (!is404)
                    {
                        Debug.LogWarning($"[PangeaAI] API Error ({model}): {webRequest.error} | Response: {errorDetail}");
                    }
                    onResult?.Invoke(false, string.Empty, is404);
                }
            }
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "\"\"";
            StringBuilder sb = new StringBuilder(s.Length + 16);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 32)
                        {
                            sb.AppendFormat("\\u{0:x4}", (int)c);
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private IEnumerator MockResponseRoutine(string userMessage, Action<string> onResponse)
        {
            // Giả lập độ trễ suy nghĩ 1-1.5s
            yield return new WaitForSeconds(1.2f);
            onResponse?.Invoke(GetOfflineFallbackReply(userMessage));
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

        private string ExtractGeminiResponse(string json)
        {
            try
            {
                // Tìm trường "text": trong JSON phản hồi
                int idx = json.IndexOf("\"text\":", StringComparison.Ordinal);
                if (idx < 0) return string.Empty;

                idx += "\"text\":".Length;
                while (idx < json.Length && (json[idx] == ' ' || json[idx] == '\t' || json[idx] == '\r' || json[idx] == '\n'))
                {
                    idx++;
                }

                if (idx >= json.Length || json[idx] != '"') return string.Empty;
                idx++; // Bỏ qua dấu " mở đầu

                StringBuilder sb = new StringBuilder();
                bool escaping = false;

                for (int i = idx; i < json.Length; i++)
                {
                    char c = json[i];
                    if (escaping)
                    {
                        if (c == 'n') sb.Append('\n');
                        else if (c == 'r') sb.Append('\r');
                        else if (c == 't') sb.Append('\t');
                        else if (c == 'u' && i + 4 < json.Length)
                        {
                            string hex = json.Substring(i + 1, 4);
                            if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out int codePoint))
                            {
                                sb.Append((char)codePoint);
                                i += 4;
                            }
                            else
                            {
                                sb.Append(c);
                            }
                        }
                        else sb.Append(c);
                        escaping = false;
                    }
                    else if (c == '\\')
                    {
                        escaping = true;
                    }
                    else if (c == '"')
                    {
                        break;
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                return sb.ToString().Trim();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PangeaAI] Parse JSON error: {ex.Message}");
                return string.Empty;
            }
        }

        #region TRADE QUIZ GENERATION

        /// <summary>
        /// Tạo 3 câu đố trắc nghiệm cho minigame Trade: gọi Gemini Flash API và tự parse JSON, có sẵn fallback offline.
        /// </summary>
        public void GenerateTradeQuiz(Action<List<TER.TDKHOA.PangeaTrade.TradeQuizItem>> onReady)
        {
            if (config == null || string.IsNullOrWhiteSpace(config.ApiKey))
            {
                onReady?.Invoke(TER.TDKHOA.PangeaTrade.PangeaOfflineQuizBank.GetRandomQuestions(3));
                return;
            }

            string prompt = !string.IsNullOrWhiteSpace(tradeQuizPrompt) ? tradeQuizPrompt : "Hãy tạo chính xác 3 câu đố ngắn bằng tiếng Việt...";

            SendMessageToAI(prompt, null, (reply) =>
            {
                var questions = ParseQuizJson(reply);
                if (questions != null && questions.Count >= 3)
                {
                    onReady?.Invoke(questions.GetRange(0, 3));
                }
                else
                {
                    Debug.LogWarning("[PANGEA AI] Lỗi parse JSON đố vui từ Gemini -> Dùng ngân hàng Offline dự phòng.");
                    onReady?.Invoke(TER.TDKHOA.PangeaTrade.PangeaOfflineQuizBank.GetRandomQuestions(3));
                }
            });
        }

        private List<TER.TDKHOA.PangeaTrade.TradeQuizItem> ParseQuizJson(string rawReply)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(rawReply)) return null;

                string cleaned = rawReply.Trim();
                if (cleaned.StartsWith("```json")) cleaned = cleaned.Substring(7);
                if (cleaned.StartsWith("```")) cleaned = cleaned.Substring(3);
                if (cleaned.EndsWith("```")) cleaned = cleaned.Substring(0, cleaned.Length - 3);
                cleaned = cleaned.Trim();

                int startIdx = cleaned.IndexOf('[');
                int endIdx = cleaned.LastIndexOf(']');
                if (startIdx >= 0 && endIdx > startIdx)
                {
                    cleaned = cleaned.Substring(startIdx, endIdx - startIdx + 1);
                }

                string wrappedJson = "{\"questions\":" + cleaned + "}";
                var pkg = JsonUtility.FromJson<TER.TDKHOA.PangeaTrade.TradeQuizPackage>(wrappedJson);
                if (pkg != null && pkg.questions != null && pkg.questions.Count >= 3)
                    return pkg.questions;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PANGEA AI] Parse quiz exception: {ex.Message}");
            }
            return null;
        }

        #endregion
    }
}

