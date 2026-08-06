using UnityEngine;

namespace TER.Definitions
{
    [CreateAssetMenu(
        fileName = "WallDefinition",
        menuName = "TER/Definitions/Wall")]
    public class WallDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string Id;

        [Header("Prefab")]
        public GameObject Prefab;

        [Header("Gameplay")]
        public bool Walkable = false;

        public bool BlocksVision = true;

        public bool BlocksSound = true;
    }
}