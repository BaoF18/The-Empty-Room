using System;
using UnityEngine;
using UnityEngine.Events;
using TER.MiniGame.ParkingTV.Core;
using TER.Story;

/// <summary>
/// Script dùng chung (Reusable) để phát tín hiệu nhiệm vụ khi người chơi chiến thắng một minigame.
/// Hỗ trợ:
/// 1. Tự động nhận diện ParkingMiniGame (Minigame đỗ xe trên TV).
/// 2. Hàm public ReportWin() / OnMinigameWon() để các minigame khác (hoặc nút bấm, UnityEvent) gọi trực tiếp.
/// 3. Hỗ trợ kiểm tra điều kiện tiên quyết (requiredSignal) trước khi cho phép gửi signal hoàn thành.
/// </summary>
public class SignalOnMinigameWin : MonoBehaviour
{
    [Header("Mission Signals (Tín hiệu nhiệm vụ)")]
    [Tooltip("Kênh sự kiện nhiệm vụ. Tự động tìm trong scene nếu để trống.")]
    [SerializeField] private MissionEventChannel eventChannel;

    [Tooltip("Tín hiệu/cờ bắt buộc phải có trước thì mới công nhận thắng (ví dụ: signal.urania.tv_approached). Để trống nếu không cần điều kiện.")]
    [SerializeField] private string requiredSignal;

    [Tooltip("Tín hiệu gửi đi khi thắng minigame (Ví dụ: signal.urania.tv_cleared)")]
    [SerializeField] private string signalId = "signal.urania.tv_cleared";

    [Tooltip("Chỉ gửi signal 1 lần duy nhất")]
    [SerializeField] private bool triggerOnce = true;

    [Header("Tích hợp tự động Minigame Đỗ Xe (ParkingTV)")]
    [Tooltip("Kéo ParkingMiniGame vào đây (nếu là minigame đỗ xe TV). Tự động tìm nếu để trống.")]
    [SerializeField] private ParkingMiniGame parkingMiniGame;

    [Header("Âm thanh & Phản hồi khi thắng (Tùy chọn)")]
    [SerializeField] private AudioClip winAudio;
    [TextArea(1, 3)]
    [SerializeField] private string winFeedbackMessage = "Bạn đã hoàn thành minigame và trích xuất thành công vé chứa mật khẩu!";

    [Header("Sự kiện mở rộng (UnityEvent)")]
    [Tooltip("Kích hoạt các hành động phụ khi thắng (bật đèn, tắt màn hình, mở cửa...)")]
    [SerializeField] private UnityEvent onMinigameWon;

    private bool hasTriggered;

    private void Awake()
    {
        // Tự động tìm ParkingMiniGame nếu chưa gán
        if (parkingMiniGame == null)
        {
            parkingMiniGame = GetComponent<ParkingMiniGame>() ?? GetComponentInChildren<ParkingMiniGame>(true);
        }
        if (parkingMiniGame == null)
        {
            parkingMiniGame = FindFirstObjectByType<ParkingMiniGame>(FindObjectsInactive.Include);
        }

        // Lắng nghe sự kiện hoàn thành của ParkingMiniGame
        if (parkingMiniGame != null)
        {
            parkingMiniGame.OnMiniGameCompleted += HandleParkingCompleted;
        }
    }

    private void OnDestroy()
    {
        if (parkingMiniGame != null)
        {
            parkingMiniGame.OnMiniGameCompleted -= HandleParkingCompleted;
        }
    }

    private void Update()
    {
        // Kiểm tra dự phòng nếu ParkingMiniGame đã xong mà chưa kích hoạt
        if (parkingMiniGame != null && parkingMiniGame.IsCompleted && !hasTriggered)
        {
            ReportWin();
        }
    }

    private void HandleParkingCompleted(string password)
    {
        ReportWin();
    }

    /// <summary>
    /// Gọi hàm này khi bất kỳ minigame nào thắng để gửi signal nhiệm vụ
    /// (Có thể gọi từ code, UnityEvent, hoặc nút bấm)
    /// </summary>
    public void ReportWin()
    {
        if (!isActiveAndEnabled || (triggerOnce && hasTriggered))
            return;

        // Kiểm tra điều kiện requiredSignal nếu có
        if (!string.IsNullOrWhiteSpace(requiredSignal))
        {
            var flags = TER.Flags.GameFlagStore.FindActiveStore();
            bool satisfied = (flags != null && flags.Has(requiredSignal));

            if (!satisfied)
            {
                var manager = FindFirstObjectByType<MissionManager>();
                if (manager != null && manager.HasReceivedSignal(requiredSignal))
                {
                    satisfied = true;
                }
            }

            // Nếu chưa thỏa mãn signal điều kiện thì chưa gửi signal thắng
            if (!satisfied)
                return;
        }

        if (string.IsNullOrWhiteSpace(signalId))
        {
            Debug.LogWarning("[SignalOnMinigameWin] Chưa cấu hình signalId.", this);
            return;
        }

        hasTriggered = true;

        // 1. Gửi tín hiệu qua MissionEventChannel
        if (eventChannel != null)
        {
            eventChannel.Raise(signalId);
        }

        // 2. Lưu trạng thái vào GameFlagStore
        var flagStore = TER.Flags.GameFlagStore.FindActiveStore();
        flagStore?.Set(signalId);

        // 3. Gửi trực tiếp tới MissionManager
        var missionManager = FindFirstObjectByType<MissionManager>();
        missionManager?.ReceiveSignal(signalId);

        // 4. Phát âm thanh chiến thắng nếu có
        if (winAudio != null)
        {
            AudioSource.PlayClipAtPoint(winAudio, transform.position);
        }

        // 5. Hiển thị thông báo gợi ý
        if (!string.IsNullOrEmpty(winFeedbackMessage))
        {
            StoryFeedback.Notify(null, winFeedbackMessage);
        }

        // 6. Kích hoạt UnityEvent mở rộng
        onMinigameWon?.Invoke();

        Debug.Log($"<color=green><b>[SignalOnMinigameWin]</b> ĐÃ CHIẾN THẮNG MINIGAME! Đã phát signal '{signalId}'.</color>");
    }

    /// <summary>
    /// Alias dễ nhớ để gọi từ UnityEvent của các minigame khác
    /// </summary>
    public void OnMinigameWon() => ReportWin();
    public void WinGame() => ReportWin();
}

