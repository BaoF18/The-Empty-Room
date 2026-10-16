using TER.Interaction;
using TER.Player.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

namespace TER.TDKHOA.NPC
{
    public class NPCInteraction : MonoBehaviour, IInteractable
    {
        [Header("References")]
        [SerializeField] private NPCMovement movement;
        [SerializeField] private NPCDialogueUI dialogueUI;
        [SerializeField] private Transform faceTarget;
        [FormerlySerializedAs("emotionAnimation")]
        [SerializeField] private NPCStateAnimation stateAnimation;

        [Header("Dialogue")]
        [SerializeField] private string speakerName = "Urania";

        [SerializeField] private NPCDialogueNode startingNode;
        private NPCDialogueNode currentNode;

        /* Previous inline dialogue text.
        [TextArea(2, 5)]
        [SerializeField]
        private string openingLine =
            "Chào bạn. Bạn muốn chia sẻ điều gì với tôi?";

        [TextArea(2, 5)]
        [SerializeField]
        private string happyLine =
            "Nghe vậy tôi vui lắm!";

        [TextArea(2, 5)]
        [SerializeField]
        private string sadLine =
            "Tôi hiểu… bạn không phải đối mặt với chuyện đó một mình.";

        [TextArea(2, 5)]
        [SerializeField]
        private string angryLine =
            "Tôi đang rất giận. Hãy cho tôi một chút thời gian.";

        */

        [Header("State Events")]
        [SerializeField] private UnityEvent onHappy = new UnityEvent();
        [SerializeField] private UnityEvent onSad = new UnityEvent();
        [SerializeField] private UnityEvent onAngry = new UnityEvent();
        [SerializeField]
        private UnityEvent onConversationEnded =
            new UnityEvent();

        private Transform player;
        private Camera conversationCamera;

        private Quaternion savedCameraRotation;
        private CursorLockMode savedCursorLock;
        private bool savedCursorVisible;
        private bool movementWasEnabled;
        private bool interacting;
        private bool ownsLock;
        private bool dialogueOpened;

        public string Prompt => $"Nhấn E — Nói chuyện với {speakerName}";

        private void Awake()
        {
            if (movement == null)
                movement = GetComponent<NPCMovement>();
            if (stateAnimation == null)
                stateAnimation = GetComponentInChildren<NPCStateAnimation>();
        }

        public bool CanInteract(InteractionContext context)
        {
            return isActiveAndEnabled &&
                !interacting &&
                startingNode != null && startingNode.IsConfigured &&
                !PlayerInteractionLock.IsBusy &&
                context != null &&
                context.Player != null &&
                dialogueUI != null &&
                dialogueUI.isActiveAndEnabled &&
                dialogueUI.IsConfigured &&
                !dialogueUI.IsOpen;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context))
                return;

            Camera camera = FindPlayerCamera(context.Player);
            if (camera == null)
            {
                Debug.LogWarning("Không tìm thấy camera của người chơi.", this);
                return;
            }

            player = context.Player.transform;
            conversationCamera = camera;

            savedCameraRotation = camera.transform.localRotation;
            savedCursorLock = Cursor.lockState;
            savedCursorVisible = Cursor.visible;

            interacting = true;
            ownsLock = true;
            PlayerInteractionLock.SetBusy(true);

            // Hủy lệnh di chuyển cũ và ngăn cube phát lệnh trong hội thoại.
            if (movement != null)
            {
                movementWasEnabled = movement.enabled;
                movement.StopMoving();
                movement.enabled = false;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            dialogueUI.ChoiceSelected += HandleChoice;
            dialogueUI.ExitRequested += EndInteraction;
            dialogueUI.Closed += EndInteraction;

            FacePlayer();

            currentNode = startingNode;
            dialogueOpened = dialogueUI.Open(speakerName, currentNode);
            if (!dialogueOpened)
                EndInteraction();
            else
                PlayNodeState(currentNode.State);
        }

        private static Camera FindPlayerCamera(GameObject playerObject)
        {
            foreach (Camera camera in
                playerObject.GetComponentsInChildren<Camera>())
            {
                if (camera.isActiveAndEnabled)
                    return camera;
            }

            return Camera.main;
        }

        private void LateUpdate()
        {
            if (!interacting)
                return;

            if (player == null || !player.gameObject.activeInHierarchy ||
                conversationCamera == null ||
                !conversationCamera.isActiveAndEnabled ||
                dialogueUI == null || !dialogueUI.isActiveAndEnabled)
            {
                EndInteraction();
                return;
            }

            FacePlayer();

            Vector3 target = faceTarget != null
                ? faceTarget.position
                : transform.position + Vector3.up * 1.6f;

            Vector3 direction =
                target - conversationCamera.transform.position;

            if (direction.sqrMagnitude > 0.001f)
            {
                conversationCamera.transform.rotation =
                    Quaternion.LookRotation(direction, Vector3.up);
            }
        }

        private void FacePlayer()
        {
            if (player == null)
                return;

            Vector3 direction = player.position - transform.position;
            direction.y = 0f;

            if (direction.sqrMagnitude > 0.001f)
                transform.rotation =
                    Quaternion.LookRotation(direction, Vector3.up);
        }

        private void HandleChoice(NPCDialogueChoice choice)
        {
            if (!interacting || currentNode == null || choice == null || !choice.IsAvailable)
                return;

            bool belongsToCurrentNode = false;
            if (currentNode.Choices != null)
                foreach (var candidate in currentNode.Choices)
                    if (ReferenceEquals(candidate, choice))
                        belongsToCurrentNode = true;
            if (!belongsToCurrentNode)
                return;

            if (choice.Action == NPCDialogueChoiceAction.FollowPlayer && movement != null && player != null)
                movement.FollowPlayer(player);
            else if (choice.Action == NPCDialogueChoiceAction.StayInPlace && movement != null)
                movement.StopMoving();

            if (choice.NextNode == null)
                return;

            if (!dialogueUI.ShowNode(choice.NextNode))
            {
                Debug.LogWarning("Cannot display the next dialogue node; keeping the conversation open.", this);
                return;
            }
            currentNode = choice.NextNode;
            PlayNodeState(currentNode.State);
        }

        private void PlayNodeState(NPCDialogueState state)
        {
            switch (state)
            {
                case NPCDialogueState.None:
                    if (stateAnimation != null)
                        stateAnimation.ReturnToIdle();
                    break;
                case NPCDialogueState.Talking:
                    if (stateAnimation != null)
                        stateAnimation.PlayTalking();
                    break;
                case NPCDialogueState.Arguing:
                    if (stateAnimation != null)
                        stateAnimation.PlayArguing();
                    break;
                case NPCDialogueState.Happy: onHappy.Invoke(); break;
                case NPCDialogueState.Sad: onSad.Invoke(); break;
                case NPCDialogueState.Angry: onAngry.Invoke(); break;
            }
        }

        /* Previous fixed-emotion selection handler.
        private void HandleEmotion(int index)
        {
            if (!interacting)
                return;

            switch (index)
            {
                case 0:
                    dialogueUI.ShowLine(happyLine);
                    onHappy.Invoke();
                    break;

                case 1:
                    dialogueUI.ShowLine(sadLine);
                    onSad.Invoke();
                    break;

                case 2:
                    dialogueUI.ShowLine(angryLine);
                    onAngry.Invoke();
                    break;
            }
        }

        */

        public void EndInteraction()
        {
            if (!interacting)
                return;

            interacting = false;
            NPCDialogueNode nodeAtExit = currentNode;
            bool shouldRaiseNodeSignal = dialogueOpened;
            currentNode = null;
            dialogueOpened = false;

            if (dialogueUI != null)
            {
                dialogueUI.ChoiceSelected -= HandleChoice;
                dialogueUI.ExitRequested -= EndInteraction;
                dialogueUI.Closed -= EndInteraction;
                dialogueUI.Close();
            }

            if (conversationCamera != null)
            {
                conversationCamera.transform.localRotation =
                    savedCameraRotation;
            }

            Cursor.lockState = savedCursorLock;
            Cursor.visible = savedCursorVisible;

            if (ownsLock)
            {
                PlayerInteractionLock.SetBusy(false);
                ownsLock = false;
            }

            if (movement != null)
                movement.enabled = movementWasEnabled;

            onConversationEnded.Invoke();
            if (shouldRaiseNodeSignal)
                nodeAtExit?.RaiseExitSignal();

            player = null;
            conversationCamera = null;
        }

        private void OnDisable()
        {
            EndInteraction();
        }
    }
}
