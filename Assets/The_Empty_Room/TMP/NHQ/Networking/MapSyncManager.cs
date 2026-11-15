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

            networkedSeed.OnValueChanged += OnSeedReceived;

            if (networkedSeed.Value > 0)
            {
                TriggerOnce(networkedSeed.Value);
            }
        }

        private IEnumerator HostSetSeedDelay()
        {
            yield return new WaitForSeconds(0.5f);
            Debug.Log($"[Host Network] Bắn Seed qua mạng lúc: {Time.timeAsDouble}s");
            networkedSeed.Value = TER.Services.SessionManager.TargetSeed;
        }

        public override void OnNetworkDespawn()
        {
            networkedSeed.OnValueChanged -= OnSeedReceived;
        }

        private void OnSeedReceived(int previousValue, int newValue)
        {
            if (newValue > 0)
            {
                Debug.Log($"[Client Network] Nhận được Seed từ Host lúc: {Time.timeAsDouble}s");
                TriggerOnce(newValue);
            }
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

            // 2. Ra lệnh tạo Map
            if (worldGenerator != null)
            {
                worldGenerator.StartGenerationWithSeed(syncedSeed);
            }

            yield return new WaitForSeconds(2.0f);

            var itemSpawner = GetComponent<TER.Items.Spawning.MapItemSpawner>();
            if (itemSpawner != null)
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