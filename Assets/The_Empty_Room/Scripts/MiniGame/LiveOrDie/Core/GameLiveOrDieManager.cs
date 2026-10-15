using UnityEngine;
using System.Collections.Generic;

public class GameLiveOrDieManager : MonoBehaviour
{
    [Header("Luật chơi & Trigger")]
    public AudioClip audioRuleIntro;
    public GameObject triggerRuleObject;

    [Header("Hệ thống đèn")]
    public List<Light> lightsToTurnOn = new List<Light>();

    [Header("Âm thanh chiến thắng & Thời gian")]
    public AudioClip audioVictory;
    public AudioClip audioTenSecondsLeft;

    [Header("Âm thanh thông báo động (Audio Stitching)")]
    public AudioClip audioMonsterCountBase;
    public AudioClip[] numberAudios;
    public AudioClip audioRemainingDoorsBase;

    [Header("References")]
    public AudioLiveOrDieManager audioSystem;

    [Header("Trạng thái người chơi")]
    public RoomNode currentRoom;
    private float playerStayTimer = 0f;
    private bool hasWarned10Sec = false;

    [Header("Josephus Exit Door Settings")]
    public List<DoorController> allExitDoors = new List<DoorController>(); // Danh sách các cửa Exit ở lớp ngoài

    [Header("Danh sách toàn bộ phòng trong Mê Cung")]
    public List<RoomNode> allRoomsInMaze = new List<RoomNode>();

    private void Start()
    {
        // Tự động tìm tất cả các phòng RoomNode có trong Scene nếu danh sách đang trống
        if (allRoomsInMaze == null || allRoomsInMaze.Count == 0)
        {
            allRoomsInMaze = new List<RoomNode>(FindObjectsByType<RoomNode>(FindObjectsSortMode.None));
        }

        // Kích hoạt việc phân giải liên kết hai chiều cho từng phòng
        foreach (var room in allRoomsInMaze)
        {
            if (room != null)
            {
                room.ResolveNeighbors(allRoomsInMaze);
            }
        }

        Debug.Log($"<color=cyan>Live Or Die: Đã khởi tạo thành công {allRoomsInMaze.Count} phòng trong mê cung!</color>");
    }

    private void Update()
    {
        // Theo dõi thời gian người chơi đứng yên trong một phòng (Quy tắc 30 giây / 10 giây cảnh báo)
        HandlePlayerIdleTimer();
    }

    void HandlePlayerIdleTimer()
    {
        // Nếu người chơi đứng yên, đếm thời gian
        playerStayTimer += Time.deltaTime;

        // Cảnh báo khi còn 10 giây trước mốc 30 giây quái được phép vào phòng
        if (playerStayTimer >= 20f && playerStayTimer < 30f && !hasWarned10Sec)
        {
            hasWarned10Sec = true;
            if (audioSystem != null && audioTenSecondsLeft != null)
            {
                // Phát thông báo 10 giây
                AudioSource.PlayClipAtPoint(audioTenSecondsLeft, transform.position);
            }
            Debug.Log("Thông báo: Người chơi còn 10 giây!");
        }
    }

    // Hàm thực hiện quy tắc Josephus khóa cửa Exit
    public void ApplyJosephusLockRule(int stepK)
    {
        if (allExitDoors == null || allExitDoors.Count <= 1) return;

        List<DoorController> tempExitList = new List<DoorController>(allExitDoors);
        int currentIndex = 0;

        // Lặp cho đến khi chỉ còn đúng 1 cửa không bị khóa
        while (tempExitList.Count > 1)
        {
            // Tính toán vị trí theo bước nhảy Josephus
            currentIndex = (currentIndex + stepK - 1) % tempExitList.Count;

            // Khóa cửa tại vị trí bị loại
            DoorController lockedDoor = tempExitList[currentIndex];
            if (lockedDoor != null)
            {
                lockedDoor.isLocked = true;
                Debug.Log($"Cửa Exit {lockedDoor.name} đã bị khóa theo quy tắc Josephus!");
            }

            // Xóa khỏi danh sách xét tiếp
            tempExitList.RemoveAt(currentIndex);
        }

        // Cửa còn lại duy nhất trong tempExitList[0] là cửa chiến thắng thực sự
        if (tempExitList.Count == 1)
        {
            Debug.Log($"Cửa Exit duy nhất còn mở là: {tempExitList[0].name}");
        }
    }

    // Gọi hàm này khi người chơi chính thức bước sang phòng mới thành công
    public void OnPlayerEnterNewRoom(RoomNode newRoom)
    {
        currentRoom = newRoom;
        playerStayTimer = 0f; // Reset lại thời gian cho rule 30 giây
        hasWarned10Sec = false;

        // Cập nhật lại khoảng cách BFS tới tất cả các cửa Exit cho 6 màn hình trong phòng mới
        UpdateBFSScreens();
    }

    void UpdateBFSScreens()
    {
        // Tính toán BFS từ phòng hiện tại tới toàn bộ các phòng trong mê cung
        // Sau đó hiển thị giá trị lên mảng uiCanvasScreens của từng cửa trong phòng hiện tại
        Debug.Log("Đang cập nhật màn hình BFS cho phòng hiện tại...");
    }
}