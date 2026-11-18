using System.Collections;
using TER.Interaction;
using TER.Items;
using TER.Story;
using UnityEngine;

namespace TER.Doors
{
    public class DoorInteractable : MonoBehaviour, IInteractable
    {
        [Header("Door Security & Requirements")]
        [SerializeField] private ItemDefinition requiredKey;
        [SerializeField] private string requiredFlag;
        [Tooltip("Flag / Signal will be set when this door successfully opens.")]
        [SerializeField] private string openedFlag;
        [SerializeField] private string lockedPrompt;
        [TextArea(1, 3)]
        [SerializeField] private string failMessage;
        [Tooltip("Flag required to open the door again after it slams shut. Set this from a later puzzle or terminal, not from this door. Leave empty to keep the original requirement.")]
        [SerializeField] private string requiredFlagAfterClose;
        [Tooltip("Prompt shown after the slam. Applied only when Required Flag After Close is set. Empty falls back to the generic locked prompt.")]
        [SerializeField] private string lockedPromptAfterClose;
        [TextArea(1, 3)]
        [SerializeField] private string failMessageAfterClose;
        [SerializeField] private bool locked = true;
        [SerializeField] private Collider blockingCollider;

        [Header("Door Animation Settings")]
        [SerializeField] private float openAngle = 90f;
        [SerializeField] private float openDuration = 0.8f;

        private bool isOpen;
        private Quaternion closedRotation;
        private Quaternion openRotation;

        public ItemDefinition RequiredKey
        {
            get => requiredKey;
            set => requiredKey = value;
        }

        public string RequiredFlag
        {
            get => requiredFlag;
            set => requiredFlag = value;
        }

        public string OpenedFlag
        {
            get => openedFlag;
            set => openedFlag = value;
        }

        public bool Locked
        {
            get => locked;
            set => locked = value;
        }

        public bool IsOpen => isOpen;

        public string Prompt
        {
            get
            {
                if (isOpen)
                    return string.Empty;

                if (locked)
                    return Gate.ResolveLockedPrompt("Nhấn E — Cửa đang khóa");

                return "Nhấn E — Mở cửa";
            }
        }

        private InteractionGate Gate => new InteractionGate
        {
            requiredItem = requiredKey,
            requiredFlag = requiredFlag,
            lockedPrompt = lockedPrompt,
            failMessage = failMessage
        };

        private void Awake()
        {
            int doorLayer = LayerMask.NameToLayer("Door");
            if (doorLayer != -1)
            {
                gameObject.layer = doorLayer;
                if (blockingCollider != null)
                    blockingCollider.gameObject.layer = doorLayer;
            }

            if (blockingCollider == null)
                blockingCollider = GetComponent<Collider>();

            // Cache initial rotations for smooth closing and opening transitions
            closedRotation = transform.rotation;
            openRotation = closedRotation * Quaternion.Euler(0f, 0f, openAngle);
        }

        public bool CanInteract(InteractionContext context)
        {
            return !isOpen;
        }

        public void Interact(InteractionContext context)
        {
            if (isOpen)
                return;

            InteractionGate gate = Gate;
            if (locked)
            {
                if (!gate.IsSatisfied(context))
                {
                    StoryFeedback.Notify(
                        context,
                        gate.ResolveFailMessage("Cửa đang khóa."));
                    return;
                }

                gate.ConsumeItemIfNeeded(context);
            }

            Open(context);
        }

        public void Unlock()
        {
            locked = false;
        }

        private void Open(InteractionContext context = null)
        {
            isOpen = true;
            locked = false;

            if (!string.IsNullOrEmpty(openedFlag))
            {
                var flags = context != null && context.Flags != null
                    ? context.Flags
                    : TER.Flags.GameFlagStore.FindActiveStore();
                flags?.Set(openedFlag);
            }

            if (blockingCollider != null)
                blockingCollider.enabled = false;

            StopAllCoroutines();
            StartCoroutine(RotateDoorRoutine(openRotation, false));
        }

        // =========================================================================
        // AUTOMATED ROOM EVENT METHODS (For Trigger Zones & Terminal Progression)
        // =========================================================================

        /// <summary>
        /// Automatically slams and locks the door behind the player when entering the room.
        /// </summary>
        public void AutoCloseAndLock()
        {
            if (!isOpen)
                return;

            isOpen = false;
            locked = true;
            ApplyAfterCloseRequirements();

            if (blockingCollider != null)
                blockingCollider.enabled = true;

            StopAllCoroutines();
            StartCoroutine(RotateDoorRoutine(closedRotation, true));
            Debug.Log($"<color=yellow>DOOR EVENT: {gameObject.name} was automatically closed and locked. Next flag: {requiredFlag}</color>");
        }

        private void ApplyAfterCloseRequirements()
        {
            if (string.IsNullOrEmpty(requiredFlagAfterClose))
                return;

            requiredFlag = requiredFlagAfterClose;
            requiredKey = null;
            lockedPrompt = lockedPromptAfterClose;
            failMessage = failMessageAfterClose;
        }

        /// <summary>
        /// Unlocks and opens the door automatically when the terminal hacking puzzle is cleared.
        /// </summary>
        public void AutoUnlockAndOpen()
        {
            isOpen = true;
            locked = false;

            if (blockingCollider != null)
                blockingCollider.enabled = false;

            StopAllCoroutines();
            StartCoroutine(RotateDoorRoutine(openRotation, false));
            Debug.Log($"<color=green>DOOR EVENT: {gameObject.name} was unlocked and opened upon completion.</color>");
        }
        // =========================================================================

        /// <summary>
        /// Smoothly rotates the door to a target rotation using a flexible coroutine.
        /// </summary>
        private IEnumerator RotateDoorRoutine(Quaternion targetRotation, bool isClosing)
        {
            Quaternion startRotation = transform.rotation;
            float duration = Mathf.Max(0.01f, openDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                transform.rotation = Quaternion.Slerp(startRotation, targetRotation, t);
                yield return null;
            }

            transform.rotation = targetRotation;
        }
    }
}