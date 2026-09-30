using TER.Player.Animation;
using TER.Player.Core;
using TER.Player.Input;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement; // Bắt buộc phải có để chuyển Scene

public class TriggerCutscene : MonoBehaviour
{
    [Header("Cấu hình Timeline")]
    public PlayableDirector timeline; // Kéo Timeline vào đây
    public GameObject timelineObject;

    [Header("Cấu hình Chuyển Scene")]
    public string nextSceneName; // Nhập tên Scene cần chuyển sang trong Inspector

    [Header("Cấu hình Người chơi")]
    public string playerTag = "Player"; // Tag của nhân vật Kane
    public GameObject playerController; // Kéo GameObject Player (Kane) vào đây

    private bool hasTriggered = false; // Đảm bảo cutscene chỉ chạy 1 lần

    private void OnTriggerEnter(Collider other)
    {
        // Kiểm tra nếu là Player bước vào và cutscene chưa từng chạy
        if (other.CompareTag(playerTag) && !hasTriggered)
        {
            hasTriggered = true; // Đánh dấu đã kích hoạt

            if (timelineObject != null)
            {
                timelineObject.SetActive(true);
            }

            // 1. TẮT INPUT, DI CHUYỂN VÀ ANIMATION CỦA NGƯỜI CHƠI
            if (playerController != null)
            {
                // Tắt Input Reader
                PlayerInputReader inputReader = playerController.GetComponent<PlayerInputReader>();
                if (inputReader != null)
                {
                    inputReader.enabled = false;
                }

                // Tắt Movement Controller
                PlayerMovementController movementController = playerController.GetComponent<PlayerMovementController>();
                if (movementController != null)
                {
                    movementController.enabled = false;
                }

                // Khóa và reset Animation Controller
                PlayerAnimationController animController = playerController.GetComponent<PlayerAnimationController>();
                if (animController != null)
                {
                    Animator animator = playerController.GetComponent<Animator>();
                    if (animator != null)
                    {
                        animator.SetFloat("Speed", 0f);
                    }

                    animController.enabled = false;
                }
            }

            // 2. CHẠY TIMELINE
            if (timeline != null)
            {
                timeline.stopped += OnCutsceneEnded;
                timeline.Play();
            }
        }
    }

    // Hàm gọi khi Timeline kết thúc: Chuyển Scene trực tiếp
    private void OnCutsceneEnded(PlayableDirector director)
    {
        // Hủy đăng ký sự kiện để tránh trùng lặp
        if (timeline != null)
        {
            timeline.stopped -= OnCutsceneEnded;
        }

        // Chuyển sang Scene mới theo tên
        if (!string.IsNullOrEmpty(nextSceneName))
        {
            SceneManager.LoadScene(nextSceneName);

            // NẾU LÀ GAME MULTIPLAYER (PHOTON PUN), bạn có thể dùng dòng bên dưới thay cho SceneManager:
            // Photon.Pun.PhotonNetwork.LoadLevel(nextSceneName);
        }
        else
        {
            Debug.LogWarning("Chưa nhập tên nextSceneName trong Inspector!");
        }
    }
}