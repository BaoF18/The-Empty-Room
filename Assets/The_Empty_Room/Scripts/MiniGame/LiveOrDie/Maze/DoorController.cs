using UnityEngine;

public class DoorController : MonoBehaviour
{
    [Header("Door References & Info")]
    public RoomNode currentRoom;         // Phòng hiện tại chứa cánh cửa này
    public int targetRoomId;             // ID phòng nối tiếp phía bên kia cửa
    public bool isDoorExit = false;      // Cửa này có dẫn ra ngoài Exit không?
    public bool isLocked = false;        // Cửa đã bị khóa theo quy tắc Josephus chưa?

    [Header("Interaction Settings")]
    public float openRotationAngle = 90f;
    private bool isOpen = false;

    public void InteractWithDoor(GameLiveOrDieManager gameManager, AudioLiveOrDieManager audioManager)
    {
        if (isLocked)
        {
            Debug.Log("Cánh cửa này đã bị khóa!");
            return;
        }

        if (isDoorExit)
        {
            CheckExitDoorResult(gameManager, audioManager);
        }
        else
        {
            OpenDoorTransition(gameManager, audioManager);
        }
    }

    void CheckExitDoorResult(GameLiveOrDieManager gameManager, AudioLiveOrDieManager audioManager)
    {
        bool isCorrectExit = Random.value > 0.5f;

        if (isCorrectExit)
        {
            Debug.Log("Thông báo: Người chơi chiến thắng!");
            if (gameManager.audioVictory != null)
            {
                AudioSource.PlayClipAtPoint(gameManager.audioVictory, transform.position);
            }
        }
        else
        {
            Debug.Log("Thông báo: Mở sai cửa Exit! Số lượng quái trong phòng tăng lên.");
        }
    }

    void OpenDoorTransition(GameLiveOrDieManager gameManager, AudioLiveOrDieManager audioManager)
    {
        if (!isOpen)
        {
            isOpen = true;
            transform.Rotate(0, openRotationAngle, 0);
            Debug.Log("Đã mở cửa. Người chơi tiến vào hành lang để sang phòng kế tiếp.");

            if (audioManager != null && gameManager.audioRemainingDoorsBase != null)
            {
                // audioManager.PlayCompoundAudio(...);
            }

            // Tìm phòng đích dựa theo targetRoomId trong danh sách quản lý của GameManager
            if (gameManager != null)
            {
                RoomNode targetRoom = gameManager.allRoomsInMaze.Find(r => r.roomId == targetRoomId);
                if (targetRoom != null)
                {
                    gameManager.OnPlayerEnterNewRoom(targetRoom);
                }
            }
        }
    }
}