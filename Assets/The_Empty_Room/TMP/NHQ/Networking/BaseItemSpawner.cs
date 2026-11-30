using UnityEngine;
using Unity.Netcode;

namespace TER.Environment
{
    public class BaseItemSpawner : NetworkBehaviour
    {
        [Header("Prefabs (ItemPickup Prefab chuẩn, không cần NetworkObject)")]
        [SerializeField] private GameObject flashlightPrefab;
        [SerializeField] private GameObject radarPrefab;
        [SerializeField] private GameObject potionPrefab;
        [SerializeField] private GameObject medkitPrefab;

        [Header("Số lượng Spawn (Theo GDD Mục 2)")]
        [SerializeField] private int flashlightCount = 4;
        [SerializeField] private int radarCount = 4;
        [SerializeField] private int potionCount = 12;
        [SerializeField] private int medkitCount = 4;

        [Header("Vị trí rải đồ")]
        [Tooltip("Tâm khu vực Base. Nếu để trống sẽ lấy vị trí của chính GameObject này")]
        [SerializeField] private Transform spawnCenter;
        [SerializeField] private float scatterRadius = 3f;

        private bool hasSpawned = false;

        /// <summary>
        /// Spawn đồng bộ theo Seed trên cả Host và Client (tương thích hoàn toàn với PlayerNetworkSync.RequestPickupItem).
        /// </summary>
        public void SpawnAtBaseDeterministic(int mapSeed)
        {
            if (hasSpawned) return;
            hasSpawned = true;

            if (spawnCenter == null) spawnCenter = transform;

            Random.State previousState = Random.state;
            Random.InitState(mapSeed + 7777);

            SpawnItems(flashlightPrefab, flashlightCount);
            SpawnItems(radarPrefab, radarCount);
            SpawnItems(potionPrefab, potionCount);
            SpawnItems(medkitPrefab, medkitCount);

            Random.state = previousState;
            Debug.Log("<color=green>[BaseItemSpawner] Đã rải đồng bộ bộ trang bị khởi đầu tại Base (4 Bộ + 12 Potion + 4 Medkit)!</color>");
        }

        private void SpawnItems(GameObject prefab, int count)
        {
            if (prefab == null) return;

            bool isNetPrefab = prefab.GetComponent<NetworkObject>() != null;
            bool skipClientNetSpawn = isNetPrefab &&
                NetworkManager.Singleton != null &&
                NetworkManager.Singleton.IsListening &&
                !NetworkManager.Singleton.IsServer;

            for (int i = 0; i < count; i++)
            {
                // Always advance RNG identically on Server and Clients so subsequent non-networked prefabs stay synced.
                Vector2 randomCircle = Random.insideUnitCircle * scatterRadius;
                if (skipClientNetSpawn) continue;

                Vector3 spawnPos = spawnCenter.position + new Vector3(randomCircle.x, 0.35f, randomCircle.y);

                GameObject item = Instantiate(prefab, spawnPos, prefab.transform.rotation);

                if (isNetPrefab && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                {
                    var no = item.GetComponent<NetworkObject>();
                    if (no != null) no.Spawn(true);
                }

                var pickup = item.GetComponent<TER.Items.ItemPickup>();
                if (pickup != null)
                {
                    var allHeld = FindObjectsByType<TER.TDKHOA.Items.HeldItemController>(FindObjectsSortMode.None);
                    for (int h = 0; h < allHeld.Length; h++)
                    {
                        allHeld[h]?.RegisterTemplate(pickup);
                    }
                }
            }
        }
    }
}
