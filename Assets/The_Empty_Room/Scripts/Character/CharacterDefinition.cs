using UnityEngine;

namespace TER.Player.Character
{
    /// <summary>
    /// Appearance data for one playable character. Stats stay on the shared player prefab.
    /// Import the model as Humanoid, copy the avatar from Standing Idle, and leave Optimize Game Objects off.
    /// </summary>
    [CreateAssetMenu(fileName = "CharacterDefinition", menuName = "The Empty Room/Character Definition")]
    public class CharacterDefinition : ScriptableObject
    {
        public string characterId = "kane";
        public string displayName = "Kane";
        public GameObject visualPrefab;
        public Avatar humanoidAvatar;
        [Min(0.01f)]
        [Tooltip("Multiplier applied to the visualPrefab's local scale when instantiated. Keep at 1 for the baked default character (Kane).")]
        public float visualScale = 1f;
    }
}
