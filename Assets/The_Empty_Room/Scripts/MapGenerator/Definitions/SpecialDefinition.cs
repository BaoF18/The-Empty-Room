using UnityEngine;

public abstract class SpecialDefinition : ScriptableObject
{
    //==================================================
    // Identity
    //==================================================

    [Header("Identity")]

    [SerializeField]
    private string id;

    public string Id => id;

    public abstract TER.Data.SpecialRoomType Type
    {
        get;
    }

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
    // Position
    //==================================================

    [Header("Position")]

    [SerializeField]
    private bool randomPosition = true;

    public bool RandomPosition => randomPosition;

    //==================================================
    // Fixed Cell Position
    //==================================================

    [SerializeField]
    [Min(0)]
    private int cellX = 0;

    [SerializeField]
    [Min(0)]
    private int cellY = 0;

    public int CellX => cellX;
    public int CellY => cellY;

    //==================================================
    // Floor
    //==================================================

    [Header("Floor")]

    [SerializeField]
    private int targetFloor = 0;

    public int TargetFloor => targetFloor;

    //==================================================
    // Chunk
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
        if (width <= 0)
            return false;

        if (height <= 0)
            return false;

        if (minSpawnCount <= 0)
            return false;

        if (maxSpawnCount < minSpawnCount)
            return false;

        if (cellX < 0)
            return false;

        if (cellY < 0)
            return false;

        return true;
    }
}