using System.Collections;
using Unity.Netcode;
using UnityEngine;
using TER.Player.Visibility;

namespace TER.Generator
{
    [RequireComponent(typeof(NetworkObject))]
    public class MapSyncManager : NetworkBehaviour
    {
        public NetworkVariable<int> networkedSeed = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<int> networkedChunkSize = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<float> networkedLoopChance = new NetworkVariable<float>(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // Phải khai báo sau seed, chunk và loop. Netcode áp biến theo thứ tự này,
        // nên callback của version chạy khi ba giá trị kia đã được gán.
        public NetworkVariable<int> networkedLayoutVersion = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        [Header("Kéo WorldGenerator vào đây")]
        [SerializeField] private WorldGenerator worldGenerator;

        [Header("Tọa độ xuất phát trong Map")]
        [Tooltip("Four standing slots. Index is OwnerClientId % 4. An empty slot uses the center and spacing below.")]
        [SerializeField] private Transform[] playerSpawnPoints = new Transform[4];
        [SerializeField] private Vector3 mapSpawnCenter = new Vector3(5f, 0.1f, 5f);
        [SerializeField] private float spawnSpacing = 1.5f;

        /// <summary>
        /// True only after this client has finished generating map geometry (if procedural),
        /// spawning items, synchronizing doors, positioning players, and leaving lobby state.
        /// </summary>
        public static bool IsMapReady { get; private set; }
        public static event System.Action OnMapReady;

        private bool hasTriggered = false;

        public static void ResetMapReadyState()
        {
            IsMapReady = false;
        }

        private void Awake()
        {
            IsMapReady = false;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                StartCoroutine(HostSetSeedDelay());
            }

            networkedSeed.OnValueChanged += OnLayoutValueChanged;
            networkedChunkSize.OnValueChanged += OnLayoutValueChanged;
            networkedLoopChance.OnValueChanged += OnLoopValueChanged;
            networkedLayoutVersion.OnValueChanged += OnLayoutValueChanged;

            TryStartFromNetwork();
        }

        private IEnumerator HostSetSeedDelay()
        {
            yield return new WaitForSeconds(0.5f);
            TER.Services.FloorRecipe recipe = TER.Services.SessionManager.CurrentRecipe();
            int layoutVersion = recipe.RoundIndex + 1;
            Debug.Log($"[Host Network] Vòng {recipe.RoundIndex + 1}/{recipe.RoundCount} | Seed màn {recipe.FloorSeed} | chunk {recipe.ChunkSize} | loop {recipe.LoopChance:0.00} | version {layoutVersion}");
            networkedChunkSize.Value = recipe.ChunkSize;
            networkedLoopChance.Value = recipe.LoopChance;
            networkedSeed.Value = recipe.FloorSeed;
            networkedLayoutVersion.Value = layoutVersion;
        }

        public override void OnNetworkDespawn()
        {
            networkedSeed.OnValueChanged -= OnLayoutValueChanged;
            networkedChunkSize.OnValueChanged -= OnLayoutValueChanged;
            networkedLoopChance.OnValueChanged -= OnLoopValueChanged;
            networkedLayoutVersion.OnValueChanged -= OnLayoutValueChanged;
        }

        private void OnLayoutValueChanged(int previousValue, int newValue)
        {
            TryStartFromNetwork();
        }

        private void OnLoopValueChanged(float previousValue, float newValue)
        {
            TryStartFromNetwork();
        }

        private void TryStartFromNetwork()
        {
            if (networkedLayoutVersion.Value <= 0)
                return;

            if (networkedSeed.Value <= 0 || networkedChunkSize.Value <= 0)
                return;

            TriggerOnce();
        }

        private void TriggerOnce()
        {
            if (hasTriggered) return;
            hasTriggered = true;

            StartCoroutine(TriggerGenerationRoutine());
        }

        private IEnumerator TriggerGenerationRoutine()
        {
            // 1. Tắt giao diện Sảnh chờ (UI)
            var lobbyUI = FindFirstObjectByType<TER.UI.MultiplayerUIManager>(FindObjectsInactive.Include);
            if (lobbyUI != null)
            {
                lobbyUI.gameObject.SetActive(false);
            }

            int syncedSeed = networkedSeed.Value;
            int syncedChunkSize = networkedChunkSize.Value;
            float syncedLoopChance = networkedLoopChance.Value;
            int syncedVersion = networkedLayoutVersion.Value;
            bool procedural = TER.Services.SessionManager.IsProceduralScene(gameObject.scene.name);

            // 2. Scene procedural mới generate. Scene dựng sẵn giữ map có sẵn.
            if (procedural && worldGenerator != null)
            {
                Debug.Log($"[MapSync] Trước generate: seed {syncedSeed}, chunk {syncedChunkSize}, loop {syncedLoopChance:0.00}, version {syncedVersion}");
                worldGenerator.ApplyLayout(syncedChunkSize, syncedLoopChance);
                worldGenerator.StartGenerationWithSeed(syncedSeed);
            }
            else if (!procedural)
            {
                Debug.Log("[MapSync] Scene dựng sẵn, bỏ qua generate và đồ trên sàn.");
            }

            // Map build finishes in one frame after the generator coroutine starts.
            // Spawn as soon as that geometry exists. The original two-second pause stays
            // in front of the player teleport below.
            float elapsed = 0f;
            const float mapWait = 2f;
            if (procedural && worldGenerator != null)
            {
                while (!worldGenerator.IsReady && elapsed < 10f)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }
            }

            /*

            // Đảm bảo luôn có vùng Base an toàn tuyệt đối quanh mapSpawnCenter (GDD Mục 2)
            if (TER.Combat.BaseSafeZone.ActiveZones.Count == 0)
            {
                GameObject safeObj = new GameObject("Auto_BaseSafeZone");
                safeObj.transform.position = mapSpawnCenter + Vector3.up * 1.5f;
                BoxCollider box = safeObj.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(10f, 4f, 10f);
                safeObj.AddComponent<TER.Combat.BaseSafeZone>();
            }*/

            var itemSpawner = GetComponent<TER.Items.Spawning.MapItemSpawner>();
            if (procedural && itemSpawner != null && worldGenerator != null && worldGenerator.IsReady)
            {
                Physics.SyncTransforms();
                itemSpawner.SpawnItems(worldGenerator, syncedSeed);
            }
            else if (procedural && worldGenerator != null && !worldGenerator.IsReady)
            {
                Debug.LogWarning("[MapSync] Map chưa sẵn sàng sau 10 giây, bỏ qua rải đồ trên sàn.");
            }

            var baseItemSpawner = FindFirstObjectByType<TER.Environment.BaseItemSpawner>();
            if (baseItemSpawner != null)
            {
                baseItemSpawner.SpawnAtBaseDeterministic(syncedSeed);
            }

            // Let every NetworkBehaviour on this object finish OnNetworkSpawn before door state is published.
            yield return null;
            NotifyMoverSyncReady();

            float remainingMapWait = mapWait - elapsed;
            if (remainingMapWait > 0f)
                yield return new WaitForSeconds(remainingMapWait);

            // 3. Chờ 1 giây cho Map xây xong sàn nhà và mạng đồng bộ hết Player(Clone)
            yield return new WaitForSeconds(1.0f);

            // 4. QUÉT TẤT CẢ PLAYER TRONG PHÒNG (CẢ MÌNH LẪN ĐỒNG ĐỘI)
            var allPlayers = PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < allPlayers.Count; i++)
            {
                var playerVis = allPlayers[i];
                if (playerVis == null) continue;

                // Only snap transform directly for the local owned player (or offline); remotes follow netMovement cleanly.
                bool shouldSnapPose = !playerVis.IsSpawned || playerVis.IsOwner;
                if (shouldSnapPose)
                {
                    int playerIndex = playerVis.AssignedSlotIndex;
                    ResolveSpawn(playerIndex, out Vector3 spawnPos, out Quaternion spawnRot);

                    var cc = playerVis.GetComponent<CharacterController>();
                    if (cc != null) cc.enabled = false;

                    playerVis.transform.SetPositionAndRotation(spawnPos, spawnRot);
                    Physics.SyncTransforms();
                }

                // Tắt trạng thái Lobby cho TẤT CẢ nhân vật -> Bật Camera cho mình & Hiện Body cho đồng đội
                playerVis.SetLobbyState(false);
            }

            if (IsServer && TER.SaveSystem.MultiplayerLocalSaveSystem.HasPendingLoad)
            {
                ResolveSpawn(0, out Vector3 hostSpawnPos, out _);
                TER.Networking.MultiplayerMatchSaveCoordinator.TryRestorePendingSaveOnServer(hostSpawnPos);
            }

            // Notify CombatFloorDirector on Server that this machine has finished building map geometry & spawning players.
            float directorWait = 0f;
            while ((TER.Combat.CombatFloorDirector.Instance == null || !TER.Combat.CombatFloorDirector.Instance.IsSpawned) && directorWait < 5f)
            {
                directorWait += Time.deltaTime;
                yield return null;
            }
            if (TER.Combat.CombatFloorDirector.Instance != null && TER.Combat.CombatFloorDirector.Instance.IsSpawned)
            {
                TER.Combat.CombatFloorDirector.Instance.ReportMapReadyServerRpc();
            }

            IsMapReady = true;
            OnMapReady?.Invoke();
            Debug.Log($"<color=green>[MapSyncManager] Đã kích hoạt và đồng bộ điểm xuất phát cho {allPlayers.Count} người chơi!</color>");
        }

        void ResolveSpawn(int slot, out Vector3 position, out Quaternion rotation)
        {
            if (playerSpawnPoints != null && slot >= 0 && slot < playerSpawnPoints.Length)
            {
                Transform point = playerSpawnPoints[slot];
                if (point != null)
                {
                    position = point.position;
                    rotation = point.rotation;
                    return;
                }
            }

            float offsetX = (slot - 1.5f) * spawnSpacing;
            position = mapSpawnCenter + new Vector3(offsetX, 0f, 0f);
            rotation = Quaternion.identity;
        }

        void NotifyMoverSyncReady()
        {
            MoverNetworkSync moverSync = GetComponent<MoverNetworkSync>();
            if (moverSync == null)
            {
                Debug.LogWarning("[MapSync] WorldBuilder is missing MoverNetworkSync, so furniture doors stay local.");
                return;
            }

            moverSync.NotifyMapReady();
        }
    }
}