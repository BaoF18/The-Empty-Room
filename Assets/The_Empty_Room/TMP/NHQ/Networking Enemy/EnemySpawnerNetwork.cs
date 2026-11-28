using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.AI.Navigation;
using Unity.Netcode;
using UnityEngine.AI;
using TER.Generator;
using TER.Data;
using TER.Player.Core;
using TER.Player.Survival;
using TER.Player.Visibility;
using TER.Services;

namespace TER.EnemyAI.Networking
{
    [RequireComponent(typeof(NavMeshSurface))]
    public class EnemySpawnerNetwork : MonoBehaviour
    {
        [Header("System References")]
        [SerializeField] private WorldGenerator worldGenerator;

        [Header("Spawn Configuration")]
        [SerializeField] private float cellSize = 5f;
        [SerializeField] private float floorHeight = 5f;
        [Tooltip("Chỉ lọc ô của lần đẻ một phát (khi tắt Round Rules). Nhịp mạng dùng khoảng cách trong Round Rules.")]
        [SerializeField] private float minDistanceFromPlayers = 12f;

        [Header("Chế độ Spawn Quái Multiplayer (GDD 5.2 & 5.4)")]
        [Tooltip("Bật: đẻ theo nhịp và list quái trong Round Rules trên SessionManager. Tắt: đẻ một lần theo list cũ bên dưới.")]
        [SerializeField] private bool useGddDifficultyCount = true;

        [Tooltip("Chỉ dùng khi tắt chế độ Round Rules. Trận mạng đang bật thì không đọc list này.")]
        [SerializeField] private List<EnemySpawnConfig> enemiesToSpawn = new List<EnemySpawnConfig>();

        [Header("Spawn Sound")]
        [Tooltip("Shared clips for every networked enemy. The server picks one index per spawn window.")]
        [SerializeField] private List<AudioClip> spawnSounds = new List<AudioClip>();
        [SerializeField] private float spawnSoundMinDistance = 12f;
        [SerializeField] private float spawnSoundMaxDistance = 60f;

        sealed class SpawnedMark
        {
            public HealthComponent health;
            public int entryIndex;
        }

        struct SpotChoice
        {
            public Vector3 navPosition;
            public Quaternion rotation;
            public float nearestPlayerDistance;
        }

        private NavMeshSurface navMeshSurface;
        private bool hasSpawned = false;
        private bool loggedEmptyCatalog;
        private bool loggedEmptySpawnSounds;
        private bool spawnStingArmed;
        private static EnemySpawnerNetwork instance;
        private readonly List<SpawnedMark> spawnedMarks = new List<SpawnedMark>();
        private readonly List<PlayerVisibilityController> livingPlayers = new List<PlayerVisibilityController>();
        private readonly List<SpotChoice> spotBuffer = new List<SpotChoice>();
        private readonly HashSet<int> rejectedEntries = new HashSet<int>();
        private static readonly Vector3 BaseCenter = new Vector3(5f, 0f, 5f);

        private void Awake()
        {
            instance = this;
            navMeshSurface = GetComponent<NavMeshSurface>();

            // Vô hiệu hóa triệt để các Spawner Singleplayer/Story để tránh đẻ quái trùng lặp
            var singleSpawner = GetComponent<EnemySpawner>();
            if (singleSpawner != null && singleSpawner.enabled)
            {
                singleSpawner.enabled = false;
                Debug.Log("<color=yellow>[EnemySpawnerNetwork] Đã vô hiệu hóa EnemySpawner (Single) để tránh xung đột.</color>");
            }

            var storyDirector = GetComponent<StoryEnemyDirector>();
            if (storyDirector != null && storyDirector.enabled)
            {
                storyDirector.enabled = false;
                Debug.Log("<color=yellow>[EnemySpawnerNetwork] Đã vô hiệu hóa StoryEnemyDirector trên scene Multiplayer.</color>");
            }
        }

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        private IEnumerator Start()
        {
            if (worldGenerator == null)
            {
                worldGenerator = FindFirstObjectByType<WorldGenerator>();
            }

            // 1. Đợi MapSyncManager và WorldGenerator xây dựng xong dữ liệu mê cung
            while (worldGenerator == null || worldGenerator.World == null)
            {
                yield return null;
            }

            // Đợi thêm 0.5s để toàn bộ Collider của sàn/tường được khởi tạo xong trên vật lý
            yield return new WaitForSeconds(0.5f);

            // 2. Xây dựng mặt phẳng tìm đường NavMesh
            InitializeNavigation();

            yield return new WaitForSeconds(1.0f);

            // 3. CHỈ MÁY CHỦ (HOST / SERVER) MỚI ĐƯỢC QUYỀN ĐẺ QUÁI LÊN MẠNG
            //    Đợi hết popup luật (phase Combat) rồi mới đẻ, để người chơi không bị đánh trong lúc đọc.
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                while (TER.Combat.CombatFloorDirector.Instance == null ||
                       !TER.Combat.CombatFloorDirector.Instance.IsSpawned ||
                       TER.Combat.CombatFloorDirector.Instance.phase.Value != TER.Combat.CombatPhase.Combat)
                {
                    yield return null;
                }

                if (NetworkManager.Singleton.IsServer && !hasSpawned)
                {
                    hasSpawned = true;
                    if (useGddDifficultyCount)
                        yield return RunCadence(worldGenerator.World);
                    else
                        SpawnNetworkEnemies(worldGenerator.World);
                }
            }
            else
            {
                // Dự phòng nếu chạy thử trực tiếp không qua mạng
                SpawnNetworkEnemies(worldGenerator.World);
            }
        }

        public int PlannedKillCount
        {
            get
            {
                if (useGddDifficultyCount)
                    return SessionManager.CurrentRecipe().KillQuota;

                int total = 0;
                if (enemiesToSpawn == null)
                    return 0;

                for (int i = 0; i < enemiesToSpawn.Count; i++)
                    total += Mathf.Max(0, enemiesToSpawn[i].spawnCount);

                return total;
            }
        }

        private void InitializeNavigation()
        {
            if (navMeshSurface == null) return;
            navMeshSurface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            navMeshSurface.BuildNavMesh();
        }

        private void SpawnNetworkEnemies(WorldData world)
        {
            spawnStingArmed = true;
            if (enemiesToSpawn == null || enemiesToSpawn.Count == 0)
            {
                Debug.LogWarning("[EnemySpawnerNetwork] Chưa có cấu hình quái vật để spawn.");
                return;
            }

            List<Vector3> validPositions = GetWalkablePositions(world);
            if (validPositions.Count == 0)
            {
                Debug.LogWarning("[EnemySpawnerNetwork] Không tìm thấy ô sàn Walkable nào để spawn quái.");
                return;
            }

            if (useGddDifficultyCount)
            {
                List<GameObject> validPrefabs = new List<GameObject>();
                foreach (var cfg in enemiesToSpawn)
                {
                    if (cfg.enemyPrefab != null)
                        validPrefabs.Add(cfg.enemyPrefab);
                }

                if (validPrefabs.Count > 0)
                {
                    int targetCount = TER.Services.SessionManager.GetTargetEnemyCount();
                    int spawned = 0;

                    for (int i = 0; i < targetCount; i++)
                    {
                        if (validPositions.Count == 0) break;

                        int randomIndex = Random.Range(0, validPositions.Count);
                        Vector3 spawnPosition = validPositions[randomIndex];
                        validPositions.RemoveAt(randomIndex);

                        // Chia đều luân phiên giữa 3 loại quái (Shadow, Sensory, Static)
                        GameObject prefabToSpawn = validPrefabs[i % validPrefabs.Count];
                        GameObject enemyObj = Instantiate(prefabToSpawn, spawnPosition, Quaternion.identity);
                        TER.Combat.EnemyDeathReporter.Ensure(enemyObj);

                        // Áp dụng hệ số độ khó theo GDD 5.4 (Easy x1.0, Medium x1.2, Hard x1.5)
                        float diffMultiplier = TER.Services.SessionManager.GetDifficultyStatMultiplier();
                        HealthComponent enemyHealth = enemyObj.GetComponent<HealthComponent>();
                        if (enemyHealth != null)
                        {
                            enemyHealth.ConfigureGddStats(enemyHealth.MaxHealth, diffMultiplier);
                        }
                        SensoryBorrowEnemy sensory = enemyObj.GetComponent<SensoryBorrowEnemy>();
                        if (sensory != null)
                        {
                            sensory.difficultyMultiplier = diffMultiplier;
                        }

                        NetworkObject netObj = enemyObj.GetComponent<NetworkObject>();
                        if (netObj == null)
                        {
                            Debug.LogError($"<color=red>[LỖI NGHIÊM TRỌNG] Quái {prefabToSpawn.name} CHƯA CÓ NetworkObject!</color>");
                        }
                        else if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                        {
                            ArmSpawnSting(enemyObj);
                            netObj.Spawn(true);
                        }
                        else if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
                        {
                            ArmSpawnSting(enemyObj);
                        }
                        spawned++;
                    }

                    Debug.Log($"<color=cyan>[EnemySpawnerNetwork] Đã spawn {spawned}/{targetCount} quái theo độ khó {TER.Services.SessionManager.SelectedDifficulty} (Hệ số x{TER.Services.SessionManager.GetDifficultyStatMultiplier():0.0})!</color>");
                    return; // Đã đẻ xong theo chuẩn GDD, kết thúc hàm
                }
            }
            // -------------------------------------------------------------------------


            foreach (var config in enemiesToSpawn)
            {
                if (config.enemyPrefab == null) continue;

                for (int i = 0; i < config.spawnCount; i++)
                {
                    if (validPositions.Count == 0) return;

                    int randomIndex = Random.Range(0, validPositions.Count);
                    Vector3 spawnPosition = validPositions[randomIndex];
                    validPositions.RemoveAt(randomIndex);

                    GameObject enemyObj = Instantiate(config.enemyPrefab, spawnPosition, Quaternion.identity);
                    TER.Combat.EnemyDeathReporter.Ensure(enemyObj);

                    // Áp dụng hệ số độ khó theo GDD 5.4
                    float diffMultiplier = TER.Services.SessionManager.GetDifficultyStatMultiplier();
                    HealthComponent enemyHealth = enemyObj.GetComponent<HealthComponent>();
                    if (enemyHealth != null)
                    {
                        enemyHealth.ConfigureGddStats(enemyHealth.MaxHealth, diffMultiplier);
                    }
                    SensoryBorrowEnemy sensory = enemyObj.GetComponent<SensoryBorrowEnemy>();
                    if (sensory != null)
                    {
                        sensory.difficultyMultiplier = diffMultiplier;
                    }

                    NetworkObject netObj = enemyObj.GetComponent<NetworkObject>();

                    // === BẪY BÁO LỖI: Kiểm tra xem Prefab có NetworkObject không ===
                    if (netObj == null)
                    {
                        Debug.LogError($"<color=red>[LỖI NGHIÊM TRỌNG] Quái {config.enemyPrefab.name} CHƯA CÓ NetworkObject! Lệnh đẻ qua mạng bị hủy!</color>");
                    }
                    else if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                    {
                        ArmSpawnSting(enemyObj);
                        netObj.Spawn(true);
                    }
                    else if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
                    {
                        ArmSpawnSting(enemyObj);
                    }
                }
            }

            Debug.Log("<color=cyan>[EnemySpawnerNetwork] Host đã spawn và đồng bộ toàn bộ Enemy thành công!</color>");
        }

        private IEnumerator RunCadence(WorldData world)
        {
            FloorRecipe recipe = SessionManager.CurrentRecipe();
            FloorRoundRules rules = SessionManager.ActiveRules;
            List<Vector3> walkable = GetWalkablePositions(world, false);
            int spawned = 0;
            bool inWindow = false;
            float startLeft = recipe.StartDelay;
            float windowLeft = recipe.WindowSeconds;
            float tickLeft = recipe.SpawnInterval;
            float cooldownLeft = 0f;

            Debug.Log($"<color=cyan>[EnemySpawnerNetwork] Vòng {recipe.RoundIndex + 1}: chờ {recipe.StartDelay:0.0}s, quota {recipe.KillQuota}, trần sống {recipe.AliveCap}, cửa sổ {recipe.WindowSeconds:0.0}s, nhịp {recipe.SpawnInterval:0.00}s.</color>");

            while (spawned < recipe.KillQuota)
            {
                if (!IsCombatPhase())
                    yield break;

                RefreshLivingPlayers();
                if (livingPlayers.Count == 0 || AllLivingPlayersLocked())
                {
                    yield return null;
                    continue;
                }

                if (startLeft > 0f)
                {
                    startLeft -= Time.deltaTime;
                    yield return null;
                    continue;
                }

                if (!inWindow)
                {
                    cooldownLeft -= Time.deltaTime;
                    if (cooldownLeft > 0f)
                    {
                        yield return null;
                        continue;
                    }

                    inWindow = true;
                    windowLeft = recipe.WindowSeconds;
                    tickLeft = 0f;
                    spawnStingArmed = true;
                    Debug.Log($"[EnemySpawnerNetwork] Mở cửa sổ spawn. Đã đẻ {spawned}/{recipe.KillQuota}.");
                }

                if (CountAlive() >= recipe.AliveCap)
                {
                    inWindow = false;
                    cooldownLeft = recipe.CooldownSeconds;
                    Debug.Log($"[EnemySpawnerNetwork] Đủ trần sống, nghỉ {cooldownLeft:0.0}s. Đã đẻ {spawned}/{recipe.KillQuota}.");
                    yield return null;
                    continue;
                }

                windowLeft -= Time.deltaTime;
                tickLeft -= Time.deltaTime;
                if (tickLeft <= 0f)
                {
                    if (TrySpawnOne(recipe, rules, walkable))
                        spawned++;

                    tickLeft += recipe.SpawnInterval;
                    if (tickLeft <= 0f)
                        tickLeft = recipe.SpawnInterval;
                }

                if (windowLeft <= 0f)
                {
                    inWindow = false;
                    cooldownLeft = recipe.CooldownSeconds;
                    Debug.Log($"[EnemySpawnerNetwork] Hết cửa sổ, nghỉ {cooldownLeft:0.0}s. Đã đẻ {spawned}/{recipe.KillQuota}.");
                }

                yield return null;
            }

            Debug.Log($"<color=cyan>[EnemySpawnerNetwork] Đã đẻ đủ {spawned} quái của vòng {recipe.RoundIndex + 1}.</color>");
        }

        private static bool IsCombatPhase()
        {
            TER.Combat.CombatFloorDirector director = TER.Combat.CombatFloorDirector.Instance;
            return director != null
                && director.IsSpawned
                && director.phase.Value == TER.Combat.CombatPhase.Combat;
        }

        private int CountAlive()
        {
            int alive = 0;
            for (int i = spawnedMarks.Count - 1; i >= 0; i--)
            {
                HealthComponent health = spawnedMarks[i].health;
                if (health == null)
                {
                    spawnedMarks.RemoveAt(i);
                    continue;
                }

                if (!health.IsDead)
                    alive++;
            }

            return alive;
        }

        private int CountAliveOfType(int entryIndex)
        {
            int alive = 0;
            for (int i = 0; i < spawnedMarks.Count; i++)
            {
                SpawnedMark mark = spawnedMarks[i];
                if (mark.entryIndex != entryIndex || mark.health == null || mark.health.IsDead)
                    continue;
                alive++;
            }

            return alive;
        }

        private bool TrySpawnOne(FloorRecipe recipe, FloorRoundRules rules, List<Vector3> walkable)
        {
            if (!TryPickEntry(recipe, out int entryIndex, out NetworkEnemyEntry entry))
                return false;
            if (!TryPickPosition(rules, walkable, out Vector3 position, out Quaternion rotation))
                return false;

            GameObject enemyObj = Instantiate(entry.prefab, position, rotation);
            TER.Combat.EnemyDeathReporter.Ensure(enemyObj);

            SensoryBorrowEnemy sensory = enemyObj.GetComponent<SensoryBorrowEnemy>();
            if (sensory != null)
                sensory.difficultyMultiplier = SessionManager.GetDifficultyStatMultiplier();

            NetworkObject netObj = enemyObj.GetComponent<NetworkObject>();
            if (netObj == null)
            {
                Debug.LogError($"<color=red>[EnemySpawnerNetwork] {entry.prefab.name} chưa có NetworkObject.</color>");
                Destroy(enemyObj);
                return false;
            }

            ArmSpawnSting(enemyObj);
            netObj.Spawn(true);
            HealthComponent health = enemyObj.GetComponent<HealthComponent>();
            spawnedMarks.Add(new SpawnedMark { health = health, entryIndex = entryIndex });
            return true;
        }

        // Arms the first enemy of this window. The clip index travels with the spawn.
        private void ArmSpawnSting(GameObject enemyObj)
        {
            if (!spawnStingArmed || !TryPickSpawnClip(out byte index))
                return;

            bool listening = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            if (!listening)
            {
                PlaySpawnSting(index, enemyObj.transform.position);
                spawnStingArmed = false;
                return;
            }

            EnemyNetworkSync sync = enemyObj.GetComponent<EnemyNetworkSync>();
            if (sync == null)
            {
                Debug.LogWarning("[EnemySpawnerNetwork] " + enemyObj.name + " has no EnemyNetworkSync, so the spawn sound was skipped.");
                return;
            }

            sync.ArmSpawnSound(index);
            spawnStingArmed = false;
        }

        private bool TryPickSpawnClip(out byte index)
        {
            index = 0;
            if (spawnSounds == null || spawnSounds.Count == 0)
            {
                WarnEmptySpawnSounds();
                return false;
            }

            int usable = Mathf.Min(spawnSounds.Count, byte.MaxValue);
            int valid = 0;
            for (int i = 0; i < usable; i++)
            {
                if (spawnSounds[i] != null)
                    valid++;
            }

            if (valid == 0)
            {
                WarnEmptySpawnSounds();
                return false;
            }

            int pick = Random.Range(0, valid);
            for (int i = 0; i < usable; i++)
            {
                if (spawnSounds[i] == null)
                    continue;
                if (pick == 0)
                {
                    index = (byte)i;
                    return true;
                }

                pick--;
            }

            return false;
        }

        private void WarnEmptySpawnSounds()
        {
            if (loggedEmptySpawnSounds)
                return;

            loggedEmptySpawnSounds = true;
            Debug.LogWarning("[EnemySpawnerNetwork] Spawn Sounds is empty, so no spawn sting will play.");
        }

        public static void PlaySpawnSting(byte clipIndex, Vector3 position)
        {
            if (instance == null)
                return;

            instance.PlaySpawnStingLocal(clipIndex, position);
        }

        private void PlaySpawnStingLocal(byte clipIndex, Vector3 position)
        {
            if (spawnSounds == null || clipIndex >= spawnSounds.Count)
                return;

            AudioClip clip = spawnSounds[clipIndex];
            if (clip == null)
                return;

            float minDistance = Mathf.Max(0.1f, spawnSoundMinDistance);
            float maxDistance = Mathf.Max(minDistance, spawnSoundMaxDistance);

            var audioObject = new GameObject("EnemySpawnSfx");
            audioObject.transform.position = position;
            AudioSource source = audioObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0f;
            source.playOnAwake = false;
            source.loop = false;
            source.pitch = 1f;
            source.volume = AudioManager.Instance != null
                ? AudioManager.Instance.GetFinalVolume(AudioType.SFX)
                : 1f;
            source.Play();
            Destroy(audioObject, clip.length + 0.15f);
        }

        private bool TryPickEntry(FloorRecipe recipe, out int entryIndex, out NetworkEnemyEntry entry)
        {
            entryIndex = -1;
            entry = null;
            List<NetworkEnemyEntry> catalog = SessionManager.ActiveRules.Row(recipe.Difficulty).enemies;
            if (catalog == null || catalog.Count == 0)
            {
                if (!loggedEmptyCatalog)
                {
                    loggedEmptyCatalog = true;
                    Debug.LogWarning("[EnemySpawnerNetwork] Round Rules chưa có list quái cho độ khó " + recipe.Difficulty + ".");
                }

                return false;
            }

            float total = 0f;
            for (int i = 0; i < catalog.Count; i++)
            {
                if (!EntryUsable(catalog, i))
                    continue;
                total += catalog[i].weight;
            }

            if (total <= 0f)
                return false;

            float roll = Random.value * total;
            for (int i = 0; i < catalog.Count; i++)
            {
                if (!EntryUsable(catalog, i))
                    continue;
                roll -= catalog[i].weight;
                if (roll <= 0f)
                {
                    entryIndex = i;
                    entry = catalog[i];
                    return true;
                }
            }

            return false;
        }

        private bool EntryUsable(List<NetworkEnemyEntry> catalog, int index)
        {
            if (rejectedEntries.Contains(index))
                return false;

            NetworkEnemyEntry entry = catalog[index];
            if (entry == null || entry.prefab == null || entry.weight <= 0f)
                return false;

            if (entry.prefab.GetComponent<NetworkObject>() == null)
            {
                rejectedEntries.Add(index);
                Debug.LogWarning("[EnemySpawnerNetwork] Prefab " + entry.prefab.name + " thiếu NetworkObject. Bỏ loại này.");
                return false;
            }

            if (entry.maxAliveOfThisType > 0 && CountAliveOfType(index) >= entry.maxAliveOfThisType)
                return false;

            return true;
        }

        private void RefreshLivingPlayers()
        {
            livingPlayers.Clear();
            List<PlayerVisibilityController> players = PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < players.Count; i++)
            {
                PlayerVisibilityController player = players[i];
                if (player == null || player.isInLobby || !IsPlayerAlive(player))
                    continue;
                livingPlayers.Add(player);
            }
        }

        private static bool IsPlayerAlive(PlayerVisibilityController player)
        {
            PlayerSurvivalState survival = player.GetComponent<PlayerSurvivalState>();
            if (survival != null)
                return survival.IsAlive;

            HealthComponent health = player.GetComponent<HealthComponent>();
            return health == null || !health.IsDead;
        }

        private bool AllLivingPlayersLocked()
        {
            if (livingPlayers.Count == 0 || !PlayerInteractionLock.IsBusy)
                return false;

            for (int i = 0; i < livingPlayers.Count; i++)
            {
                if (!livingPlayers[i].IsOwner)
                    return false;
            }

            return true;
        }

        private bool TryPickPosition(FloorRoundRules rules, List<Vector3> walkable, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            spotBuffer.Clear();

            StorySpawnPoint[] points = FindObjectsByType<StorySpawnPoint>(FindObjectsSortMode.None);
            for (int i = 0; i < points.Length; i++)
            {
                StorySpawnPoint point = points[i];
                if (point == null || !point.IsUsable)
                    continue;
                ConsiderSpot(rules, point.transform.position, point.transform.rotation, point.ResolveFloor(floorHeight));
            }

            if (spotBuffer.Count == 0)
            {
                for (int i = 0; i < walkable.Count; i++)
                {
                    int cellFloor = Mathf.RoundToInt(walkable[i].y / Mathf.Max(0.01f, floorHeight));
                    ConsiderSpot(rules, walkable[i], Quaternion.identity, cellFloor);
                }
            }

            return ChooseFarthest(rules.tieSlack, out position, out rotation);
        }

        private void ConsiderSpot(FloorRoundRules rules, Vector3 rawPosition, Quaternion rawRotation, int spotFloor)
        {
            if (!SharesFloorWithLiving(spotFloor))
                return;
            if (!FarFromThreats(rules, rawPosition))
                return;
            if (!NavMesh.SamplePosition(rawPosition, out NavMeshHit hit, Mathf.Max(0.1f, rules.navSampleRadius), NavMesh.AllAreas))
                return;

            spotBuffer.Add(new SpotChoice
            {
                navPosition = hit.position,
                rotation = rawRotation,
                nearestPlayerDistance = NearestPlayerDistance(rawPosition)
            });
        }

        private bool ChooseFarthest(float tieSlack, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (spotBuffer.Count == 0)
                return false;

            float best = spotBuffer[0].nearestPlayerDistance;
            for (int i = 1; i < spotBuffer.Count; i++)
                best = Mathf.Max(best, spotBuffer[i].nearestPlayerDistance);

            float cutoff = best - Mathf.Max(0f, tieSlack);
            int eligible = 0;
            for (int i = 0; i < spotBuffer.Count; i++)
            {
                if (spotBuffer[i].nearestPlayerDistance < cutoff)
                    continue;
                spotBuffer[eligible] = spotBuffer[i];
                eligible++;
            }

            SpotChoice chosen = spotBuffer[Random.Range(0, eligible)];
            position = chosen.navPosition;
            rotation = chosen.rotation;
            return true;
        }

        private bool SharesFloorWithLiving(int floorIndex)
        {
            for (int i = 0; i < livingPlayers.Count; i++)
            {
                int playerFloor = Mathf.RoundToInt(livingPlayers[i].transform.position.y / Mathf.Max(0.01f, floorHeight));
                if (playerFloor == floorIndex)
                    return true;
            }

            return false;
        }

        private bool FarFromThreats(FloorRoundRules rules, Vector3 candidate)
        {
            float minimum = Mathf.Max(0f, rules.minDistance);
            if (HorizontalDistance(candidate, BaseCenter) < minimum)
                return false;

            for (int i = 0; i < livingPlayers.Count; i++)
            {
                if (HorizontalDistance(candidate, livingPlayers[i].transform.position) < minimum)
                    return false;
            }

            float occupied = Mathf.Max(0f, rules.occupiedRadius);
            for (int i = 0; i < spawnedMarks.Count; i++)
            {
                HealthComponent health = spawnedMarks[i].health;
                if (health == null || health.IsDead)
                    continue;
                if (HorizontalDistance(candidate, health.transform.position) < occupied)
                    return false;
            }

            return true;
        }

        private float NearestPlayerDistance(Vector3 candidate)
        {
            float nearest = float.MaxValue;
            for (int i = 0; i < livingPlayers.Count; i++)
                nearest = Mathf.Min(nearest, HorizontalDistance(candidate, livingPlayers[i].transform.position));
            return nearest;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private List<Vector3> GetWalkablePositions(WorldData world, bool filterFromBase = true)
        {
            List<Vector3> positions = new List<Vector3>();
            float halfCell = cellSize * 0.5f;
            Vector3 mapSpawnCenter = new Vector3(5f, 0f, 5f);

            foreach (FloorData floor in world.Floors)
            {
                if (floor.Chunks == null) continue;

                foreach (ChunkData chunk in floor.Chunks)
                {
                    if (chunk.Grid == null) continue;

                    float chunkOriginX = chunk.ChunkX * chunk.Grid.GridWidth * cellSize;
                    float chunkOriginZ = chunk.ChunkY * chunk.Grid.GridHeight * cellSize;

                    for (int x = 0; x < chunk.Grid.GridWidth; x++)
                    {
                        for (int y = 0; y < chunk.Grid.GridHeight; y++)
                        {
                            CellData cell = chunk.Grid.GetCell(x, y);
                            if (cell != null && cell.Floor != null && cell.Floor.Walkable)
                            {
                                Vector3 cellPosition = new Vector3(
                                    chunkOriginX + cell.CellX * cellSize + halfCell,
                                    floor.FloorIndex * floorHeight,
                                    chunkOriginZ + cell.CellY * cellSize + halfCell
                                );
                                positions.Add(cellPosition);
                            }
                        }
                    }
                }
            }

            if (!filterFromBase)
                return positions;

            // Lần đẻ một phát vẫn né tâm base. Nhịp mạng tự lọc bằng Round Rules.
            List<Vector3> safePositions = new List<Vector3>();
            foreach (var pos in positions)
            {
                if (Vector3.Distance(pos, mapSpawnCenter) >= minDistanceFromPlayers)
                {
                    safePositions.Add(pos);
                }
            }

            // Nếu map quá hẹp, không đủ chỗ an toàn, lấy luôn toàn bộ các ô sàn đi được để đẻ quái
            if (safePositions.Count == 0)
            {
                Debug.LogWarning($"[EnemySpawnerNetwork] Map quá nhỏ, bỏ qua khoảng cách an toàn {minDistanceFromPlayers}m để ép đẻ quái.");
                return positions;
            }

            return safePositions;
        }
    }
}