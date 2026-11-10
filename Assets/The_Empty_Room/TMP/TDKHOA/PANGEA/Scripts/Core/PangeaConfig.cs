using UnityEngine;

namespace TER.TDKHOA.Pangea
{
    [CreateAssetMenu(fileName = "PangeaConfig", menuName = "TER/TDKHOA/Pangea/Pangea Config")]
    public class PangeaConfig : ScriptableObject
    {
        [Header("API Configuration")]
        [Tooltip("Google Gemini API Key. Để trống nếu muốn chạy chế độ Offline/Mock demo.")]
        [SerializeField] private string apiKey = "";

        [Tooltip("Tên model Gemini sử dụng (Theo tài liệu SRS/SDD: gemini-1.5-flash)")]
        [SerializeField] private string modelName = "gemini-1.5-flash";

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

        public string ApiKey => apiKey;
        public string ModelName => modelName;
        public string SystemPrompt => systemPrompt;
        public string DefaultGreeting => defaultGreeting;
        public float TimeoutSeconds => timeoutSeconds;
    }
}

