using System;
using TER.Items;
using UnityEngine;

namespace TER.TDKHOA.NPC
{
    // public enum NPCDialogueEmotion { None, Happy, Sad, Angry }
    public enum NPCDialogueState
    {
        None = 0,
        Talking = 4,
        Arguing = 5,
        Happy = 1,
        Sad = 2,
        Angry = 3
    }

    [Serializable]
    public class NPCDialogueChoice
    {
        [SerializeField] private ItemDefinition item;
        [Tooltip("Leave empty to stay on the current node. Only the Exit button ends the conversation.")]
        [SerializeField] private NPCDialogueNode nextNode;

        public ItemDefinition Item => item;
        public NPCDialogueNode NextNode => nextNode;
        public bool IsAvailable => item != null &&
            !string.IsNullOrWhiteSpace(item.DisplayName) &&
            (nextNode == null || nextNode.IsConfigured);
    }

    [CreateAssetMenu(fileName = "NPCDialogueNode", menuName = "TER/NPC/Dialogue Node")]
    public class NPCDialogueNode : ScriptableObject
    {
        [Tooltip("NPC text is read from this item's Story.Body.")]
        [SerializeField] private ItemDefinition responseItem;
        // [SerializeField] private NPCDialogueEmotion emotion;
        [SerializeField] private NPCDialogueChoice[] choices = Array.Empty<NPCDialogueChoice>();

        public ItemDefinition ResponseItem => responseItem;
        // public NPCDialogueEmotion Emotion => emotion;
        public NPCDialogueState State => responseItem != null
            ? responseItem.State : NPCDialogueState.None;
        public System.Collections.Generic.IReadOnlyList<NPCDialogueChoice> Choices => choices;
        public bool IsConfigured => responseItem != null && responseItem.Story != null &&
            !string.IsNullOrWhiteSpace(responseItem.Story.Body);
    }
}
