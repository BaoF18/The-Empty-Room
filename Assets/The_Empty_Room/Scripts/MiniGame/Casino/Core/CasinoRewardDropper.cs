using System.Collections;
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

            StartCoroutine(DropRoutine(itemPrefab, amount));
        }

        private IEnumerator DropRoutine(GameObject itemPrefab, int amount)
        {
            Bounds bounds = dropAreaCollider.bounds;

            for (int i = 0; i < amount; i++)
            {
                // Chọn vị trí ngẫu nhiên trong khoảng nửa trên của khay
                Vector3 spawnPos = new Vector3(
                    Random.Range(bounds.min.x + 0.05f, bounds.max.x - 0.05f),
                    bounds.max.y - 0.02f,
                    Random.Range(bounds.min.z + 0.05f, bounds.max.z - 0.05f)
                );

                Quaternion randomRot = Random.rotation;
                GameObject spawned = Instantiate(itemPrefab, spawnPos, randomRot);

                // Thêm lực vật lý nếu item có Rigidbody
                if (spawned.TryGetComponent<Rigidbody>(out var rb))
                {
                    Vector3 force = popForce + new Vector3(
                        Random.Range(-forceVariance, forceVariance),
                        Random.Range(0f, forceVariance),
                        Random.Range(-forceVariance, forceVariance)
                    );
                    rb.AddForce(force, ForceMode.Impulse);
                    rb.AddTorque(Random.insideUnitSphere * 2f, ForceMode.Impulse);
                }

                if (i < amount - 1 && delayBetweenItems > 0f)
                {
                    yield return new WaitForSeconds(delayBetweenItems);
                }
            }
        }
    }
}

