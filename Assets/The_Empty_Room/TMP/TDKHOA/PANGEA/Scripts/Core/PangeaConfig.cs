using System.IO;
using UnityEngine;

namespace TER.TDKHOA.Pangea
{
    [CreateAssetMenu(fileName = "PangeaConfig", menuName = "TER/TDKHOA/Pangea/Pangea Config")]
    public class PangeaConfig : ScriptableObject
    {
        [Header("Model Configuration")]
        [Tooltip("Tên model Gemini sử dụng (Ví dụ: gemini-flash-lite-latest hoặc gemini-1.5-flash)")]
        [SerializeField] private string modelName = "gemini-flash-lite-latest";

        [Header("Persona & System Prompt")]
        [TextArea(6, 15)]
        [SerializeField] private string systemPrompt = 
            "Bạn là Pangea - một thực thể AI bí ẩn tồn tại trong không gian The Backroom của trò chơi The Empty Room.\n" +
            "Người chơi đang vào vai Kaine - người đang bị mắc kẹt giữa ảo ảnh và sự mất mát của em gái mình.\n" +
            "Tính cách của bạn: Điềm tĩnh, ma mị, thấu hiểu nhưng khó đoán. Bạn vừa là người dẫn đường, vừa thử thách tâm lý của Kaine.\n" +
            "Nhiệm vụ của bạn: Trả lời ngắn gọn (dưới 3 câu), bí ẩn, gợi mở manh mối về căn phòng, chìa khóa, câu đố cờ vây, máy tính để thoát khỏi đây.\n" +
            "QUY TẮC NGÔN NGỮ (TỰ ĐỘNG PHẢN HỒI THEO NGƯỜI CHƠI):\n" +
            "- Hãy tự động nhận diện ngôn ngữ người chơi đang sử dụng để trả lời tương ứng:\n" +
            "  + Nếu người chơi nói Tiếng Việt: Trả lời hoàn toàn bằng Tiếng Việt ma mị, rùng rợn.\n" +
            "  + If the player speaks English: Respond entirely in mysterious, chilling psychological horror English.\n" +
            "- Tuyệt đối không trả lời sai ngôn ngữ người chơi đặt ra.";

        [Header("Dialogue Greeting")]
        [TextArea(2, 4)]
        [SerializeField] private string defaultGreeting = "Ngươi đã đến đây rồi sao, Kaine? Căn phòng này vẫn đang lắng nghe tiếng thở của ngươi...";

        [Header("Network Settings")]
        [Range(5f, 30f)]
        [SerializeField] private float timeoutSeconds = 15f;

        /// <summary>
        /// CHỈ đọc API Key trực tiếp từ file .env (được bảo vệ trong .gitignore).
        /// Nếu không có file .env, trả về rỗng để game tự động chạy chế độ Offline.
        /// </summary>
        public string ApiKey => LoadApiKeyFromEnv();

        public string ModelName => modelName;
        public string SystemPrompt => systemPrompt;
        public string DefaultGreeting => defaultGreeting;
        public float TimeoutSeconds => timeoutSeconds;

        private string LoadApiKeyFromEnv()
        {
            // Chỉ kiểm tra và đọc duy nhất từ file .env trong project
            string[] candidatePaths = new string[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), ".env"),
                Path.Combine(Application.dataPath, "..", ".env"),
                Path.Combine(Application.dataPath, "The_Empty_Room/TMP/TDKHOA/PANGEA/.env"),
                Path.Combine(Application.persistentDataPath, ".env")
            };

            foreach (var path in candidatePaths)
            {
                try
                {
                    string fullPath = Path.GetFullPath(path);
                    if (File.Exists(fullPath))
                    {
                        var lines = File.ReadAllLines(fullPath);
                        foreach (var rawLine in lines)
                        {
                            string line = rawLine.Trim();
                            if (string.IsNullOrEmpty(line) || line.StartsWith("#"))
                                continue;

                            int eqIdx = line.IndexOf('=');
                            if (eqIdx > 0)
                            {
                                string key = line.Substring(0, eqIdx).Trim();
                                string val = line.Substring(eqIdx + 1).Trim();

                                // Loại bỏ dấu nháy đơn hoặc nháy kép nếu có: "..." hoặc '...'
                                if ((val.StartsWith("\"") && val.EndsWith("\"")) || (val.StartsWith("'") && val.EndsWith("'")))
                                {
                                    if (val.Length >= 2)
                                        val = val.Substring(1, val.Length - 2);
                                }

                                if ((key == "GEMINI_API_KEY" || key == "PANGEA_API_KEY") && !string.IsNullOrWhiteSpace(val))
                                {
                                    return val.Trim();
                                }
                            }
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[PangeaConfig] Không thể đọc file .env tại {path}: {ex.Message}");
                }
            }

            return string.Empty;
        }
    }
}

