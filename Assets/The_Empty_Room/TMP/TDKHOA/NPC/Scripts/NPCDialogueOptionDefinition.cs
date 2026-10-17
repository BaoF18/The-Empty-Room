using UnityEngine;

namespace TER.TDKHOA.NPC
{
    [CreateAssetMenu(
        fileName = "NPCDialogueOption",
        menuName = "TER/NPC/Dialogue/Option Definition")]
    public class NPCDialogueOptionDefinition : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private string displayName;

        public string Id => id;
        public string DisplayName => displayName;

        public bool IsConfigured => !string.IsNullOrWhiteSpace(id) &&
            !string.IsNullOrWhiteSpace(displayName);
    }
}
