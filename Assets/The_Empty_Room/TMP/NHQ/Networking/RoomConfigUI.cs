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

        [Header("2. Số vòng (1 đến 10). Nút trái giảm, nút phải tăng")]
        [SerializeField] private Button btnOneLevel;
        [SerializeField] private Button btnTwoLevels;
        [SerializeField] private GameObject singleLevelPickerRoot;
        [SerializeField] private Button btnFloor0;
        [SerializeField] private Button btnFloor29;
        [SerializeField] private TMP_Text RoudNumner;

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

            if (btnOneLevel != null) btnOneLevel.onClick.AddListener(() => AdjustRounds(-1));
            if (btnTwoLevels != null) btnTwoLevels.onClick.AddListener(() => AdjustRounds(1));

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
                SessionManager.SelectedLevelCount = Mathf.Clamp(levelCount, 1, FloorRecipe.MaxRounds);

            RefreshUI();
        }

        public void AdjustRounds(int delta)
        {
            SelectLevelCount(SessionManager.SelectedLevelCount + delta);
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
            int rounds = SessionManager.RoundCount;
            FloorRecipe opening = FloorRecipe.Resolve(diff, 0, rounds, 0);

            SetButtonHighlight(btnEasy, diff == GameDifficulty.Easy);
            SetButtonHighlight(btnMedium, diff == GameDifficulty.Medium);
            SetButtonHighlight(btnHard, diff == GameDifficulty.Hard);
            SetButtonLabel(btnOneLevel, "−");
            SetButtonLabel(btnTwoLevels, "+");
          

            if (singleLevelPickerRoot != null)
                singleLevelPickerRoot.SetActive(false);

            bool interactable = CanModifyConfig();
            SetButtonInteractable(btnEasy, interactable);
            SetButtonInteractable(btnMedium, interactable);
            SetButtonInteractable(btnHard, interactable);
            SetButtonInteractable(btnOneLevel, interactable);
            SetButtonInteractable(btnTwoLevels, interactable);
            SetButtonInteractable(btnFloor0, false);
            SetButtonInteractable(btnFloor29, false);

            if (RoudNumner != null)
                RoudNumner.text = rounds.ToString();

            if (txtConfigSummary != null)
            {
                float mult = SessionManager.GetDifficultyStatMultiplier();
                int loopPercent = Mathf.RoundToInt(opening.LoopChance * 100f);
                txtConfigSummary.alignment = TextAlignmentOptions.Justified;
                txtConfigSummary.margin = new Vector4(12f, 0f, 12f, 0f);
                int timeLimitSeconds = Mathf.RoundToInt(SessionManager.GetFloorTimeLimitSeconds());
                string timeLimitLabel = timeLimitSeconds >= 60 && timeLimitSeconds % 60 == 0
                    ? $"{timeLimitSeconds / 60} phút ({timeLimitSeconds} giây)"
                    : $"{timeLimitSeconds} giây";
                txtConfigSummary.text =
                    $"- Độ khó: <b>{diff}</b> | <b>{rounds}</b> vòng (vòng {rounds} là màn cuối)\n\n" +
                    $"- Vòng 1: chunk <b>{opening.ChunkSize}</b>, lối đi mở <b>{loopPercent}%</b>, <b>{opening.KillQuota}</b> kill, Quái có thể tồn tại <b>{opening.AliveCap}</b> | Máu x{mult:0.0}\n\n" +
                    $"- Sau mỗi vòng map sẽ to hơn, mê cung phức tạp hơn và nhiều quái hơn. Mỗi vòng {timeLimitLabel}.";
            }
        }

        private void SetButtonLabel(Button btn, string label)
        {
            if (btn == null) return;
            TMP_Text text = btn.GetComponentInChildren<TMP_Text>(true);
            if (text != null)
                text.text = label;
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