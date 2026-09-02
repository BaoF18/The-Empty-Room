using UnityEngine;

namespace TER.Definitions
{
    /// <summary>
    /// Base definition for special rooms and special structures.
    /// </summary>
    public abstract class SpecialDefinition : ScriptableObject
    {
        //==================================================
        // Identity
        //==================================================

        [Header("Identity")]

        [SerializeField]
        private string id;

        public string Id => id;

        //==================================================
        // Type
        //==================================================

        public abstract TER.Data.SpecialRoomType Type
        {
            get;
        }

        //==================================================
        // Prefab
        //==================================================

        [Header("Prefab")]

        [SerializeField]
        private GameObject prefab;

        public GameObject Prefab => prefab;

        //==================================================
        // Size
        //==================================================

        [Header("Size")]

        [Min(1)]
        [SerializeField]
        private int width = 1;

        [Min(1)]
        [SerializeField]
        private int height = 1;

        public int Width => width;

        public int Height => height;

        //==================================================
        // Spawn Count
        //==================================================

        [Header("Spawn Count")]

        [Min(1)]
        [SerializeField]
        private int minSpawnCount = 1;

        [Min(1)]
        [SerializeField]
        private int maxSpawnCount = 1;

        public int MinSpawnCount => minSpawnCount;

        public int MaxSpawnCount => maxSpawnCount;

        //==================================================
        // Random Position
        //==================================================

        [Header("Position")]

        [SerializeField]
        private bool randomPosition = true;

        public bool RandomPosition => randomPosition;

        //==================================================
        // Target Floor
        //==================================================

        [Header("Floor")]

        [SerializeField]
        private int targetFloor = 0;

        public int TargetFloor => targetFloor;

        //==================================================
        // Target Chunk
        //==================================================

        [Header("Chunk")]

        [SerializeField]
        private bool randomChunk = true;

        [SerializeField]
        private int chunkX;

        [SerializeField]
        private int chunkY;

        public bool RandomChunk => randomChunk;

        public int ChunkX => chunkX;

        public int ChunkY => chunkY;

        //==================================================
        // Validation
        //==================================================

        public virtual bool IsValid()
        {
            if (prefab == null)
                return false;

            if (width <= 0)
                return false;

            if (height <= 0)
                return false;

            if (minSpawnCount <= 0)
                return false;

            if (maxSpawnCount < minSpawnCount)
                return false;

            return true;
        }
    }
}