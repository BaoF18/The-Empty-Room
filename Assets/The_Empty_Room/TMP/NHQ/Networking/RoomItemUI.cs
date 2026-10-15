using UnityEngine;
using TMPro;
using UnityEngine.UI;
using Unity.Services.Multiplayer;
using System;

namespace TER.UI
{
    public class RoomItemUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text userNumberText;
        [SerializeField] private TMP_Text stateText;
        [SerializeField] private Button joinBtn;

        private string sessionId;
        private bool hasPassword;

        /// <summary>
        /// Hàm này được gọi khi UIManager đẻ ra Prefab, dùng để đổ dữ liệu vào UI
        /// </summary>
        public void Setup(ISessionInfo sessionInfo, Action<string, bool> onJoinClicked)
        {
            sessionId = sessionInfo.Id;
            hasPassword = sessionInfo.HasPassword;

            // Đổ text lên UI
            nameText.text = sessionInfo.Name;

            // ĐÃ FIX: Tính số người hiện tại bằng cách lấy Tổng số trừ đi Chỗ trống
            int currentPlayerCount = sessionInfo.MaxPlayers - sessionInfo.AvailableSlots;
            userNumberText.text = $"{currentPlayerCount}/{sessionInfo.MaxPlayers}";

            stateText.text = hasPassword ? "Có Pass" : "Mở";

            // Đổi màu chữ State cho trực quan
            stateText.color = hasPassword ? Color.yellow : Color.green;

            // Xóa sự kiện cũ (tránh lỗi bấm 1 ra 2) và gắn sự kiện mới
            joinBtn.onClick.RemoveAllListeners();
            joinBtn.onClick.AddListener(() => onJoinClicked(sessionId, hasPassword));
        }
    }
}