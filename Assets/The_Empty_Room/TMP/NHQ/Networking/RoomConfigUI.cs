using TMPro;
using TER.Services;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Networking.UI
{
    public class RoomConfigUI : MonoBehaviour
    {
        [Header("1. Nút Chọn Độ Khó (Easy / Medium / Hard)")]
        [SerializeField] private Button btnEasy;
        [SerializeField] private Button btnMedium;
        [SerializeField] private Button btnHard;

        [Header("2. Nút Chọn Số Màn Chơi (1 hoặc 2 Màn)")]
        [SerializeField] private Button btnOneLevel;
        [SerializeField] private Button btnTwoLevels;
        [Tooltip("Tùy chọn: Nếu chọn 1 màn, cho phép chọn chơi Level 0 hay Level 29")]
        [SerializeField] private GameObject singleLevelPickerRoot;
        [SerializeField] private Button btnFloor0;
        [SerializeField] private Button btnFloor29;

        [Header("3. Hiển Thị Thông Tin & Màu Nút Đang Chọn")]
        [SerializeField] private TMP_Text txtConfigSummary;
        [SerializeField] private Color selectedColor = new Color(0.2f, 0.8f, 0.3f, 1f);
        [SerializeField] private Color normalColor = new Color(0.25f, 0.25f, 0.25f, 1f);

        private void Start()
        {
            // Gắn sự kiện click tự động, không cần kéo tay từng hàm OnClick trong Inspector
            if (btnEasy != null) btnEasy.onClick.AddListener(() => SelectDifficulty(0));
            if (btnMedium != null) btnMedium.onClick.AddListener(() => SelectDifficulty(1));
            if (btnHard != null) btnHard.onClick.AddListener(() => SelectDifficulty(2));

            if (btnOneLevel != null) btnOneLevel.onClick.AddListener(() => SelectLevelCount(1));
            if (btnTwoLevels != null) btnTwoLevels.onClick.AddListener(() => SelectLevelCount(2));
            if (btnFloor0 != null) btnFloor0.onClick.AddListener(() => SelectSingleFloor(0));
            if (btnFloor29 != null) btnFloor29.onClick.AddListener(() => SelectSingleFloor(1));

            // Khởi tạo trạng thái mặc định khi mở UI
            RefreshUI();
        }

        private void OnEnable()
        {
            SessionManager.OnRoomConfigSynced += RefreshUI;
            RefreshUI();
        }

        private void OnDisable()
        {
            SessionManager.OnRoomConfigSynced -= RefreshUI;
        }

        public void SelectDifficulty(int diffIndex)
        {
            if (!CanModifyConfig()) return;

            if (SessionManager.Instance != null)
                SessionManager.Instance.SetDifficultyFromUI(diffIndex);
            else
                SessionManager.SelectedDifficulty = (GameDifficulty)Mathf.Clamp(diffIndex, 0, 2);

            RefreshUI();
        }

        public void SelectLevelCount(int levelCount)
        {
            if (!CanModifyConfig()) return;

            if (SessionManager.Instance != null)
                SessionManager.Instance.SetLevelCountFromUI(levelCount);
            else
                SessionManager.SelectedLevelCount = Mathf.Clamp(levelCount, 1, 2);

            RefreshUI();
        }

        public void SelectSingleFloor(int floorIndex)
        {
            if (!CanModifyConfig()) return;

            if (SessionManager.Instance != null)
                SessionManager.Instance.SetSingleFloorFromUI(floorIndex);
            else
                SessionManager.SelectedSingleFloorIndex = Mathf.Clamp(floorIndex, 0, 1);

            RefreshUI();
        }

        private bool CanModifyConfig()
        {
            // Nếu chưa vào mạng (đang ở bảng Tạo phòng) hoặc là Host thì được phép bấm đổi
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
                return true;

            return NetworkManager.Singleton.IsServer;
        }

        public void RefreshUI()
        {
            GameDifficulty diff = SessionManager.SelectedDifficulty;
            int levels = SessionManager.SelectedLevelCount;

            // Làm nổi bật nút đang được chọn
            SetButtonHighlight(btnEasy, diff == GameDifficulty.Easy);
            SetButtonHighlight(btnMedium, diff == GameDifficulty.Medium);
            SetButtonHighlight(btnHard, diff == GameDifficulty.Hard);

            SetButtonHighlight(btnOneLevel, levels == 1);
            SetButtonHighlight(btnTwoLevels, levels == 2);

            if (singleLevelPickerRoot != null)
                singleLevelPickerRoot.SetActive(levels == 1);

            int singleFloor = SessionManager.SelectedSingleFloorIndex;
            SetButtonHighlight(btnFloor0, singleFloor == 0);
            SetButtonHighlight(btnFloor29, singleFloor == 1);

            // Khóa nút nếu là máy Client đang ngồi trong phòng chờ
            bool interactable = CanModifyConfig();
            SetButtonInteractable(btnEasy, interactable);
            SetButtonInteractable(btnMedium, interactable);
            SetButtonInteractable(btnHard, interactable);
            SetButtonInteractable(btnOneLevel, interactable);
            SetButtonInteractable(btnTwoLevels, interactable);
            SetButtonInteractable(btnFloor0, interactable);
            SetButtonInteractable(btnFloor29, interactable);

            if (txtConfigSummary != null)
            {
                int enemies = SessionManager.GetTargetEnemyCount();
                float mult = SessionManager.GetDifficultyStatMultiplier();
                txtConfigSummary.text = $"Độ khó: <b>{diff}</b> ({enemies} Quái/màn | Chỉ số x{mult:0.0}) | Số màn: <b>{levels}</b> | Giới hạn: <b>30 Phút</b>";
            }
        }

        private void SetButtonHighlight(Button btn, bool isSelected)
        {
            if (btn == null) return;
            Image img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.color = isSelected ? selectedColor : normalColor;
            }
        }

        private void SetButtonInteractable(Button btn, bool state)
        {
            if (btn != null) btn.interactable = state;
        }
    }
}