using UnityEngine;

namespace TER.Definitions
{
    [CreateAssetMenu(
        fileName = "StoryRoomDefinition",
        menuName = "TER/Definitions/Story Room Definition"
    )]
    public class StoryRoomDefinition : SpecialDefinition
    {
        //==================================================
        // Type
        //==================================================

        [Header("Story Room")]

        [SerializeField]
        private TER.Data.SpecialRoomType type =
            TER.Data.SpecialRoomType.StoryRoom;

        public override TER.Data.SpecialRoomType Type =>
            type;

        //==================================================
        // Prefab
        //==================================================

        [Header("Story Room Prefab")]

        [SerializeField]
        private GameObject prefab;

        public GameObject Prefab =>
            prefab;

        //==================================================
        // Spawn Only Once
        //==================================================

        [Header("Story Room Spawn")]

        [SerializeField]
        private bool spawnOnlyOnce = false;

        public bool SpawnOnlyOnce =>
            spawnOnlyOnce;

        //==================================================
        // Lock Rotation
        //==================================================

        [SerializeField]
        [Tooltip("Giữ đúng hướng của prefab. Không xoay ngẫu nhiên lúc spawn.")]
        private bool lockRotation = false;

        public bool LockRotation =>
            lockRotation;

        //==================================================
        // Replace Floor / Ceiling
        //==================================================

        [Header("Story Room Replacement")]

        [SerializeField]
        private bool replaceFloorAndCeiling = true;

        public bool ReplaceFloorAndCeiling =>
            replaceFloorAndCeiling;

        //==================================================
        // Remove Internal Walls
        //==================================================

        [SerializeField]
        private bool removeInternalWalls = true;

        public bool RemoveInternalWalls =>
            removeInternalWalls;

        //==================================================
        // Validation
        //==================================================

        public override bool IsValid()
        {
            if (!base.IsValid())
                return false;

            if (prefab == null)
                return false;

            return true;
        }
    }
}