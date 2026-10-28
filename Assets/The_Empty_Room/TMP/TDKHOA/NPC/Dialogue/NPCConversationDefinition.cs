using System;
using System.Collections.Generic;
using UnityEngine;

namespace TER.TDKHOA.NPC
{
    [Serializable]
    public sealed class NPCConversationTrigger
    {
        [SerializeField] private string triggerId;
        [SerializeField] private NPCDialogueOptionDefinition option;
        [Tooltip("Mission signal raised when the conversation ends, if this option was selected.")]
        [SerializeField] private string signalId;

        public string TriggerId => triggerId;
        public NPCDialogueOptionDefinition Option => option;
        public string SignalId => signalId;

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(triggerId) &&
            option != null && option.IsConfigured &&
            !string.IsNullOrWhiteSpace(signalId);
    }

    [CreateAssetMenu(
        fileName = "NPCConversation",
        menuName = "TER/NPC/Dialogue/Conversation Definition")]
    public sealed class NPCConversationDefinition : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string conversationId;
        [SerializeField] private string missionId;

        [Header("Dialogue")]
        [SerializeField] private NPCDialogueNode openingNode;
        [Tooltip("Used on later interactions after at least one trigger option has been selected and its signal sent.")]
        [SerializeField] private NPCDialogueNode revisitNode;
        [SerializeField] private MissionEventChannel missionEventChannel;
        [SerializeField] private List<NPCConversationTrigger> triggers =
            new List<NPCConversationTrigger>();

        [Header("Optional Conversation Completion Signal")]
        [Tooltip("Raise this signal once when this conversation is exited, without requiring a specific option.")]
        [SerializeField] private bool useCompletionSignal;
        [Tooltip("Exact signal ID expected by the mission rule or objective.")]
        [SerializeField] private string completionSignalId;

        public string ConversationId => conversationId;
        public string MissionId => missionId;
        public NPCDialogueNode OpeningNode => openingNode;
        public NPCDialogueNode RevisitNode => revisitNode;
        public IReadOnlyList<NPCConversationTrigger> Triggers => triggers;
        public bool UseCompletionSignal => useCompletionSignal;

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(conversationId) &&
            !string.IsNullOrWhiteSpace(missionId) &&
            openingNode != null && openingNode.IsConfigured &&
            (!RequiresRevisitNode() ||
                (revisitNode != null && revisitNode.IsConfigured)) &&
            (!useCompletionSignal ||
                !string.IsNullOrWhiteSpace(completionSignalId)) &&
            (!RequiresEventChannel() || missionEventChannel != null) &&
            AreTriggersConfigured();

        public NPCConversationTrigger FindTrigger(
            NPCDialogueOptionDefinition option)
        {
            if (triggers == null || option == null)
                return null;

            foreach (NPCConversationTrigger trigger in triggers)
            {
                if (trigger != null && trigger.IsConfigured &&
                    trigger.Option == option)
                    return trigger;
            }

            return null;
        }

        public NPCConversationTrigger FindTriggerById(string id)
        {
            if (triggers == null || string.IsNullOrWhiteSpace(id))
                return null;

            foreach (NPCConversationTrigger trigger in triggers)
                if (trigger != null && trigger.IsConfigured &&
                    trigger.TriggerId == id)
                    return trigger;

            return null;
        }

        public void RaiseTriggerSignal(NPCConversationTrigger trigger)
        {
            if (trigger == null || !trigger.IsConfigured)
                return;

            if (missionEventChannel != null)
                missionEventChannel.Raise(trigger.SignalId);

            TER.Flags.GameFlagStore.FindActiveStore()?.Set(trigger.SignalId);
        }

        public void RaiseCompletionSignal()
        {
            if (!useCompletionSignal || string.IsNullOrWhiteSpace(completionSignalId))
                return;

            if (missionEventChannel != null)
                missionEventChannel.Raise(completionSignalId);

            TER.Flags.GameFlagStore.FindActiveStore()?.Set(completionSignalId);
        }

        private bool AreTriggersConfigured()
        {
            if (triggers == null)
                return true;

            var ids = new HashSet<string>();
            var options = new HashSet<NPCDialogueOptionDefinition>();
            foreach (NPCConversationTrigger trigger in triggers)
            {
                if (trigger == null || !trigger.IsConfigured ||
                    !ids.Add(trigger.TriggerId) ||
                    !options.Add(trigger.Option))
                    return false;
            }

            return true;
        }

        private bool RequiresEventChannel() =>
            useCompletionSignal || (triggers != null && triggers.Count > 0);

        private bool RequiresRevisitNode() =>
            useCompletionSignal || (triggers != null && triggers.Count > 0);
    }
}
