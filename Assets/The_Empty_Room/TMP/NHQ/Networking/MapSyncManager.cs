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

        [Header("Kéo WorldGenerator vào đây")]
        [SerializeField] private WorldGenerator worldGenerator;

        [Header("Tọa độ xuất phát trong Map")]
        [SerializeField] private Vector3 mapSpawnCenter = new Vector3(5f, 0.1f, 5f);
        [SerializeField] private float spawnSpacing = 1.5f;

        private bool hasTriggered = false;

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                StartCoroutine(HostSetSeedDelay());
            }

            networkedSeed.OnValueChanged += OnLayoutValueChanged;
            networkedChunkSize.OnValueChanged += OnLayoutValueChanged;
            networkedLoopChance.OnValueChanged += OnLoopValueChanged;

            TryStartFromNetwork();
        }

        private IEnumerator HostSetSeedDelay()
        {
            yield return new WaitForSeconds(0.5f);
            TER.Services.FloorRecipe recipe = TER.Services.SessionManager.CurrentRecipe();
            Debug.Log($"[Host Network] Vòng {recipe.RoundIndex + 1}/{recipe.RoundCount} | Seed màn {recipe.FloorSeed} | chunk {recipe.ChunkSize} | loop {recipe.LoopChance:0.00}");
            networkedChunkSize.Value = recipe.ChunkSize;
            networkedLoopChance.Value = recipe.LoopChance;
            networkedSeed.Value = recipe.FloorSeed;
        }

        public override void OnNetworkDespawn()
        {
            networkedSeed.OnValueChanged -= OnLayoutValueChanged;
            networkedChunkSize.OnValueChanged -= OnLayoutValueChanged;
            networkedLoopChance.OnValueChanged -= OnLoopValueChanged;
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
            if (networkedSeed.Value <= 0 || networkedChunkSize.Value <= 0)
                return;

            Debug.Log($"[MapSync] Nhận layout: seed {networkedSeed.Value}, chunk {networkedChunkSize.Value}, loop {networkedLoopChance.Value:0.00}");
            TriggerOnce(networkedSeed.Value);
        }

        private void TriggerOnce(int syncedSeed)
        {
            if (hasTriggered) return;
            hasTriggered = true;

            StartCoroutine(TriggerGenerationRoutine(syncedSeed));
        }

        private IEnumerator TriggerGenerationRoutine(int syncedSeed)
        {
            // 1. Tắt giao diện Sảnh chờ (UI)
            var lobbyUI = FindFirstObjectByType<TER.UI.MultiplayerUIManager>(FindObjectsInactive.Include);
            if (lobbyUI != null)
            {
                lobbyUI.gameObject.SetActive(false);
            }

            bool procedural = TER.Services.SessionManager.IsProceduralScene(gameObject.scene.name);

            // 2. Scene procedural mới generate. Scene dựng sẵn giữ map có sẵn.
            if (procedural && worldGenerator != null)
            {
                worldGenerator.ApplyLayout(networkedChunkSize.Value, networkedLoopChance.Value);
                worldGenerator.StartGenerationWithSeed(syncedSeed);
            }
            else if (!procedural)
            {
                Debug.Log("[MapSync] Scene dựng sẵn, bỏ qua generate và đồ trên sàn.");
            }

            yield return new WaitForSeconds(2.0f);

            var itemSpawner = GetComponent<TER.Items.Spawning.MapItemSpawner>();
            if (procedural && itemSpawner != null && worldGenerator != null)
            {
                itemSpawner.SpawnItems(worldGenerator.World, syncedSeed);
            }

            var baseItemSpawner = FindFirstObjectByType<TER.Environment.BaseItemSpawner>();
            if (baseItemSpawner != null)
            {
                baseItemSpawner.SpawnAtBaseDeterministic(syncedSeed);
            }

            // Đảm bảo luôn có vùng Base an toàn tuyệt đối quanh mapSpawnCenter (GDD Mục 2)
            if (TER.Combat.BaseSafeZone.ActiveZones.Count == 0)
            {
                GameObject safeObj = new GameObject("Auto_BaseSafeZone");
                safeObj.transform.position = mapSpawnCenter + Vector3.up * 1.5f;
                BoxCollider box = safeObj.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(10f, 4f, 10f);
                safeObj.AddComponent<TER.Combat.BaseSafeZone>();
            }

            // 3. Chờ 1 giây cho Map xây xong sàn nhà và mạng đồng bộ hết Player(Clone)
            yield return new WaitForSeconds(1.0f);

            // 4. QUÉT TẤT CẢ PLAYER TRONG PHÒNG (CẢ MÌNH LẪN ĐỒNG ĐỘI)
            var allPlayers = PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < allPlayers.Count; i++)
            {
                var playerVis = allPlayers[i];
                if (playerVis == null) continue;

                // Đưa tất cả nhân vật vào điểm xuất phát của Map (xếp cạnh nhau quanh tọa độ 5, 0.1, 5)
                int playerIndex = (int)(playerVis.OwnerClientId % 4);
                float offsetX = (playerIndex - 1.5f) * spawnSpacing;
                Vector3 spawnPos = mapSpawnCenter + new Vector3(offsetX, 0f, 0f);

                var cc = playerVis.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;

                playerVis.transform.position = spawnPos;
                playerVis.transform.rotation = Quaternion.identity;

                // Tắt trạng thái Lobby cho TẤT CẢ nhân vật -> Bật Camera cho mình & Hiện Body cho đồng đội
                playerVis.SetLobbyState(false);
            }

            Debug.Log($"<color=green>[MapSyncManager] Đã kích hoạt và đồng bộ điểm xuất phát cho {allPlayers.Count} người chơi!</color>");
        }
    }
}