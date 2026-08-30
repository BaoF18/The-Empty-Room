using UnityEngine;

namespace TER.Data
{
    [System.Serializable]
    public class StoryRoomSpawnData
    {
        //==================================================
        // Identity
        //==================================================

        [Header("Identity")]

        [SerializeField]
        private string id;

        [SerializeField]
        private StoryRoomType type =
            StoryRoomType.StoryRoom;

        //==================================================
        // Prefab
        //==================================================

        [Header("Prefab")]

        [SerializeField]
        private GameObject prefab;

        //==================================================
        // Size
        //==================================================

        [Header("Size")]

        [Min(1)]
        [SerializeField]
        private int width = 2;

        [Min(1)]
        [SerializeField]
        private int height = 2;

        //==================================================
        // Target Floor
        //==================================================

        [Header("Floor")]

        [Min(0)]
        [SerializeField]
        private int floorIndex = 0;

        //==================================================
        // Target Chunk
        //==================================================

        [Header("Chunk")]

        [SerializeField]
        private bool randomChunk = false;

        [Min(0)]
        [SerializeField]
        private int chunkX = 0;

        [Min(0)]
        [SerializeField]
        private int chunkY = 0;

        //==================================================
        // Position
        //==================================================

        [Header("Position")]

        [SerializeField]
        private bool randomPosition = true;

        [Min(0)]
        [SerializeField]
        private int cellX = 0;

        [Min(0)]
        [SerializeField]
        private int cellY = 0;

        //==================================================
        // Spawn Count
        //==================================================

        [Header("Spawn Count")]

        [SerializeField]
        private bool spawnOnce = true;

        [Min(1)]
        [SerializeField]
        private int minSpawnCount = 1;

        [Min(1)]
        [SerializeField]
        private int maxSpawnCount = 1;

        //==================================================
        // Properties
        //==================================================

        public string Id =>
            id;

        public StoryRoomType Type =>
            type;

        public GameObject Prefab =>
            prefab;

        public int Width =>
            width;

        public int Height =>
            height;

        public int FloorIndex =>
            floorIndex;

        public bool RandomChunk =>
            randomChunk;

        public int ChunkX =>
            chunkX;

        public int ChunkY =>
            chunkY;

        public bool RandomPosition =>
            randomPosition;

        public int CellX =>
            cellX;

        public int CellY =>
            cellY;

        public bool SpawnOnce =>
            spawnOnce;

        public int MinSpawnCount =>
            minSpawnCount;

        public int MaxSpawnCount =>
            maxSpawnCount;
    }
}