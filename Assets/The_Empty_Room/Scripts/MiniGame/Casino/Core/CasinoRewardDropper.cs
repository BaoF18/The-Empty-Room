using System.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TER.MiniGame.Casino
{
    /// <summary>
    /// Chịu trách nhiệm nhả các vật phẩm 3D vào khay nhận của máy Casino.
    /// Tự động lấy ngẫu nhiên vị trí trong BoxCollider đã chỉ định để vật phẩm rơi tự nhiên.
    /// </summary>
    public class CasinoRewardDropper : MonoBehaviour
    {
        [Header("Vùng khay nhả đồ")]
        [Tooltip("BoxCollider của Empty GameObject làm khay nhận đồ của máy Casino")]
        [SerializeField] private BoxCollider dropAreaCollider;

        [Header("Thời gian xuất hiện")]
        [Tooltip("Thời gian chờ giữa mỗi lần xuất hiện từng món")]
        [SerializeField] private float delayBetweenItems = 0.18f;

        [Header("Phân bố vị trí trong khay (Chống dồn cục)")]
        [Tooltip("Khoảng lề an toàn tính từ mép trong của BoxCollider để vật phẩm không rơi ra ngoài khay")]
        [SerializeField] private float edgePadding = 0.05f;

        [Tooltip("Khoảng cách tối thiểu mong muốn giữa các vật phẩm trong cùng một khay")]
        [SerializeField] private float minItemSpacing = 0.25f;

        [Tooltip("Độ lệch xuống từ mặt trên của BoxCollider khi spawn")]
        [SerializeField] private float spawnHeightOffset = 0.02f;

        [Tooltip("Số lần thử tìm điểm có khoảng cách tốt nhất trong phạm vi khay")]
        [SerializeField] private int positionSampleAttempts = 16;

        private readonly System.Collections.Generic.List<Transform> activeSpawnedItems = new System.Collections.Generic.List<Transform>();

        public BoxCollider DropAreaCollider => dropAreaCollider;

        /// <summary>
        /// Assigns the spawn-zone BoxCollider for this tray and optionally marks it as a trigger
        /// so spawned Rigidbody items settle cleanly onto the solid tray bottom without ejection.
        /// </summary>
        public void ConfigureDropArea(BoxCollider areaCollider, bool makeTrigger = true)
        {
            if (areaCollider == null)
                return;

            dropAreaCollider = areaCollider;
            if (makeTrigger)
            {
                dropAreaCollider.isTrigger = true;
            }
        }

        private void Awake()
        {
            if (dropAreaCollider == null)
            {
                dropAreaCollider = GetComponent<BoxCollider>();
            }
        }

        private void Reset()
        {
            if (dropAreaCollider == null)
            {
                dropAreaCollider = GetComponent<BoxCollider>();
            }
        }

        /// <summary>
        /// Kích hoạt chuỗi rơi vật phẩm 3D vào khay.
        /// </summary>
        /// <param name="itemPrefab">Prefab vật phẩm cần nhả</param>
        /// <param name="amount">Số lượng cần nhả (3 hoặc 5)</param>
        public void DropRewardItems(GameObject itemPrefab, int amount)
        {
            if (itemPrefab == null)
            {
                Debug.LogWarning("[CasinoRewardDropper] Prefab vật phẩm rỗng! Hãy gán Prefab 3D vào SymbolDefinition.");
                return;
            }

            if (dropAreaCollider == null)
            {
                Debug.LogWarning("[CasinoRewardDropper] Chưa gán BoxCollider khay đựng đồ!");
                return;
            }

            StartCoroutine(DropRoutine(itemPrefab, amount, -1, false));
        }

        public void DropRewardItemsDeterministic(GameObject itemPrefab, int amount, int seed)
        {
            if (itemPrefab == null || dropAreaCollider == null)
                return;

            StartCoroutine(DropRoutine(itemPrefab, amount, seed, false));
        }

        public void DropRewardNetworked(GameObject itemPrefab, int amount, int seed)
        {
            if (dropAreaCollider == null)
                dropAreaCollider = GetComponent<BoxCollider>();

            if (itemPrefab == null || dropAreaCollider == null)
                return;

            StartCoroutine(DropRoutine(itemPrefab, amount, seed, true));
        }

        private IEnumerator DropRoutine(GameObject itemPrefab, int amount, int seed, bool spawnNetworkObject = false)
        {
            Bounds bounds = dropAreaCollider.bounds;
            System.Random rng = seed >= 0 ? new System.Random(seed) : null;

            // Remove destroyed or picked-up items before computing free space in the tray.
            activeSpawnedItems.RemoveAll(t => t == null || !t.gameObject.activeInHierarchy);

            var occupiedPositions = new System.Collections.Generic.List<Vector3>(activeSpawnedItems.Count + amount);
            for (int k = 0; k < activeSpawnedItems.Count; k++)
            {
                occupiedPositions.Add(activeSpawnedItems[k].position);
            }

            for (int i = 0; i < amount; i++)
            {
                Vector3 spawnPos = GetSpacedSpawnPosition(bounds, occupiedPositions, rng);
                occupiedPositions.Add(spawnPos);

                Quaternion randomRot = Quaternion.Euler(
                    (rng != null ? (float)rng.NextDouble() : Random.value) * 360f,
                    (rng != null ? (float)rng.NextDouble() : Random.value) * 360f,
                    (rng != null ? (float)rng.NextDouble() : Random.value) * 360f
                );
                GameObject spawned = Instantiate(itemPrefab, spawnPos, randomRot);
                activeSpawnedItems.Add(spawned.transform);

                if (spawnNetworkObject)
                {
                    if (spawned.TryGetComponent<NetworkObject>(out var netObj))
                    {
                        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                        {
                            netObj.Spawn(true);

                            if (spawned.TryGetComponent<TER.Items.Network.NetworkItemSync>(out var itemSync))
                            {
                                itemSync.SetLifecycleOnServer(TER.Items.Network.NetworkItemLifecycle.FloorPickup);
                            }

                            if (spawned.TryGetComponent<Rigidbody>(out var rb))
                            {
                                rb.isKinematic = false;
                                rb.linearVelocity = Vector3.zero;
                                rb.angularVelocity = Vector3.zero;
                            }
                        }
                    }
                }

                var pickup = spawned.GetComponent<TER.Items.ItemPickup>();
                if (pickup != null)
                {
                    var allHeld = FindObjectsByType<TER.TDKHOA.Items.HeldItemController>(FindObjectsSortMode.None);
                    for (int h = 0; h < allHeld.Length; h++)
                        allHeld[h]?.RegisterTemplate(pickup);
                }

                if (i < amount - 1 && delayBetweenItems > 0f)
                {
                    yield return new WaitForSeconds(delayBetweenItems);
                }
            }
        }

        private Vector3 GetSpacedSpawnPosition(
            Bounds bounds,
            System.Collections.Generic.List<Vector3> occupiedPositions,
            System.Random rng)
        {
            float padX = Mathf.Min(Mathf.Max(0f, edgePadding), bounds.extents.x * 0.45f);
            float padZ = Mathf.Min(Mathf.Max(0f, edgePadding), bounds.extents.z * 0.45f);

            float minX = bounds.min.x + padX;
            float maxX = bounds.max.x - padX;
            float minZ = bounds.min.z + padZ;
            float maxZ = bounds.max.z - padZ;
            float spawnY = Mathf.Clamp(bounds.max.y - spawnHeightOffset, bounds.min.y, bounds.max.y);

            int attempts = Mathf.Max(1, positionSampleAttempts);
            float minSpacingSq = minItemSpacing * minItemSpacing;

            Vector3 bestCandidate = Vector3.zero;
            float bestMinDistSq = -1f;

            for (int attempt = 0; attempt < attempts; attempt++)
            {
                float rx = rng != null ? (float)rng.NextDouble() : Random.value;
                float rz = rng != null ? (float)rng.NextDouble() : Random.value;

                Vector3 candidate = new Vector3(
                    Mathf.Lerp(minX, maxX, rx),
                    spawnY,
                    Mathf.Lerp(minZ, maxZ, rz)
                );

                if (occupiedPositions == null || occupiedPositions.Count == 0)
                {
                    return candidate;
                }

                float nearestDistSq = float.MaxValue;
                for (int j = 0; j < occupiedPositions.Count; j++)
                {
                    float dx = candidate.x - occupiedPositions[j].x;
                    float dz = candidate.z - occupiedPositions[j].z;
                    float distSq = dx * dx + dz * dz;
                    if (distSq < nearestDistSq)
                    {
                        nearestDistSq = distSq;
                    }
                }

                if (nearestDistSq >= minSpacingSq)
                {
                    return candidate;
                }

                if (nearestDistSq > bestMinDistSq)
                {
                    bestMinDistSq = nearestDistSq;
                    bestCandidate = candidate;
                }
            }

            return bestCandidate;
        }
    }
}

