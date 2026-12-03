using TER.Interaction;
using TER.Player.Core;
using System.Collections.Generic;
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

        [Header("Conversation Progression")]
        [SerializeField] private MissionManager missionManager;
        [SerializeField] private List<NPCConversationDefinition> conversations =
            new List<NPCConversationDefinition>();
        [SerializeField] private NPCConversationDefinition overrideConversation;
        private NPCDialogueNode currentNode;
        private NPCConversationDefinition activeConversation;
        private readonly HashSet<string> completedConversationIds = new HashSet<string>();
        private readonly HashSet<string> firedTriggerKeys = new HashSet<string>();
        private readonly HashSet<string> raisedCompletionSignalKeys =
            new HashSet<string>();
        private readonly List<string> pendingTriggerIds = new List<string>();
        private readonly HashSet<string> pendingTriggerIdSet = new HashSet<string>();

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

        [Header("Interaction State")]
        [SerializeField] private bool canInteract = true;

        [Header("State Events")]
        [SerializeField] private UnityEvent onHappy = new UnityEvent();
        [SerializeField] private UnityEvent onSad = new UnityEvent();
        [SerializeField] private UnityEvent onAngry = new UnityEvent();
        [SerializeField]
        private UnityEvent onConversationEnded =
            new UnityEvent();

        public UnityEvent OnConversationEnded => onConversationEnded;
        public bool CanInteractFlag
        {
            get => canInteract && isActiveAndEnabled;
            set => canInteract = value;
        }

        private Transform player;
        private Camera conversationCamera;

        private Quaternion savedCameraRotation;
        private CursorLockMode savedCursorLock;
        private bool savedCursorVisible;
        private bool movementWasEnabled;
        private bool interacting;
        private bool ownsLock;
        private bool dialogueOpened;

        private void Awake()
        {
            if (movement == null)
                movement = GetComponent<NPCMovement>();
            if (stateAnimation == null)
                stateAnimation = GetComponentInChildren<NPCStateAnimation>();
            if (missionManager == null)
                missionManager = FindFirstObjectByType<MissionManager>();
        }

        private void Start()
        {
            if (missionManager == null)
                missionManager = FindFirstObjectByType<MissionManager>();
        }

        public string Prompt => canInteract && isActiveAndEnabled
            ? $"Nhấn E — Nói chuyện với {speakerName}"
            : string.Empty;

        public bool CanInteract(InteractionContext context)
        {
            if (!canInteract || !isActiveAndEnabled)
                return false;

            NPCDialogueNode nodeToOpen = GetNodeForNextInteraction();
            return !interacting &&
                // Dang bi enemy keo thi khong mo hoi thoai (mo se tat NPCMovement va vo tinh giai cuu NPC).
                (movement == null || (!movement.IsBeingDragged && !movement.IsRecovering)) &&
                nodeToOpen != null && nodeToOpen.IsConfigured &&
                !PlayerInteractionLock.IsBusy &&
                context != null &&
                context.Player != null &&
                dialogueUI != null &&
                dialogueUI.isActiveAndEnabled &&
                dialogueUI.IsConfigured &&
                !dialogueUI.IsOpen;
        }

        /// <summary>
        /// Khóa vĩnh viễn không cho người chơi tương tác với NPC này nữa
        /// </summary>
        public void DisableInteractionPermanently()
        {
            canInteract = false;
            enabled = false;

            var colliders = GetComponentsInChildren<Collider>();
            foreach (var col in colliders)
            {
                if (col.isTrigger)
                {
                    col.enabled = false;
                }
            }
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

            activeConversation = GetConversationForNextInteraction();
            pendingTriggerIds.Clear();
            pendingTriggerIdSet.Clear();
            currentNode = activeConversation == null
                ? null
                : HasConversationProgressed(activeConversation)
                    ? activeConversation.RevisitNode
                    : activeConversation.OpeningNode;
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

            NPCConversationTrigger trigger = activeConversation != null
                ? activeConversation.FindTrigger(choice.Option)
                : null;

            if (choice.Action == NPCDialogueChoiceAction.EndConversation)
            {
                if (trigger != null)
                    QueueTrigger(trigger);
                EndInteraction();
                return;
            }

            NPCDialogueNode nextNode = choice.NextNode;

            if (nextNode == null)
                return;

            if (!dialogueUI.ShowNode(nextNode))
            {
                Debug.LogWarning("Cannot display the next dialogue node; keeping the conversation open.", this);
                return;
            }
            if (trigger != null)
                QueueTrigger(trigger);

            currentNode = nextNode;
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
            bool wasDialogueOpened = dialogueOpened;
            NPCConversationDefinition conversationToFinish = activeConversation;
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

            RaisePendingTriggerSignals(conversationToFinish);
            if (wasDialogueOpened)
            {
                RaiseCompletionSignal(conversationToFinish);
                if (conversationToFinish != null && conversationToFinish.UseCompletionSignal)
                {
                    MarkConversationCompleted(conversationToFinish);
                }
            }
            onConversationEnded.Invoke();
            activeConversation = null;

            player = null;
            conversationCamera = null;
        }

        private void OnDisable()
        {
            EndInteraction();
        }

        private NPCDialogueNode GetNodeForNextInteraction()
        {
            NPCConversationDefinition conversation =
                GetConversationForNextInteraction();
            if (conversation == null)
                return null;

            return HasConversationProgressed(conversation)
                ? conversation.RevisitNode
                : conversation.OpeningNode;
        }

        public IReadOnlyList<NPCConversationDefinition> Conversations => conversations;

        public NPCConversationDefinition OverrideConversation
        {
            get => overrideConversation;
            set => overrideConversation = value;
        }

        public void SetOverrideConversation(NPCConversationDefinition conversation)
        {
            overrideConversation = conversation;
        }

        public void ClearOverrideConversation()
        {
            overrideConversation = null;
        }

        /// <summary>
        /// Clears fired trigger history for a repeatable conversation so its triggers can fire again.
        /// </summary>
        public void ResetConversationTriggers(NPCConversationDefinition conversation)
        {
            if (conversation == null || conversation.Triggers == null)
                return;

            foreach (NPCConversationTrigger trigger in conversation.Triggers)
            {
                if (trigger != null)
                    firedTriggerKeys.Remove(GetTriggerKey(conversation, trigger));
            }
        }

        private NPCConversationDefinition GetConversationForNextInteraction()
        {
            if (overrideConversation != null)
                return overrideConversation;

            if (conversations == null || conversations.Count == 0)
                return null;

            NPCConversationDefinition lastCompleted = null;
            for (int i = 0; i < conversations.Count; i++)
            {
                NPCConversationDefinition conversation = conversations[i];
                if (conversation == null || !conversation.IsConfigured)
                {
                    Debug.LogWarning(
                        $"Conversation Element {i} is missing or not configured. " +
                        "NPC conversation order stops here.", this);
                    return null;
                }

                if (IsConversationCompleted(conversation))
                {
                    lastCompleted = conversation;
                    continue;
                }
                if (IsMissionCompleted(conversation))
                {
                    MarkConversationCompleted(conversation);
                    lastCompleted = conversation;
                    continue;
                }

                return conversation;
            }

            return lastCompleted;
        }

        private bool HasConversationProgressed(
            NPCConversationDefinition conversation)
        {
            if (conversation == null)
                return false;

            if (conversation.Triggers == null)
                return false;

            foreach (NPCConversationTrigger trigger in conversation.Triggers)
                if (HasTriggerFired(conversation, trigger))
                    return true;

            return false;
        }

        private bool IsMissionCompleted(
            NPCConversationDefinition conversation)
        {
            if (missionManager == null)
                missionManager = FindFirstObjectByType<MissionManager>();

            MissionProgress progress = missionManager != null
                ? missionManager.GetProgress(conversation.MissionId)
                : null;
            return progress != null &&
                progress.State == MissionState.Completed;
        }

        private bool IsConversationCompleted(
            NPCConversationDefinition conversation)
        {
            return conversation != null &&
                completedConversationIds.Contains(conversation.ConversationId);
        }

        private void MarkConversationCompleted(
            NPCConversationDefinition conversation)
        {
            if (conversation == null ||
                string.IsNullOrWhiteSpace(conversation.ConversationId))
                return;

            completedConversationIds.Add(conversation.ConversationId);
        }

        private bool HasTriggerFired(
            NPCConversationDefinition conversation,
            NPCConversationTrigger trigger)
        {
            return conversation != null && trigger != null &&
                firedTriggerKeys.Contains(GetTriggerKey(conversation, trigger));
        }

        private void MarkTriggerFired(
            NPCConversationDefinition conversation,
            NPCConversationTrigger trigger)
        {
            if (conversation == null || trigger == null)
                return;

            string triggerKey = GetTriggerKey(conversation, trigger);
            firedTriggerKeys.Add(triggerKey);
        }

        private void QueueTrigger(NPCConversationTrigger trigger)
        {
            if (trigger == null || string.IsNullOrWhiteSpace(trigger.TriggerId) ||
                activeConversation == null || HasTriggerFired(activeConversation, trigger))
                return;

            if (pendingTriggerIdSet.Add(trigger.TriggerId))
                pendingTriggerIds.Add(trigger.TriggerId);
        }

        private void RaisePendingTriggerSignals(
            NPCConversationDefinition conversation)
        {
            if (conversation == null || pendingTriggerIds.Count == 0)
                return;

            foreach (string triggerId in pendingTriggerIds)
            {
                NPCConversationTrigger trigger =
                    conversation.FindTriggerById(triggerId);
                if (trigger == null || HasTriggerFired(conversation, trigger))
                    continue;

                conversation.RaiseTriggerSignal(trigger);
                MarkTriggerFired(conversation, trigger);
            }

            pendingTriggerIds.Clear();
            pendingTriggerIdSet.Clear();
        }

        private void RaiseCompletionSignal(
            NPCConversationDefinition conversation)
        {
            if (conversation == null || !conversation.UseCompletionSignal)
                return;

            string key = GetCompletionSignalKey(conversation);
            if (raisedCompletionSignalKeys.Contains(key))
                return;

            conversation.RaiseCompletionSignal();
            raisedCompletionSignalKeys.Add(key);
        }

        private string GetTriggerKey(
            NPCConversationDefinition conversation,
            NPCConversationTrigger trigger) =>
            $"{conversation.ConversationId}.Trigger.{trigger.TriggerId}";

        private string GetCompletionSignalKey(
            NPCConversationDefinition conversation) =>
            $"{conversation.ConversationId}.CompletionSignal";
    }
}
