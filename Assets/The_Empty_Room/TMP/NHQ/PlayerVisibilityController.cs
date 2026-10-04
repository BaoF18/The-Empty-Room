using System.Collections.Generic;
using UnityEngine;

namespace TER.Player.Visibility
{
    public class PlayerVisibilityController : MonoBehaviour
    {
        [Header("Cấu hình Hiển thị (Kéo các mesh muốn GIẤU vào đây)")]
        [Tooltip("Tuyệt đối KHÔNG kéo bộ phận Hand (Tay) vào list này!")]
        [SerializeField] private List<Renderer> bodyPartsToHide = new List<Renderer>();

        [Header("Thành phần cần tắt của người chơi khác")]
        [Tooltip("Kéo Main Camera của nhân vật vào đây")]
        [SerializeField] private Camera playerCamera;
        [Tooltip("Kéo AudioListener (thường nằm trên Main Camera) vào đây")]
        [SerializeField] private AudioListener audioListener;

        [Header("Mô phỏng Multiplayer")]
        public bool isLocalPlayer = true;

        private void Start()
        {
            ApplyVisibility();
        }

        public void ApplyVisibility()
        {
            // 1. Xử lý hiển thị cơ thể
            foreach (Renderer part in bodyPartsToHide)
            {
                if (part != null)
                {
                    // Nếu là mình chơi -> part.enabled = false (Ẩn đi)
                    // Nếu là người khác -> part.enabled = true (Hiện lên)
                    part.enabled = !isLocalPlayer;
                }
            }

            // 2. Xử lý Camera & Âm thanh
            // Chỉ bật lên (true) nếu đây là nhân vật của chính mình điều khiển
            if (playerCamera != null) playerCamera.enabled = isLocalPlayer;
            if (audioListener != null) audioListener.enabled = isLocalPlayer;
        }
    }
}