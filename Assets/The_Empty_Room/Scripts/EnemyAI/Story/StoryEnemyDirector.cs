using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TER.EnemyAI.Networking;
using TER.Generator;
using TER.Player.Core;
using Unity.AI.Navigation;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace TER.EnemyAI
{
    [System.Serializable]
    public class AmbientEnemyEntry
    {
        public string enemyName;
        public GameObject prefab;

        [Min(0f)]
        [Tooltip("Tỷ lệ được chọn khi còn slot. 0 thì loại này không được spawn.")]
        public float weight = 1f;

        [Min(0)]
        [Tooltip("Trần riêng của loại này trên một tầng. 0 nghĩa là không đặt trần riêng.")]
        public int maxAliveOfThisType;
    }

    /// <summary>
    /// Giữ quái ambient cho singleplay. Mỗi tầng có trần và đồng hồ riêng.
    /// Thiếu quái thì mở một cửa sổ, spawn theo nhịp tại điểm cùng tầng và đủ xa người chơi,
    /// rồi nghỉ cooldown dù tầng vẫn chưa đầy.
    /// </summary>
    [AddComponentMenu("The Empty Room/Story Enemy Director")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshSurface))]
    public class StoryEnemyDirector : MonoBehaviour
    {
        enum FloorPhase
        {
            Pending,
            Window,
            Cooldown
        }

        sealed class FloorRuntime
        {
            public FloorPhase phase = FloorPhase.Pending;
            public float phaseTimeLeft;
            public float spawnTickLeft;
            public float pollTimer;
        }

        struct Candidate
        {
            public StorySpawnPoint point;
            public float distance;
            public Vector3 navPosition;
        }

        public static StoryEnemyDirector Instance { get; private set; }

        [Header("Nguồn")]
        [Tooltip("Tắt EnemySpawner one-shot trên scene singleplay. Scene có EnemySpawnerNetwork thì director tự đứng xuống.")]
        [SerializeField] private bool replaceLegacySpawner = true;
        [SerializeField] private WorldGenerator worldGenerator;

        [Header("Trần")]
        [Min(0)]
        [Tooltip("Số quái ambient còn sống trên một tầng. 0 thì tầng đó không spawn.")]
        [SerializeField] private int maxAliveOnFloor = 4;

        [Min(0)]
        [Tooltip("Trần cộng mọi tầng. 0 nghĩa là không đặt trần toàn map.")]
        [SerializeField] private int maxAliveInWorld;

        [Header("Nhịp")]
        [Min(0f)]
        [SerializeField] private float startDelay = 3f;
        [Min(0.01f)]
        [SerializeField] private float windowDuration = 20f;
        [Min(0.01f)]
        [Tooltip("Khoảng cách giữa hai lần spawn trong một cửa sổ. Không được dài hơn cửa sổ.")]
        [SerializeField] private float spawnInterval = 4f;
        [Min(0f)]
        [SerializeField] private float cooldownDuration = 15f;
        [Min(0.05f)]
        [SerializeField] private float pollInterval = 0.25f;

        [Header("Vị trí")]
        [Min(0f)]
        [SerializeField] private float minDistance = 12f;
        [Min(0f)]
        [SerializeField] private float clearRadius = 2f;
        [Min(0.1f)]
        [SerializeField] private float navSampleRadius = 2f;
        [Min(0.1f)]
        [SerializeField] private float navGraceTime = 1f;
        [Min(0.01f)]
        [Tooltip("Phải trùng floorHeight của WorldGenerator. Đang dùng 5.")]
        [SerializeField] private float floorHeight = 5f;
        [Min(0f)]
        [Tooltip("Dịch ngang quá mức này trong một frame thì coi là teleport và hoãn nhịp spawn.")]
        [SerializeField] private float teleportDistance = 8f;
        [Min(0f)]
        [SerializeField] private float tieSlack = 0.5f;

        [Header("Quái")]
        [SerializeField] private List<AmbientEnemyEntry> enemies = new List<AmbientEnemyEntry>();

        readonly Dictionary<int, FloorRuntime> floors = new Dictionary<int, FloorRuntime>();
        readonly List<AmbientEnemy> ambient = new List<AmbientEnemy>();
        readonly List<StorySpawnPoint> points = new List<StorySpawnPoint>();
        readonly List<Candidate> candidates = new List<Candidate>();
        readonly List<AmbientEnemy> doomed = new List<AmbientEnemy>();
        readonly HashSet<int> rejectedTypes = new HashSet<int>();

        NavMeshSurface navMeshSurface;
        Transform player;
        HealthComponent playerHealth;
        Vector3 lastPlayerPosition;
        bool hasLastPlayerPosition;
        bool booted;
        bool bootStarted;
        bool suppressed;
        bool hardSuspended;
        bool blockLatched;
        bool playerWasDead;
        bool explicitTeleport;
        bool loggedNoPoints;
        bool loggedNoEnemies;
        bool loggedNavReject;
        bool loggedWorldWait;
        Coroutine bootRoutine;

        public float FloorHeight => floorHeight;

        void Awake()
        {
            if (ShouldStandDown())
            {
                suppressed = true;
                enabled = false;
                return;
            }

            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[StoryEnemyDirector] Đã có director khác. Bản này tắt.");
                suppressed = true;
                enabled = false;
                return;
            }

            Instance = this;
            navMeshSurface = GetComponent<NavMeshSurface>();
        }

        void OnEnable()
        {
            if (suppressed)
                return;

            if (replaceLegacySpawner)
                DisableLegacySpawners();

            if (bootStarted && !booted && bootRoutine == null)
                bootRoutine = StartCoroutine(Boot());
        }

        void Start()
        {
            if (suppressed || booted || bootRoutine != null)
                return;

            bootStarted = true;
            bootRoutine = StartCoroutine(Boot());
        }

        void OnDisable()
        {
            if (bootRoutine == null)
                return;

            StopCoroutine(bootRoutine);
            bootRoutine = null;
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        void OnValidate()
        {
            if (maxAliveOnFloor < 0) maxAliveOnFloor = 0;
            if (maxAliveInWorld < 0) maxAliveInWorld = 0;
            if (windowDuration < 0.01f) windowDuration = 0.01f;
            if (spawnInterval < 0.01f) spawnInterval = 0.01f;
            if (spawnInterval > windowDuration) spawnInterval = windowDuration;
            if (cooldownDuration < 0f) cooldownDuration = 0f;
            if (startDelay < 0f) startDelay = 0f;
            if (minDistance < 0f) minDistance = 0f;
            if (clearRadius < 0f) clearRadius = 0f;
            if (navSampleRadius < 0.1f) navSampleRadius = 0.1f;
            if (navGraceTime < 0.1f) navGraceTime = 0.1f;
            if (floorHeight < 0.01f) floorHeight = 5f;
            if (teleportDistance < 0f) teleportDistance = 0f;
            if (tieSlack < 0f) tieSlack = 0f;
            if (pollInterval < 0.05f) pollInterval = 0.05f;

            if (enemies == null)
                return;

            for (int i = 0; i < enemies.Count; i++)
            {
                AmbientEnemyEntry entry = enemies[i];
                if (entry == null)
                    continue;
                if (entry.weight < 0f)
                    entry.weight = 0f;
                if (entry.maxAliveOfThisType < 0)
                    entry.maxAliveOfThisType = 0;
            }
        }

        public void SetHardSuspended(bool suspended)
        {
            if (hardSuspended == suspended)
                return;

            hardSuspended = suspended;
            if (suspended)
                DelayActiveWindow();
        }

        public void NotifyPlayerTeleported()
        {
            explicitTeleport = true;
        }

        public void RegisterPoint(StorySpawnPoint point)
        {
            if (point != null && !points.Contains(point))
                points.Add(point);
        }

        public void UnregisterPoint(StorySpawnPoint point)
        {
            points.Remove(point);
        }

        public void RegisterEnemy(AmbientEnemy enemy)
        {
            if (enemy != null && !ambient.Contains(enemy))
                ambient.Add(enemy);
        }

        public void UnregisterEnemy(AmbientEnemy enemy)
        {
            ambient.Remove(enemy);
        }

        IEnumerator Boot()
        {
            yield return null;

            if (ShouldStandDown())
            {
                StandDown();
                yield break;
            }

            if (worldGenerator == null)
                worldGenerator = FindFirstObjectByType<WorldGenerator>();

            while (worldGenerator == null || worldGenerator.World == null || !worldGenerator.IsReady)
            {
                if (ShouldStandDown())
                {
                    StandDown();
                    yield break;
                }

                if (worldGenerator == null)
                    worldGenerator = FindFirstObjectByType<WorldGenerator>();

                if (worldGenerator == null && !loggedWorldWait)
                {
                    loggedWorldWait = true;
                    Debug.LogWarning("[StoryEnemyDirector] Chưa thấy WorldGenerator. Spawn chờ map dựng xong.");
                }

                yield return null;
            }

            yield return new WaitForFixedUpdate();

            if (navMeshSurface == null)
                navMeshSurface = GetComponent<NavMeshSurface>();

            navMeshSurface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            navMeshSurface.BuildNavMesh();

            if (navMeshSurface.navMeshData == null)
            {
                Debug.LogError("[StoryEnemyDirector] Bake NavMesh thất bại. Spawn ambient dừng.");
                yield break;
            }

            AdoptEnemyTableIfEmpty();
            RescanPoints();

            bool announcedPlayerWait = false;
            while (!TryBindPlayer())
            {
                if (!announcedPlayerWait)
                {
                    announcedPlayerWait = true;
                    Debug.LogWarning("[StoryEnemyDirector] Chưa thấy người chơi tag Player.");
                }

                yield return null;
            }

            if (startDelay > 0f)
                yield return new WaitForSeconds(startDelay);

            while (!TryBindPlayer())
                yield return null;

            lastPlayerPosition = player.position;
            hasLastPlayerPosition = true;
            explicitTeleport = false;
            booted = true;
            Debug.Log("[StoryEnemyDirector] Sẵn sàng. Trần mỗi tầng = " + maxAliveOnFloor + ".");
        }

        void Update()
        {
            if (!booted)
                return;

            SweepInvalid();

            if (player == null)
            {
                hasLastPlayerPosition = false;
                if (!TryBindPlayer())
                {
                    ApplyHold();
                    return;
                }
            }

            int floorIndex = FloorOf(player.position);
            bool dead = playerHealth != null && playerHealth.IsDead;
            if (dead)
            {
                if (!playerWasDead)
                {
                    playerWasDead = true;
                    BeginCooldown(GetFloor(floorIndex), floorIndex, "người chơi chết");
                }

                ApplyHold();
                return;
            }

            playerWasDead = false;

            bool blocked = hardSuspended || PlayerInteractionLock.IsBusy;
            if (blocked)
            {
                if (!blockLatched)
                {
                    blockLatched = true;
                    DelayActiveWindow();
                }

                ApplyHold();
                return;
            }

            blockLatched = false;
            DetectTeleport(floorIndex);
            TickFloor(GetFloor(floorIndex), floorIndex, Time.deltaTime);
            ApplyHold();
        }

        void DetectTeleport(int floorIndex)
        {
            if (!hasLastPlayerPosition)
            {
                lastPlayerPosition = player.position;
                hasLastPlayerPosition = true;
                return;
            }

            Vector3 delta = player.position - lastPlayerPosition;
            delta.y = 0f;
            bool movedFar = teleportDistance > 0f
                && delta.sqrMagnitude >= teleportDistance * teleportDistance;
            lastPlayerPosition = player.position;

            if (!movedFar && !explicitTeleport)
                return;

            explicitTeleport = false;
            FloorRuntime floor = GetFloor(floorIndex);
            if (floor.phase == FloorPhase.Window)
                floor.spawnTickLeft = spawnInterval;
        }

        void TickFloor(FloorRuntime floor, int floorIndex, float dt)
        {
            switch (floor.phase)
            {
                case FloorPhase.Pending:
                    floor.pollTimer -= dt;
                    if (floor.pollTimer > 0f)
                        return;
                    floor.pollTimer = pollInterval;
                    if (CanSpawnOn(floorIndex))
                        BeginWindow(floor, floorIndex);
                    return;

                case FloorPhase.Cooldown:
                    floor.phaseTimeLeft -= dt;
                    if (floor.phaseTimeLeft <= 0f)
                    {
                        floor.phase = FloorPhase.Pending;
                        floor.pollTimer = 0f;
                        Debug.Log("[StoryEnemyDirector] Hết nghỉ tầng " + floorIndex + ". Sống " + CountFloor(floorIndex) + "/" + maxAliveOnFloor + ".");
                    }
                    return;

                default:
                    TickWindow(floor, floorIndex, dt);
                    return;
            }
        }

        void TickWindow(FloorRuntime floor, int floorIndex, float dt)
        {
            if (!CanSpawnOn(floorIndex))
            {
                BeginCooldown(floor, floorIndex, "đủ trần");
                return;
            }

            floor.phaseTimeLeft -= dt;
            floor.spawnTickLeft -= dt;

            if (floor.spawnTickLeft <= 0f)
            {
                TrySpawn(floorIndex);
                floor.spawnTickLeft += spawnInterval;
                if (floor.spawnTickLeft <= 0f)
                    floor.spawnTickLeft = spawnInterval;

                if (!CanSpawnOn(floorIndex))
                {
                    BeginCooldown(floor, floorIndex, "đủ trần sau nhịp spawn");
                    return;
                }
            }

            if (floor.phaseTimeLeft <= 0f)
                BeginCooldown(floor, floorIndex, "hết thời lượng cửa sổ");
        }

        void BeginWindow(FloorRuntime floor, int floorIndex)
        {
            floor.phase = FloorPhase.Window;
            floor.phaseTimeLeft = windowDuration;
            floor.spawnTickLeft = spawnInterval;
            Debug.Log("[StoryEnemyDirector] Mở cửa sổ spawn tầng " + floorIndex
                + ". Sống " + CountFloor(floorIndex) + "/" + maxAliveOnFloor
                + ", đợt " + windowDuration + "s, nhịp " + spawnInterval + "s.");
        }

        void BeginCooldown(FloorRuntime floor, int floorIndex, string reason)
        {
            floor.phase = FloorPhase.Cooldown;
            floor.phaseTimeLeft = cooldownDuration;
            Debug.Log("[StoryEnemyDirector] Nghỉ spawn tầng " + floorIndex
                + " trong " + cooldownDuration + "s. Lý do: " + reason
                + ". Sống " + CountFloor(floorIndex) + "/" + maxAliveOnFloor + ".");
        }

        void DelayActiveWindow()
        {
            if (!booted || player == null)
                return;

            int floorIndex = FloorOf(player.position);
            FloorRuntime floor = GetFloor(floorIndex);
            if (floor.phase != FloorPhase.Window)
                return;

            floor.spawnTickLeft = spawnInterval;
            Debug.Log("[StoryEnemyDirector] Hoãn nhịp spawn tầng " + floorIndex + ".");
        }

        bool CanSpawnOn(int floorIndex)
        {
            if (maxAliveOnFloor <= 0)
                return false;
            if (CountFloor(floorIndex) >= maxAliveOnFloor)
                return false;
            if (maxAliveInWorld > 0 && CountAll() >= maxAliveInWorld)
                return false;
            return true;
        }

        bool TrySpawn(int floorIndex)
        {
            if (player == null)
                return false;

            if (enemies == null || enemies.Count == 0)
            {
                if (!loggedNoEnemies)
                {
                    loggedNoEnemies = true;
                    Debug.LogWarning("[StoryEnemyDirector] Chưa có prefab quái trong bảng spawn.");
                }

                return false;
            }

            StorySpawnPoint point = SelectPoint(floorIndex, player.position, out Vector3 navPosition);
            if (point == null)
            {
                LogSpawnSkipped(floorIndex, "không có điểm hợp lệ");
                return false;
            }

            float distance = HorizontalDistance(point.transform.position, player.position);
            if (distance < minDistance)
            {
                LogSpawnSkipped(floorIndex, "điểm đã gần người chơi (" + distance.ToString("0.0") + "m)");
                return false;
            }
            if (!TrySample(point.transform.position, out navPosition))
            {
                LogSpawnSkipped(floorIndex, "điểm lệch NavMesh");
                return false;
            }
            if (clearRadius > 0f && BlockedByEnemy(navPosition, floorIndex))
            {
                LogSpawnSkipped(floorIndex, "điểm đang có quái trong bán kính trống");
                return false;
            }

            int typeIndex = PickType(floorIndex);
            if (typeIndex < 0)
            {
                LogSpawnSkipped(floorIndex, "mọi loại quái đã đầy trần riêng");
                return false;
            }

            AmbientEnemyEntry entry = enemies[typeIndex];
            GameObject enemyObject = Instantiate(entry.prefab, navPosition, point.transform.rotation, transform);
            NavMeshAgent agent = enemyObject.GetComponentInChildren<NavMeshAgent>();
            if (agent != null && agent.isActiveAndEnabled && !agent.isOnNavMesh)
                agent.Warp(navPosition);

            AmbientEnemy membership = enemyObject.GetComponent<AmbientEnemy>();
            if (membership == null)
                membership = enemyObject.AddComponent<AmbientEnemy>();
            membership.Initialize(this, typeIndex);

            string label = string.IsNullOrEmpty(entry.enemyName) ? entry.prefab.name : entry.enemyName;
            Debug.Log("[StoryEnemyDirector] Spawn " + label
                + " tầng " + floorIndex
                + " tại " + point.name
                + ", cách người chơi " + distance.ToString("0.0") + "m"
                + ". Sống " + CountFloor(floorIndex) + "/" + maxAliveOnFloor + ".");
            return true;
        }

        static void LogSpawnSkipped(int floorIndex, string reason)
        {
            Debug.Log("[StoryEnemyDirector] Bỏ nhịp spawn tầng " + floorIndex + ". Lý do: " + reason + ".");
        }

        StorySpawnPoint SelectPoint(int floorIndex, Vector3 playerPosition, out Vector3 navPosition)
        {
            navPosition = playerPosition;
            candidates.Clear();
            float best = -1f;

            for (int i = points.Count - 1; i >= 0; i--)
            {
                StorySpawnPoint point = points[i];
                if (point == null)
                {
                    points.RemoveAt(i);
                    continue;
                }

                if (!point.IsUsable || point.ResolveFloor(floorHeight) != floorIndex)
                    continue;

                float distance = HorizontalDistance(point.transform.position, playerPosition);
                if (distance < minDistance)
                    continue;
                if (!TrySample(point.transform.position, out Vector3 sampled))
                    continue;
                if (clearRadius > 0f && BlockedByEnemy(sampled, floorIndex))
                    continue;

                candidates.Add(new Candidate
                {
                    point = point,
                    distance = distance,
                    navPosition = sampled
                });

                if (distance > best)
                    best = distance;
            }

            if (candidates.Count == 0)
            {
                if (points.Count == 0 && !loggedNoPoints)
                {
                    loggedNoPoints = true;
                    Debug.LogWarning("[StoryEnemyDirector] Chưa có StorySpawnPoint nào đang bật. Cửa sổ spawn sẽ không đẻ quái.");
                }

                return null;
            }

            int tieCount = 0;
            float cutoff = best - tieSlack;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i].distance < cutoff)
                    continue;
                candidates[tieCount] = candidates[i];
                tieCount++;
            }

            Candidate chosen = candidates[Random.Range(0, tieCount)];
            navPosition = chosen.navPosition;
            return chosen.point;
        }

        int PickType(int floorIndex)
        {
            float total = 0f;
            for (int i = 0; i < enemies.Count; i++)
            {
                if (!TypeUsable(i, floorIndex))
                    continue;
                total += enemies[i].weight;
            }

            if (total <= 0f)
                return -1;

            float roll = Random.Range(0f, total);
            for (int i = 0; i < enemies.Count; i++)
            {
                if (!TypeUsable(i, floorIndex))
                    continue;
                roll -= enemies[i].weight;
                if (roll <= 0f)
                    return i;
            }

            return -1;
        }

        bool TypeUsable(int index, int floorIndex)
        {
            if (rejectedTypes.Contains(index))
                return false;

            AmbientEnemyEntry entry = enemies[index];
            if (entry == null || entry.prefab == null || entry.weight <= 0f)
                return false;

            if (entry.prefab.GetComponentInChildren<NavMeshAgent>(true) == null
                || entry.prefab.GetComponentInChildren<HealthComponent>(true) == null)
            {
                rejectedTypes.Add(index);
                Debug.LogWarning("[StoryEnemyDirector] Prefab " + entry.prefab.name + " thiếu NavMeshAgent hoặc HealthComponent. Bỏ loại này.");
                return false;
            }

            if (entry.maxAliveOfThisType > 0 && CountType(floorIndex, index) >= entry.maxAliveOfThisType)
                return false;

            return true;
        }

        bool TrySample(Vector3 position, out Vector3 sampled)
        {
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas))
            {
                sampled = hit.position;
                return true;
            }

            sampled = position;
            return false;
        }

        bool BlockedByEnemy(Vector3 position, int floorIndex)
        {
            float radius = clearRadius * clearRadius;
            for (int i = 0; i < ambient.Count; i++)
            {
                AmbientEnemy enemy = ambient[i];
                if (!Counts(enemy, floorIndex))
                    continue;

                Vector3 delta = enemy.transform.position - position;
                delta.y = 0f;
                if (delta.sqrMagnitude <= radius)
                    return true;
            }

            return false;
        }

        void SweepInvalid()
        {
            doomed.Clear();
            for (int i = ambient.Count - 1; i >= 0; i--)
            {
                AmbientEnemy enemy = ambient[i];
                if (enemy == null)
                {
                    ambient.RemoveAt(i);
                    continue;
                }

                if (enemy.IsDead)
                {
                    enemy.Release();
                    ambient.RemoveAt(i);
                    continue;
                }

                if (enemy.IsPastNavGrace(navGraceTime))
                    doomed.Add(enemy);
            }

            for (int i = 0; i < doomed.Count; i++)
            {
                if (doomed[i] == null)
                    continue;

                if (!loggedNavReject)
                {
                    loggedNavReject = true;
                    Debug.LogWarning("[StoryEnemyDirector] Có quái ambient không lên NavMesh và đã bị hủy. Kiểm tra điểm spawn.");
                }

                Destroy(doomed[i].gameObject);
            }
        }

        void ApplyHold()
        {
            int floorIndex = player != null ? FloorOf(player.position) : int.MinValue;
            for (int i = 0; i < ambient.Count; i++)
            {
                AmbientEnemy enemy = ambient[i];
                if (enemy == null || enemy.IsDead)
                    continue;

                enemy.SetHeld(player == null || enemy.CurrentFloor != floorIndex);
            }
        }

        int CountFloor(int floorIndex)
        {
            int total = 0;
            for (int i = 0; i < ambient.Count; i++)
            {
                if (Counts(ambient[i], floorIndex))
                    total++;
            }

            return total;
        }

        int CountAll()
        {
            int total = 0;
            for (int i = 0; i < ambient.Count; i++)
            {
                if (CountsAnywhere(ambient[i]))
                    total++;
            }

            return total;
        }

        int CountType(int floorIndex, int typeIndex)
        {
            int total = 0;
            for (int i = 0; i < ambient.Count; i++)
            {
                AmbientEnemy enemy = ambient[i];
                if (enemy != null && enemy.TypeIndex == typeIndex && Counts(enemy, floorIndex))
                    total++;
            }

            return total;
        }

        bool Counts(AmbientEnemy enemy, int floorIndex)
        {
            return CountsAnywhere(enemy) && enemy.CurrentFloor == floorIndex;
        }

        bool CountsAnywhere(AmbientEnemy enemy)
        {
            if (enemy == null || !enemy.gameObject.activeInHierarchy || enemy.IsDead)
                return false;
            if (enemy.IsOnNavMesh)
                return true;
            return !enemy.IsPastNavGrace(navGraceTime);
        }

        FloorRuntime GetFloor(int floorIndex)
        {
            if (!floors.TryGetValue(floorIndex, out FloorRuntime floor))
            {
                floor = new FloorRuntime();
                floors.Add(floorIndex, floor);
            }

            return floor;
        }

        int FloorOf(Vector3 position)
        {
            float height = floorHeight > 0.01f ? floorHeight : 5f;
            return Mathf.RoundToInt(position.y / height);
        }

        bool TryBindPlayer()
        {
            if (player != null)
                return true;

            GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
            if (playerObject == null)
                return false;

            player = playerObject.transform;
            playerHealth = playerObject.GetComponent<HealthComponent>();
            if (playerHealth == null)
                playerHealth = playerObject.GetComponentInChildren<HealthComponent>();
            return true;
        }

        void RescanPoints()
        {
            StorySpawnPoint[] found = FindObjectsByType<StorySpawnPoint>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            for (int i = 0; i < found.Length; i++)
                RegisterPoint(found[i]);
        }

        void AdoptEnemyTableIfEmpty()
        {
            if (enemies != null && enemies.Count > 0)
                return;

            EnemySpawner spawner = GetComponent<EnemySpawner>();
            if (spawner == null)
                return;

            FieldInfo field = typeof(EnemySpawner).GetField(
                "enemiesToSpawn",
                BindingFlags.NonPublic | BindingFlags.Instance);
            List<EnemySpawnConfig> configs = field != null
                ? field.GetValue(spawner) as List<EnemySpawnConfig>
                : null;
            if (configs == null)
                return;

            enemies = new List<AmbientEnemyEntry>();
            for (int i = 0; i < configs.Count; i++)
            {
                EnemySpawnConfig config = configs[i];
                if (config.enemyPrefab == null || config.spawnCount <= 0)
                    continue;

                enemies.Add(new AmbientEnemyEntry
                {
                    enemyName = config.enemyName,
                    prefab = config.enemyPrefab,
                    weight = config.spawnCount,
                    maxAliveOfThisType = config.spawnCount
                });
            }
        }

        void DisableLegacySpawners()
        {
            EnemySpawner[] spawners = FindObjectsByType<EnemySpawner>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            for (int i = 0; i < spawners.Length; i++)
            {
                if (spawners[i] != null)
                    spawners[i].enabled = false;
            }
        }

        void RestoreLegacySpawners()
        {
            EnemySpawner[] spawners = FindObjectsByType<EnemySpawner>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            for (int i = 0; i < spawners.Length; i++)
            {
                if (spawners[i] != null)
                    spawners[i].enabled = true;
            }
        }

        void StandDown()
        {
            suppressed = true;
            if (!NetworkSpawnerPresent())
                RestoreLegacySpawners();
            enabled = false;
        }

        static bool ShouldStandDown()
        {
            return InNetworkSession() || NetworkSpawnerPresent();
        }

        static bool InNetworkSession()
        {
            return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        }

        static bool NetworkSpawnerPresent()
        {
            EnemySpawnerNetwork[] nets = FindObjectsByType<EnemySpawnerNetwork>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            for (int i = 0; i < nets.Length; i++)
            {
                if (nets[i] != null && nets[i].enabled && nets[i].gameObject.activeInHierarchy)
                    return true;
            }

            return false;
        }

        void OnDrawGizmosSelected()
        {
            if (!Application.isPlaying || player == null)
                return;

            Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.85f);
            DrawCircle(player.position, minDistance);

            int floorIndex = FloorOf(player.position);
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.8f);
            for (int i = 0; i < points.Count; i++)
            {
                StorySpawnPoint point = points[i];
                if (point == null || !point.IsUsable || point.ResolveFloor(floorHeight) != floorIndex)
                    continue;
                Gizmos.DrawLine(player.position, point.transform.position);
            }
        }

        static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static void DrawCircle(Vector3 center, float radius)
        {
            const int segments = 32;
            Vector3 previous = center + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                Vector3 next = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}
