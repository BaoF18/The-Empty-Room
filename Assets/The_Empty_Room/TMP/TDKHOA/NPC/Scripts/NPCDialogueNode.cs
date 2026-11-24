using System;
using UnityEngine;

namespace TER.TDKHOA.NPC
{
    public enum NPCDialogueChoiceAction
    {
        None = 0,
        FollowPlayer = 1,
        StayInPlace = 2
    }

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
        [SerializeField] private NPCDialogueOptionDefinition option;
        [Tooltip("Leave empty to stay on the current node. Only the Exit button ends the conversation.")]
        [SerializeField] private NPCDialogueNode nextNode;
        [SerializeField] private NPCDialogueChoiceAction action;

        public NPCDialogueOptionDefinition Option => option;
        public NPCDialogueNode NextNode => nextNode;
        public NPCDialogueChoiceAction Action => action;
        public bool IsAvailable => option != null && option.IsConfigured &&
            (nextNode == null || nextNode.IsConfigured);
    }

    [CreateAssetMenu(fileName = "NPCDialogueNode", menuName = "TER/NPC/Dialogue Node")]
    public class NPCDialogueNode : ScriptableObject
    {
        [Tooltip("NPC text is read from this item's Story.Body.")]
        [SerializeField] private NPCDialogueResponseDefinition response;
        // [SerializeField] private NPCDialogueEmotion emotion;
        [Tooltip("Bật/tắt nút thoát (Exit) cho lượt thoại này. Bỏ chọn nếu muốn người chơi bắt buộc phải chọn một trong các lựa chọn bên dưới.")]
        [SerializeField] private bool addExitOption = true;
        [SerializeField] private NPCDialogueChoice[] choices = Array.Empty<NPCDialogueChoice>();


        public NPCDialogueResponseDefinition Response => response;
        // public NPCDialogueEmotion Emotion => emotion;
        public NPCDialogueState State => response != null
            ? response.State : NPCDialogueState.None;
        public bool AddExitOption => addExitOption;
        public System.Collections.Generic.IReadOnlyList<NPCDialogueChoice> Choices => choices;
        public bool IsConfigured => response != null && response.IsConfigured;

    }
}
