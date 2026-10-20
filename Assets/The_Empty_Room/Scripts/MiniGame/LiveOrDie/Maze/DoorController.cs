using UnityEngine;

public class DoorController : MonoBehaviour
{
    [Header("Door References & Info")]
    public RoomNode currentRoom;

    // Directly caches the destination room instead of searching by ID
    [HideInInspector]
    public RoomNode targetRoom;

    public bool isDoorExit = false;
    public bool isLocked = false;

    [Header("Interaction Settings")]
    public float openRotationAngle = 90f;
    private bool isOpen = false;

    /// <summary>
    /// Handles player interaction logic (opening, locking, or exit checking).
    /// </summary>
    public void InteractWithDoor(GameLiveOrDieManager gameManager, AudioLiveOrDieManager audioManager)
    {
        if (isLocked)
        {
            Debug.Log("LOCKED: This door was sealed by the Josephus protocol.");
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

    private void CheckExitDoorResult(GameLiveOrDieManager gameManager, AudioLiveOrDieManager audioManager)
    {
        bool isCorrectExit = Random.value > 0.5f;

        if (isCorrectExit)
        {
            Debug.Log("VICTORY: Correct exit door selected.");
            if (gameManager != null && gameManager.audioVictory != null)
            {
                AudioSource.PlayClipAtPoint(gameManager.audioVictory, transform.position);
            }
        }
        else
        {
            Debug.Log("PENALTY: Wrong exit door! Monster spawn count increased.");
            // Insert monster penalty logic here
        }
    }

    private void OpenDoorTransition(GameLiveOrDieManager gameManager, AudioLiveOrDieManager audioManager)
    {
        if (!isOpen)
        {
            isOpen = true;
            transform.Rotate(0, openRotationAngle, 0);
            Debug.Log("TRANSITION: Player enters the corridor to the next room.");

            if (audioManager != null && gameManager != null && gameManager.audioRemainingDoorsBase != null)
            {
                // audioManager.PlayCompoundAudio(...);
            }

            // Move the player logically to the cached target room
            if (gameManager != null && targetRoom != null)
            {
                gameManager.OnPlayerEnterNewRoom(targetRoom);
            }
        }
    }
}
