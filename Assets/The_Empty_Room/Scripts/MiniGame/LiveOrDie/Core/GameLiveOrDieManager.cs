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
    public RoomNode currentRoom; // Phòng hiện tại của người chơi
    private float playerStayTimer = 0f;
    private bool hasWarned10Sec = false;

    [Header("Josephus Exit Door Settings")]
    public List<DoorController> allExitDoors = new List<DoorController>();

    [Header("Danh sách toàn bộ phòng trong Mê Cung")]
    public List<RoomNode> allRoomsInMaze = new List<RoomNode>();

    private void Start()
    {
        // 1. Quét tất cả phòng trong Scene nếu chưa gán
        if (allRoomsInMaze == null || allRoomsInMaze.Count == 0)
        {
            allRoomsInMaze = new List<RoomNode>(FindObjectsByType<RoomNode>(FindObjectsSortMode.None));
        }

        // 2. Phân giải liên kết mạng lưới phòng
        foreach (var room in allRoomsInMaze)
        {
            if (room != null)
            {
                room.ResolveNeighbors(allRoomsInMaze);
            }
        }

        // 3. Tự động xác định phòng bắt đầu (Lấy phòng đầu tiên trong danh sách nếu chưa gán thủ công)
        if (currentRoom == null && allRoomsInMaze.Count > 0)
        {
            currentRoom = allRoomsInMaze[0];
        }

        // 4. Kích hoạt hiển thị BFS ngay khi game bắt đầu để kiểm tra trực quan ngay lập tức
        if (currentRoom != null)
        {
            UpdateBFSScreens();
        }

        Debug.Log($"<color=cyan>Live Or Die: Khởi tạo thành công {allRoomsInMaze.Count} phòng. Phòng xuất phát: Room {currentRoom?.roomId}</color>");
    }

    private void Update()
    {
        HandlePlayerIdleTimer();
    }

    void HandlePlayerIdleTimer()
    {
        playerStayTimer += Time.deltaTime;
        if (playerStayTimer >= 20f && playerStayTimer < 30f && !hasWarned10Sec)
        {
            hasWarned10Sec = true;
            if (audioSystem != null && audioTenSecondsLeft != null)
            {
                AudioSource.PlayClipAtPoint(audioTenSecondsLeft, transform.position);
            }
        }
    }

    public void ApplyJosephusLockRule(int stepK)
    {
        if (allExitDoors == null || allExitDoors.Count <= 1) return;

        List<DoorController> tempExitList = new List<DoorController>(allExitDoors);
        int currentIndex = 0;

        while (tempExitList.Count > 1)
        {
            currentIndex = (currentIndex + stepK - 1) % tempExitList.Count;
            DoorController lockedDoor = tempExitList[currentIndex];
            if (lockedDoor != null)
            {
                lockedDoor.isLocked = true;
            }
            tempExitList.RemoveAt(currentIndex);
        }
    }

    public void OnPlayerEnterNewRoom(RoomNode newRoom)
    {
        currentRoom = newRoom;
        playerStayTimer = 0f;
        hasWarned10Sec = false;

        UpdateBFSScreens();
    }

    void UpdateBFSScreens()
    {
        if (currentRoom == null || allRoomsInMaze == null || allRoomsInMaze.Count == 0) return;

        Dictionary<RoomNode, int> distances = PathfinderLiveOrDie.CalculateDistances(currentRoom, allRoomsInMaze);

        foreach (var conn in currentRoom.connections)
        {
            if (conn.localDoor != null && conn.localDoor.doorDistanceText != null)
            {
                // Nếu cửa này dẫn đến phòng có đánh dấu là Exit Room
                if (conn.neighborDoor != null && conn.neighborDoor.isExitRoom)
                {
                    conn.localDoor.doorDistanceText.text = "EXIT";
                    continue;
                }

                RoomNode targetRoom = null;
                if (conn.neighborDoor != null && conn.neighborDoor.roomInDoor != null)
                {
                    foreach (var room in allRoomsInMaze)
                    {
                        foreach (var c in room.connections)
                        {
                            if (c.localDoor != null && c.localDoor.roomInDoor == conn.neighborDoor.roomInDoor)
                            {
                                targetRoom = room;
                                break;
                            }
                        }
                        if (targetRoom != null) break;
                    }
                }

                if (targetRoom != null && distances.ContainsKey(targetRoom))
                {
                    int dist = distances[targetRoom];
                    conn.localDoor.doorDistanceText.text = (dist == -1) ? "X" : dist.ToString();
                }
                else
                {
                    if (conn.localDoor.isDoorExit)
                    {
                        conn.localDoor.doorDistanceText.text = "EXIT";
                    }
                    else
                    {
                        conn.localDoor.doorDistanceText.text = "-";
                    }
                }
            }
        }

        Debug.Log($"[BFS Update] Đã cập nhật màn hình cho Room {currentRoom.roomId}");
    }
}