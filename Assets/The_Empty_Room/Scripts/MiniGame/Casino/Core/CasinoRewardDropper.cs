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

        [Header("Hiệu ứng rơi vật lý")]
        [Tooltip("Thời gian chờ giữa mỗi lần rơi từng món (tạo cảm giác đồ rơi lộc cộc)")]
        [SerializeField] private float delayBetweenItems = 0.18f;

        [Tooltip("Lực bật nảy ngẫu nhiên khi rơi ra khỏi khay")]
        [SerializeField] private Vector3 popForce = new Vector3(0f, 1.2f, 0.4f);

        [Tooltip("Độ ngẫu nhiên của lực bật")]
        [SerializeField] private float forceVariance = 0.3f;

        public BoxCollider DropAreaCollider => dropAreaCollider;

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
            if (itemPrefab == null || dropAreaCollider == null)
                return;

            StartCoroutine(DropRoutine(itemPrefab, amount, seed, true));
        }

        private IEnumerator DropRoutine(GameObject itemPrefab, int amount, int seed, bool spawnNetworkObject = false)
        {
            Bounds bounds = dropAreaCollider.bounds;
            System.Random rng = seed >= 0 ? new System.Random(seed) : null;

            for (int i = 0; i < amount; i++)
            {
                float rx = rng != null ? (float)rng.NextDouble() : Random.value;
                float rz = rng != null ? (float)rng.NextDouble() : Random.value;

                // Chọn vị trí ngẫu nhiên trong khoảng nửa trên của khay
                Vector3 spawnPos = new Vector3(
                    Mathf.Lerp(bounds.min.x + 0.05f, bounds.max.x - 0.05f, rx),
                    bounds.max.y - 0.02f,
                    Mathf.Lerp(bounds.min.z + 0.05f, bounds.max.z - 0.05f, rz)
                );

                Quaternion randomRot = Quaternion.Euler(
                    (rng != null ? (float)rng.NextDouble() : Random.value) * 360f,
                    (rng != null ? (float)rng.NextDouble() : Random.value) * 360f,
                    (rng != null ? (float)rng.NextDouble() : Random.value) * 360f
                );
                GameObject spawned = Instantiate(itemPrefab, spawnPos, randomRot);

                Vector3 force = popForce;
                Vector3 torqueDir = Vector3.up;

                // Thêm lực vật lý nếu item có Rigidbody
                if (spawned.TryGetComponent<Rigidbody>(out var rb))
                {
                    float fx = rng != null ? (float)(rng.NextDouble() * 2.0 - 1.0) * forceVariance : Random.Range(-forceVariance, forceVariance);
                    float fy = rng != null ? (float)rng.NextDouble() * forceVariance : Random.Range(0f, forceVariance);
                    float fz = rng != null ? (float)(rng.NextDouble() * 2.0 - 1.0) * forceVariance : Random.Range(-forceVariance, forceVariance);
                    force = popForce + new Vector3(fx, fy, fz);
                    rb.AddForce(force, ForceMode.Impulse);

                    torqueDir = rng != null
                        ? new Vector3(
                            (float)(rng.NextDouble() * 2.0 - 1.0),
                            (float)(rng.NextDouble() * 2.0 - 1.0),
                            (float)(rng.NextDouble() * 2.0 - 1.0)
                        ).normalized
                        : Random.insideUnitSphere;
                    rb.AddTorque(torqueDir * 2f, ForceMode.Impulse);
                }

                if (spawnNetworkObject)
                {
                    if (spawned.TryGetComponent<NetworkObject>(out var netObj))
                    {
                        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                        {
                            netObj.Spawn(true);
                            if (spawned.TryGetComponent<TER.Items.ThrowableBomb>(out var tb))
                            {
                                tb.SyncDropPhysicsClientRpc(spawnPos, force, torqueDir * 2f);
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
    }
}

