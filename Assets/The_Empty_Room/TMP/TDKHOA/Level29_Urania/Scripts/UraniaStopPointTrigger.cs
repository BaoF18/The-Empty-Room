using TER.Flags;
using TER.Story;
using TER.TDKHOA.NPC;
using UnityEngine;
using UnityEngine.AI;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Handles Urania's stop-point confrontation and the two final dialogue outcomes:
    /// 1. Safe opened (or door fallback) -> stops patrol, warps Urania to stopPoint, switches to choiceConversation.
    /// 2. Choice "Stay" -> resumes patrol, restores patrolConversation, resets choice triggers, allows re-triggering.
    /// 3. Choice "Continue" -> locks patrol and permanently disables Urania interaction so the exit door can open.
    /// </summary>
    public class UraniaStopPointTrigger : MonoBehaviour
    {
        [Header("Stop Point")]
        [SerializeField] private Transform stopPoint;

        [Header("Conversations")]
        [SerializeField] private NPCConversationDefinition choiceConversation;
        [SerializeField] private NPCConversationDefinition patrolConversation;

        [Header("Signals")]
        [SerializeField] private string requiredSignal = "signal.urania.safe_opened";
        [SerializeField] private bool triggerImmediatelyOnSignal = true;
        [SerializeField] private bool triggerOnce = true;
        [SerializeField] private string staySignal = "signal.urania.choice_stay";
        [SerializeField] private string continueSignal = "signal.urania.choice_continue";
        [SerializeField] private MissionEventChannel missionEventChannel;

        [Header("Animation")]
        [SerializeField] private string stopAnimationState = "Idle";

        [Header("Urania References (Auto-resolved if empty)")]
        [SerializeField] private UraniaRoomPatrol uraniaPatrol;
        [SerializeField] private NavMeshAgent uraniaAgent;
        [SerializeField] private NPCMovement uraniaMovement;
        [SerializeField] private NPCInteraction uraniaInteraction;

        private Animator uraniaAnimator;
        private bool hasTriggered;

        private void Awake()
        {
            ResolveReferences();

            if (missionEventChannel != null)
                missionEventChannel.OnSignalRaised += HandleSignalRaised;
        }

        private void OnDestroy()
        {
            if (missionEventChannel != null)
                missionEventChannel.OnSignalRaised -= HandleSignalRaised;
        }

        private void HandleSignalRaised(string signal)
        {
            if (string.IsNullOrEmpty(signal))
                return;

            if (signal == requiredSignal)
            {
                if (triggerImmediatelyOnSignal && !hasTriggered)
                    TeleportUraniaToStopPointInternal(emitSignalIfMissing: false);
            }
            else if (signal == staySignal)
            {
                HandleChoiceStay();
            }
            else if (signal == continueSignal)
            {
                HandleChoiceContinue();
            }
        }

        /// <summary>
        /// Stops Urania's patrol, warps her to the stop point, and switches to the choice conversation.
        /// </summary>
        [ContextMenu("Teleport Urania To Stop Point")]
        public void TeleportUraniaToStopPoint()
        {
            TeleportUraniaToStopPointInternal(emitSignalIfMissing: true);
        }

        private void TeleportUraniaToStopPointInternal(bool emitSignalIfMissing)
        {
            if (hasTriggered && triggerOnce)
                return;

            ResolveReferences();

            if (stopPoint == null)
            {
                Debug.LogWarning("[UraniaStopPointTrigger] Stop Point is not assigned.", this);
                return;
            }

            if (uraniaAgent == null)
            {
                Debug.LogWarning("[UraniaStopPointTrigger] Urania NavMeshAgent could not be found.", this);
                return;
            }

            hasTriggered = true;

            if (uraniaPatrol != null)
                uraniaPatrol.StopPatrol(true);

            if (uraniaMovement != null)
                uraniaMovement.StopMoving();

            if (uraniaAgent.isOnNavMesh)
            {
                uraniaAgent.isStopped = true;
                uraniaAgent.ResetPath();
            }

            Vector3 targetPos = stopPoint.position;
            if (NavMesh.SamplePosition(stopPoint.position, out NavMeshHit hit, 3.5f, NavMesh.AllAreas))
                targetPos = hit.position;

            uraniaAgent.Warp(targetPos);
            uraniaAgent.transform.rotation = stopPoint.rotation;

            if (!string.IsNullOrEmpty(stopAnimationState) && uraniaAnimator != null)
                uraniaAnimator.CrossFade(stopAnimationState, 0.2f);

            if (uraniaInteraction != null)
            {
                NPCConversationDefinition targetConv = ResolveConversation(choiceConversation, "urania_the_choice", "Choice");
                if (targetConv != null)
                    uraniaInteraction.SetOverrideConversation(targetConv);
                else
                    Debug.LogWarning("[UraniaStopPointTrigger] Choice Conversation is not assigned.", this);
            }

            // Ensure the safe-opened signal is recorded when triggered via door fallback before the flag is set.
            if (emitSignalIfMissing && !string.IsNullOrEmpty(requiredSignal))
            {
                GameFlagStore flags = UraniaSignalUtility.ResolveFlagStore();
                if (flags == null || !flags.Has(requiredSignal))
                    UraniaSignalUtility.Emit(requiredSignal, missionEventChannel);
            }
        }

        /// <summary>
        /// Handles the "Stay" choice: resumes patrol, restores patrol dialogue, and allows re-triggering.
        /// </summary>
        public void HandleChoiceStay()
        {
            ResolveReferences();

            if (uraniaPatrol != null)
            {
                uraniaPatrol.UnlockPatrol();
                uraniaPatrol.ResumePatrol();
            }

            if (uraniaInteraction != null)
            {
                NPCConversationDefinition choiceConv = ResolveConversation(choiceConversation, "urania_the_choice", "Choice");
                if (choiceConv != null)
                    uraniaInteraction.ResetConversationTriggers(choiceConv);

                NPCConversationDefinition patrolConv = ResolveConversation(patrolConversation, "urania_patrol_idle", "Patrol");
                if (patrolConv != null)
                    uraniaInteraction.SetOverrideConversation(patrolConv);
            }

            UraniaSignalUtility.ResolveFlagStore()?.Clear(staySignal);
            hasTriggered = false;

            StoryFeedback.Notify(null, "Bạn đã chọn ở lại cùng Urania. Cô ấy tiếp tục đi lại trong căn phòng.");
        }

        /// <summary>
        /// Handles the "Continue" choice: keeps Urania still and permanently disables further interaction.
        /// </summary>
        public void HandleChoiceContinue()
        {
            ResolveReferences();

            if (uraniaPatrol != null)
                uraniaPatrol.StopPatrol(true);

            if (uraniaInteraction != null)
            {
                uraniaInteraction.ClearOverrideConversation();
                uraniaInteraction.DisableInteractionPermanently();
            }

            StoryFeedback.Notify(null, "Cánh cửa thoát hiểm đã có thể mở bằng chìa khóa...");
        }

        private NPCConversationDefinition ResolveConversation(
            NPCConversationDefinition assigned,
            string expectedId,
            string fallbackNameToken)
        {
            if (assigned != null)
                return assigned;

            if (uraniaInteraction == null || uraniaInteraction.Conversations == null)
                return null;

            foreach (var conv in uraniaInteraction.Conversations)
            {
                if (conv == null) continue;
                if (conv.ConversationId == expectedId ||
                    conv.name.IndexOf(fallbackNameToken, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return conv;
                }
            }

            return null;
        }

        private void ResolveReferences()
        {
            if (stopPoint == null)
                stopPoint = transform;

            if (uraniaPatrol == null)
            {
                uraniaPatrol = transform.root.GetComponentInChildren<UraniaRoomPatrol>(true)
                    ?? FindFirstObjectByType<UraniaRoomPatrol>();
            }

            if (uraniaPatrol != null)
            {
                if (uraniaAgent == null)
                    uraniaAgent = uraniaPatrol.GetComponent<NavMeshAgent>() ?? uraniaPatrol.GetComponentInChildren<NavMeshAgent>();
                if (uraniaMovement == null)
                    uraniaMovement = uraniaPatrol.GetComponent<NPCMovement>() ?? uraniaPatrol.GetComponentInChildren<NPCMovement>();
                if (uraniaInteraction == null)
                    uraniaInteraction = uraniaPatrol.GetComponent<NPCInteraction>() ?? uraniaPatrol.GetComponentInChildren<NPCInteraction>();
            }

            if (uraniaAnimator == null && uraniaAgent != null)
                uraniaAnimator = uraniaAgent.GetComponentInChildren<Animator>();

            if (missionEventChannel == null)
                missionEventChannel = Resources.Load<MissionEventChannel>("MissionEventChannel");
        }
    }
}
