using TER.Interaction;
using UnityEngine;

namespace TER.Doors
{
    /// <summary>
    /// One-shot volume inside a room. When the player enters after the door is open,
    /// the door slams shut and switches to its after-close flag.
    /// Place this past the doorway. Do not put it on the door's blocking collider.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class DoorAutoCloseZone : MonoBehaviour
    {
        [SerializeField] private DoorInteractable door;

        private bool hasClosed;

        private void Reset()
        {
            Collider zone = GetComponent<Collider>();
            if (zone != null)
                zone.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            TryClose(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryClose(other);
        }

        private void TryClose(Collider other)
        {
            if (hasClosed || door == null || !door.IsOpen || other == null)
                return;

            if (other.GetComponentInParent<PlayerInteractor>() == null)
                return;

            hasClosed = true;
            door.AutoCloseAndLock();
        }
    }
}
