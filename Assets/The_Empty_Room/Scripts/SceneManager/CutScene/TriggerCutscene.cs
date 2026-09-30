using UnityEngine;
using UnityEngine.Playables;

public class TriggerCutscene : MonoBehaviour
{
    [Header("Cấu hình Timeline")]
    public PlayableDirector timeline2; // Kéo Timeline 2 vào đây

    [Header("Cấu hình Người chơi")]
    public string playerTag = "Player"; // Tag của nhân vật Kane
    public GameObject playerController; // Kéo script/object di chuyển của Kane vào đây để khóa phím khi xem cutscene

    private bool hasTriggered = false; // Đảm bảo cutscene chỉ chạy 1 lần

    private void OnTriggerEnter(Collider other)
    {
        // Kiểm tra nếu là Player bước vào và cutscene chưa từng chạy
        if (other.CompareTag(playerTag) && !hasTriggered)
        {
            hasTriggered = true; // Đánh dấu đã kích hoạt

            // 1. Tắt di chuyển của người chơi (nếu cần)
            if (playerController != null)
            {
                playerController.SetActive(false); // Hoặc tắt script di chuyển
            }

            // 2. Chạy Timeline thứ 2
            if (timeline2 != null)
            {
                timeline2.Play();
            }
        }
    }
}