using UnityEngine;

namespace TER.Definitions
{
    [CreateAssetMenu(
        fileName = "WallAttachmentDefinition",
        menuName = "Scriptable Objects/Wall Attachment")]
    public class WallAttachmentDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string Id;

        [Header("Visual")]
        public GameObject Prefab;
    }
}