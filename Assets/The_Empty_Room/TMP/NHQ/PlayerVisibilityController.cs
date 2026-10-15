using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace TER.Player.Visibility
{
    public class PlayerVisibilityController : NetworkBehaviour
    {
        [Header("Cấu hình Hiển thị (Kéo các mesh muốn GIẤU vào đây)")]
        [Tooltip("Tuyệt đối KHÔNG kéo bộ phận Hand (Tay) vào list này!")]
        [SerializeField] private List<Renderer> bodyPartsToHide = new List<Renderer>();

        [Header("Thành phần cần tắt của người chơi khác")]
        [SerializeField] private Camera playerCamera;
        [SerializeField] private AudioListener audioListener;

        [Header("Trạng thái Game")]
        [Tooltip("BỎ TÍCH ô này để chạy chuẩn cho chế độ Single-player.")]
        public bool isInLobby = false;

        private void Start()
        {
            // 1. CHẠY CHO SINGLE-PLAYER (OFFLINE)
            // Nếu không có mạng (NetworkManager chưa bật), game tự hiểu là chơi Single-player
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            {
                ApplyVisibility();
            }
        }

        public override void OnNetworkSpawn()
        {
            isInLobby = true;
            ApplyVisibility();

            // FIX: Tự động xếp hàng chuẩn xác 100% bỏ qua mọi độ trễ Relay
            if (isInLobby)
            {
                int maxPlayers = 4; // Bác có thể sửa số này cho khớp với SessionManager
                int playerIndex = (int)(OwnerClientId % (ulong)maxPlayers);
                float spacing = 2f;
                float xPos = (playerIndex * spacing) - ((maxPlayers - 1) * spacing / 2f);

                // Tạm tắt Character Controller -> Di chuyển -> Bật lại
                var cc = GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;

                transform.position = new Vector3(xPos, 0f, 0f);
                transform.rotation = Quaternion.Euler(0, 180, 0);

                if (cc != null) cc.enabled = true;
            }
        }

        // Hàm này gọi khi bấm nút "Bắt đầu Game" để chuyển từ Sảnh vào Map chơi
        public void SetLobbyState(bool inLobby)
        {
            isInLobby = inLobby;
            ApplyVisibility();
        }

        public void ApplyVisibility()
        {
            // --- XÁC ĐỊNH CHỦ NHÂN ---
            bool isLocal = true; // Mặc định luôn là của mình (dành cho Single-player)

            // Nếu đang có mạng Online, quyền làm chủ phụ thuộc vào IsOwner
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && IsSpawned)
            {
                isLocal = IsOwner;
            }

            // --- 1. XỬ LÝ BODY ---
            foreach (Renderer part in bodyPartsToHide)
            {
                if (part != null)
                {
                    if (isInLobby)
                    {
                        // Ở Sảnh Multiplayer: Hiện full thân thể
                        part.enabled = true;
                    }
                    else
                    {
                        // Chơi Single-player HOẶC Đã vào Game Multi: Tàng hình mình, Hiện người khác
                        part.enabled = !isLocal;
                    }
                }
            }

            // --- 2. XỬ LÝ CAMERA & ÂM THANH ---
            if (isInLobby)
            {
                // Ở Sảnh Multiplayer: Tắt Camera nhân vật để nhường góc cho Camera Scene
                if (playerCamera != null) playerCamera.enabled = false;
                if (audioListener != null) audioListener.enabled = false;
            }
            else
            {
                // Chơi Single-player HOẶC Đã vào Game Multi: Chỉ bật Camera của máy mình
                if (playerCamera != null) playerCamera.enabled = isLocal;
                if (audioListener != null) audioListener.enabled = isLocal;
            }
        }
    }
}