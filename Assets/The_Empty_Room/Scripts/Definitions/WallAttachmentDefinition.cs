using UnityEngine;

namespace TER.Definitions
{
    [CreateAssetMenu(
        fileName = "WallAttachmentDefinition",
        menuName = "TER/Definitions/Wall Attachment")]
    public class WallAttachmentDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string Id;

        [Header("Visual")]
        public GameObject Prefab;
    }
}