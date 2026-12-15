using System;
using System.Collections.Generic;
using UnityEngine;

namespace TER.Services
{
    [Serializable]
    public class NetworkEnemyEntry
    {
        public string enemyName;
        public GameObject prefab;
        [Min(0f)] public float weight = 1f;
        [Tooltip("0 = không đặt trần riêng cho loại này.")]
        [Min(0)] public int maxAliveOfThisType;
    }

    [Serializable]
    public class DifficultyRoundTuning
    {
        [Header("Map ở vòng 1")]
        [Min(1)] public int chunkSize = 16;
        [Min(1)] public int chunkSizeCap = 26;
        [Range(0f, 1f)] public float loopChance = 0.2f;
        [Range(0f, 1f)] public float loopChanceCap = 0.7f;

        [Header("Quái ở vòng 1")]
        [Min(1)] public int killQuota = 10;
        [Min(0)] public int extraKillsPerRound = 2;
        [Min(1)] public int aliveCap = 3;
        [Min(0.1f)] public float healthMultiplier = 1f;

        [Header("Nhịp đẻ ở vòng 1 (giây)")]
        [Min(0f)] public float startDelay = 3f;
        [Min(0.01f)] public float windowSeconds = 18f;
        [Min(0.01f)] public float spawnInterval = 5.5f;
        [Min(0f)] public float cooldownSeconds = 18f;

        [Header("Loại quái của độ khó này")]
        public List<NetworkEnemyEntry> enemies = new List<NetworkEnemyEntry>();

        public static DifficultyRoundTuning Easy()
        {
            return new DifficultyRoundTuning
            {
                startDelay = 4f
            };
        }

        public static DifficultyRoundTuning Medium()
        {
            return new DifficultyRoundTuning
            {
                chunkSize = 20,
                chunkSizeCap = 30,
                loopChance = 0.35f,
                loopChanceCap = 0.80f,
                killQuota = 15,
                extraKillsPerRound = 3,
                aliveCap = 4,
                healthMultiplier = 1.2f,
                startDelay = 3f,
                windowSeconds = 20f,
                spawnInterval = 4f,
                cooldownSeconds = 15f
            };
        }

        public static DifficultyRoundTuning Hard()
        {
            return new DifficultyRoundTuning
            {
                chunkSize = 22,
                chunkSizeCap = 32,
                loopChance = 0.50f,
                loopChanceCap = 0.85f,
                killQuota = 20,
                extraKillsPerRound = 4,
                aliveCap = 5,
                healthMultiplier = 1.5f,
                startDelay = 2f,
                windowSeconds = 22f,
                spawnInterval = 3.5f,
                cooldownSeconds = 12f
            };
        }
    }

    [Serializable]
    public class SharedRoundGrowth
    {
        [Tooltip("Mỗi vòng sau cộng thêm từng này ô vào mỗi cạnh chunk.")]
        [Min(0)] public int chunkSizePerRound = 1;

        [Tooltip("Mỗi vòng sau cộng thêm vào tỷ lệ đục tường.")]
        [Min(0f)] public float loopChancePerRound = 0.04f;

        [Tooltip("Cứ từng này vòng thì trần quái đang sống tăng 1.")]
        [Min(1)] public int roundsPerExtraAlive = 2;

        public float startDelayPerRound = 0f;
        [Min(0f)] public float startDelayFloor = 0f;
        [Min(0f)] public float windowSecondsPerRound = 1.5f;
        [Min(0.01f)] public float windowCap = 40f;
        public float spawnIntervalPerRound = -0.25f;
        [Min(0.01f)] public float spawnIntervalFloor = 1.5f;
        public float cooldownSecondsPerRound = -1f;
        [Min(0f)] public float cooldownFloor = 6f;
    }

    [Serializable]
    public class FloorRoundRules
    {
        [Min(1)] public int maxRounds = 10;
        [Min(1)] public int seedStride = 10007;
        [Min(1f)] public float floorTimeLimitSeconds = 240f;

        [Header("Chọn chỗ đẻ")]
        [Min(0f)] public float minDistance = 12f;
        [Min(0f)] public float occupiedRadius = 2f;
        [Min(0f)] public float tieSlack = 0.5f;
        [Min(0.1f)] public float navSampleRadius = 2f;

        public SharedRoundGrowth growth = new SharedRoundGrowth();
        public DifficultyRoundTuning easy = DifficultyRoundTuning.Easy();
        public DifficultyRoundTuning medium = DifficultyRoundTuning.Medium();
        public DifficultyRoundTuning hard = DifficultyRoundTuning.Hard();

        public DifficultyRoundTuning Row(GameDifficulty difficulty)
        {
            switch (difficulty)
            {
                case GameDifficulty.Hard:
                    return hard != null ? hard : DifficultyRoundTuning.Hard();
                case GameDifficulty.Medium:
                    return medium != null ? medium : DifficultyRoundTuning.Medium();
                default:
                    return easy != null ? easy : DifficultyRoundTuning.Easy();
            }
        }

        public bool IsUsable => easy != null && easy.chunkSize >= 1 && medium != null && hard != null && growth != null;

        public static FloorRoundRules CreateDefault()
        {
            return new FloorRoundRules
            {
                maxRounds = 10,
                seedStride = 10007,
                floorTimeLimitSeconds = 240f,
                growth = new SharedRoundGrowth(),
                easy = DifficultyRoundTuning.Easy(),
                medium = DifficultyRoundTuning.Medium(),
                hard = DifficultyRoundTuning.Hard()
            };
        }

        public FloorRecipe Evaluate(GameDifficulty difficulty, int roundIndex, int roundCount, int runSeed)
        {
            int round = Mathf.Max(0, roundIndex);
            int roundCap = Mathf.Max(1, maxRounds);
            int rounds = Mathf.Clamp(roundCount, 1, roundCap);
            DifficultyRoundTuning row = Row(difficulty);
            SharedRoundGrowth step = growth != null ? growth : new SharedRoundGrowth();

            int quota = Mathf.Max(1, row.killQuota + round * Mathf.Max(0, row.extraKillsPerRound));
            int alive = Mathf.Min(Mathf.Max(1, row.aliveCap) + round / Mathf.Max(1, step.roundsPerExtraAlive), quota);
            int chunkCap = Mathf.Max(row.chunkSize, row.chunkSizeCap);
            int chunk = Mathf.Min(row.chunkSize + round * Mathf.Max(0, step.chunkSizePerRound), chunkCap);
            float loopCap = Mathf.Clamp01(Mathf.Max(row.loopChance, row.loopChanceCap));
            float loop = Mathf.Clamp01(Mathf.Min(row.loopChance + round * Mathf.Max(0f, step.loopChancePerRound), loopCap));
            int stride = Mathf.Max(1, seedStride);

            return new FloorRecipe
            {
                RoundIndex = round,
                RoundCount = rounds,
                Difficulty = difficulty,
                RunSeed = runSeed,
                FloorSeed = runSeed + round * stride,
                ChunkSize = Mathf.Max(1, chunk),
                LoopChance = loop,
                KillQuota = quota,
                AliveCap = Mathf.Max(1, alive),
                StartDelay = Mathf.Max(step.startDelayFloor, row.startDelay + round * step.startDelayPerRound),
                WindowSeconds = Mathf.Min(row.windowSeconds + round * step.windowSecondsPerRound, Mathf.Max(row.windowSeconds, step.windowCap)),
                SpawnInterval = Mathf.Max(row.spawnInterval + round * step.spawnIntervalPerRound, step.spawnIntervalFloor),
                CooldownSeconds = Mathf.Max(row.cooldownSeconds + round * step.cooldownSecondsPerRound, step.cooldownFloor)
            };
        }
    }

    /// <summary>
    /// Thông số một vòng multiplayer. Sảnh chỉ chọn độ khó và số vòng.
    /// Số cụ thể nằm trên SessionManager, mục Round Rules.
    /// </summary>
    public struct FloorRecipe
    {
        public const string ProceduralMapScene = "Level_0_Net";

        public int RoundIndex;
        public int RoundCount;
        public GameDifficulty Difficulty;
        public int RunSeed;
        public int FloorSeed;
        public int ChunkSize;
        public float LoopChance;
        public int KillQuota;
        public int AliveCap;
        public float StartDelay;
        public float WindowSeconds;
        public float SpawnInterval;
        public float CooldownSeconds;

        public static int MaxRounds => Mathf.Max(1, SessionManager.ActiveRules.maxRounds);

        public static FloorRecipe Resolve(GameDifficulty difficulty, int roundIndex, int roundCount, int runSeed)
        {
            return SessionManager.ActiveRules.Evaluate(difficulty, roundIndex, roundCount, runSeed);
        }
    }
}
