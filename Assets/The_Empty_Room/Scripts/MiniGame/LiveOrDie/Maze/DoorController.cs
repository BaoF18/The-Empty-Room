using System.Collections;
using UnityEngine;
using TER.Interaction;
using TER.Doors;

/// <summary>
/// Handles the logical progression of the Live or Die maze.
/// Independently manages physical closing animations to avoid modifying teammate's scripts.
/// </summary>
public class DoorController : MonoBehaviour, IInteractable
{
    [Header("Door References & Info")]
    public RoomNode currentRoom;

    [HideInInspector]
    public RoomNode targetRoom;

    public bool isDoorExit = false;
    public bool isLocked = false;
    private bool isLogicallyOpen = false;

    [Header("Physical Door Settings")]
    [Tooltip("Duration of the custom door closing animation.")]
    public float closeDuration = 0.8f;

    // Cached references for independent physical manipulation
    private Quaternion closedRotation;
    private Collider blockingCollider;
    private DoorInteractable physicalDoor;
    private GameLiveOrDieManager gameManager;

    private void Awake()
    {
        physicalDoor = GetComponent<DoorInteractable>();
        blockingCollider = GetComponent<Collider>();
        gameManager = Object.FindFirstObjectByType<GameLiveOrDieManager>();

        // Cache the initial rotation so we know exactly where to return when closing
        closedRotation = transform.rotation;
    }

    // =========================================================================
    // IINTERACTABLE IMPLEMENTATION (Input System Integration)
    // =========================================================================

    // Trỏ thẳng (Proxy) sang script vật lý để lấy dòng chữ "Nhấn E — Mở cửa"
    public string Prompt
    {
        get
        {
            return physicalDoor != null ? physicalDoor.Prompt : string.Empty;
        }
    }

    public bool CanInteract(InteractionContext context)
    {
        return !isLogicallyOpen && !isLocked;
    }

    public void Interact(InteractionContext context)
    {
        bool willOpen = !isLocked && !isLogicallyOpen && (physicalDoor == null || !physicalDoor.Locked);

        // 1. Chạy logic chuyển phòng, đóng sập cửa cũ, kích hoạt quái vật...
        ExecuteDoorLogicalTransition();

        // 2. Kích hoạt script của đồng đội để nó chạy animation xoay 90 độ
        if (physicalDoor != null)
        {
            physicalDoor.Interact(context);
        }

        // 3. Phát tiếng mở cửa 3D tại cánh cửa (quản lý tập trung qua GameLiveOrDieManager + AudioManager)
        if (willOpen && gameManager != null)
        {
            gameManager.PlayDoorOpenSound(transform.position);
        }
    }
    // =========================================================================


    /// <summary>
    /// Triggers the Josephus penalty protocol. Syncs the locked state 
    /// with the physical door script to update the UI prompt automatically.
    /// </summary>
    public void LockByJosephus()
    {
        isLocked = true;

        if (physicalDoor != null)
        {
            physicalDoor.Locked = true;
        }

        Debug.Log($"<color=yellow>LOCKED: {gameObject.name} was sealed by the Josephus protocol.</color>");
    }

    private void ExecuteDoorLogicalTransition()
    {
        if (isLocked || isLogicallyOpen) return;

        if (isDoorExit)
        {
            CheckExitDoorResult();
        }
        else
        {
            OpenDoorTransition();
        }
    }

    private void CheckExitDoorResult()
    {

        Debug.Log("<color=green>VICTORY: Correct exit door selected!</color>");
        TER.SaveSystem.SaveAccountScope.SetInt("LiveOrDieWin", 1);
        TER.SaveSystem.SaveAccountScope.SetInt("DTH_RemoveStartingKeys", 1);
        PlayerPrefs.Save();
        // TODO: Trigger Victory Sequence
        if (gameManager != null)
            {
                gameManager.PlayVictoryAudio();
            }

    }

    /// <summary>
    /// Handles the logical transition when a door is opened.
    /// Distinguishes between a player leaving their current room vs entering a new one.
    /// </summary>
    private void OpenDoorTransition()
    {
        isLogicallyOpen = true;

        if (gameManager == null) return;

        // CHECK: Is the player opening this door from the INSIDE (leaving) or OUTSIDE (entering)?
        if (gameManager.currentRoom == this.currentRoom)
        {
            // ACTION: Player is leaving the current room and entering the corridor.
            // Do NOT trigger the room transition or reset the 30s timer yet.
            Debug.Log($"<color=white>TRANSITION: Player opened door to leave {currentRoom.gameObject.name} into the corridor.</color>");
        }
        else
        {
            // ACTION: Player crossed the corridor and is opening the door to the NEXT room.
            // Officially trigger the room transition and apply survival rules.
            Debug.Log($"<color=green>TRANSITION: Player successfully entered new room: {currentRoom.gameObject.name}.</color>");
            gameManager.OnPlayerEnterNewRoom(this.currentRoom);
        }
    }


    /// <summary>
    /// Resets the logical state, locks the door to prevent backtracking, 
    /// and safely triggers an independent physical closing routine.
    /// </summary>
    public void CloseDoorLogic()
    {
        if (isLogicallyOpen)
        {
            isLogicallyOpen = false;
            isLocked = true; // Permanently seal the door behind the player

            if (gameManager != null)
            {
                gameManager.PlayDoorSlamSound(transform.position);
            }

            StartCoroutine(CloseRoutine());
            Debug.Log($"<color=white>DOOR: {gameObject.name} physically sealed and locked behind player.</color>");
        }
    }

    /// <summary>
    /// Smoothly rotates the door back to its initial cached state and re-enables navigation blockers.
    /// </summary>
    private IEnumerator CloseRoutine()
    {
        // Re-enable the physical collider to block NavMesh agents and the player
        if (blockingCollider != null)
        {
            blockingCollider.enabled = true;
        }

        Quaternion startRotation = transform.rotation;
        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, closeDuration);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            transform.rotation = Quaternion.Slerp(startRotation, closedRotation, t);
            yield return null;
        }

        // Snap to exact closed rotation to prevent floating point inaccuracies
        transform.rotation = closedRotation;
    }
}
