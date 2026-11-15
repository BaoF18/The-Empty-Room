using System.Collections;
using UnityEngine;

namespace TER.Items
{
    public interface IDamageable
    {
        void TakeDamage(float amount, Vector3 explosionOrigin);
    }

    [RequireComponent(typeof(Rigidbody), typeof(Collider), typeof(AudioSource))]
    public class ThrowableBomb : MonoBehaviour
    {
        [Header("1. Thông số Nổ & Sát thương")]
        [Tooltip("Thời gian đếm ngược tính từ lúc chạm đất (giây)")]
        [SerializeField] private float countdownTime = 3.0f;
        [Tooltip("Bán kính vùng gây sát thương (mét)")]
        [SerializeField] private float damageRadius = 5.0f;
        [Tooltip("Lượng sát thương gây ra")]
        [SerializeField] private float explosionDamage = 100f;
        [Tooltip("Lực đẩy vật lý khi nổ")]
        [SerializeField] private float explosionForce = 500f;
        [Tooltip("Các Layer sẽ nhận sát thương (Enemy, Player, Destructible...)")]
        [SerializeField] private LayerMask damageableLayers = ~0;

        [Header("2. Cấu hình Ném Vật lý")]
        [SerializeField] private float throwForce = 12f;
        [SerializeField] private float upwardForce = 3f;
        [SerializeField] private float rollTorque = 10f;

        [Header("3. Hiệu ứng Hình ảnh (VFX & Đèn báo)")]
        [SerializeField] private GameObject explosionVfxPrefab;
        [SerializeField] private Light indicatorLight;
        [SerializeField] private float vfxDestroyDelay = 2.0f;

        [Header("4. Âm thanh (SFX)")]
        [SerializeField] private AudioClip beepClip;
        [SerializeField] private AudioClip explosionClip;
        [Tooltip("Khoảng nghỉ giữa 2 tiếng bíp lúc mới chạm đất")]
        [SerializeField] private float startBeepInterval = 0.5f;
        [Tooltip("Khoảng nghỉ giữa 2 tiếng bíp sát lúc nổ")]
        [SerializeField] private float minBeepInterval = 0.07f;

        private Rigidbody rb;
        private AudioSource audioSource;
        private bool hasTouchedGround = false;
        private bool hasExploded = false;

        private void Awake()
        {
            rb = GetComponent<Rigidbody>();
            audioSource = GetComponent<AudioSource>();

            // Bật Continuous để ném mạnh không bị xuyên tường/sàn
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            audioSource.spatialBlend = 1.0f; // Âm thanh 3D theo vị trí

            if (indicatorLight != null)
                indicatorLight.enabled = false;
        }

        /// <summary>
        /// Gọi hàm này từ script của Player khi người chơi bấm nút ném bom
        /// </summary>
        public void Throw(Vector3 forwardDirection)
        {
            rb.isKinematic = false;
            Vector3 forceToAdd = forwardDirection.normalized * throwForce + Vector3.up * upwardForce;
            rb.AddForce(forceToAdd, ForceMode.Impulse);

            // Tạo độ xoáy để quả bom lăn tự nhiên khi tiếp đất
            rb.AddTorque(Random.insideUnitSphere * rollTorque, ForceMode.Impulse);
        }

        private void OnCollisionEnter(Collision collision)
        {
            // Bỏ qua nếu đã kích hoạt, đã nổ, hoặc vừa va chạm ngay vào tay Player lúc ném
            if (hasTouchedGround || hasExploded) return;
            if (collision.gameObject.CompareTag("Player")) return;

            hasTouchedGround = true;
            StartCoroutine(CountdownRoutine());
        }

        private IEnumerator CountdownRoutine()
        {
            float elapsed = 0f;
            float nextBeepTime = 0f;

            while (elapsed < countdownTime)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / countdownTime);

                if (elapsed >= nextBeepTime)
                {
                    PlayBeepAndBlink(progress);

                    // Rút ngắn khoảng cách giữa các tiếng bíp khi càng gần lúc nổ
                    float currentInterval = Mathf.Lerp(startBeepInterval, minBeepInterval, progress * progress);
                    nextBeepTime = elapsed + currentInterval;
                }

                yield return null;
            }

            Explode();
        }

        private void PlayBeepAndBlink(float progress)
        {
            if (beepClip != null)
            {
                // Tăng nhẹ cao độ (Pitch) từ 1.0 lên 1.6 để tạo cảm giác dồn dập
                audioSource.pitch = Mathf.Lerp(1.0f, 1.6f, progress);
                audioSource.PlayOneShot(beepClip);
            }

            if (indicatorLight != null)
            {
                StopCoroutine(nameof(BlinkLightOnce));
                StartCoroutine(nameof(BlinkLightOnce));
            }
        }

        private IEnumerator BlinkLightOnce()
        {
            indicatorLight.enabled = true;
            yield return new WaitForSeconds(0.04f);
            indicatorLight.enabled = false;
        }

        private void Explode()
        {
            if (hasExploded) return;
            hasExploded = true;

            Vector3 bombPos = transform.position;

            // 1. Sinh Prefab VFX vụ nổ 4 lớp
            if (explosionVfxPrefab != null)
            {
                GameObject vfx = Instantiate(explosionVfxPrefab, bombPos, Quaternion.identity);
                Destroy(vfx, vfxDestroyDelay);
            }

            // 2. Phát âm thanh nổ tại vị trí quả bom (không bị mất tiếng khi bom tự hủy)
            if (explosionClip != null)
            {
                AudioSource.PlayClipAtPoint(explosionClip, bombPos, 1.0f);
            }

            // 3. Quét hình cầu gây sát thương và đẩy vật lý
            Collider[] hitColliders = Physics.OverlapSphere(bombPos, damageRadius, damageableLayers);
            foreach (Collider hit in hitColliders)
            {
                // Gây sát thương qua Interface IDamageable
                if (hit.TryGetComponent<IDamageable>(out IDamageable damageable))
                {
                    damageable.TakeDamage(explosionDamage, bombPos);
                }
                else
                {
                    // Dự phòng cho các script máu cũ dùng hàm TakeDamage(float)
                    hit.SendMessage("TakeDamage", explosionDamage, SendMessageOptions.DontRequireReceiver);
                }

                // Tác động lực hất văng lên các vật thể có Rigidbody xung quanh
                if (hit.TryGetComponent<Rigidbody>(out Rigidbody targetRb))
                {
                    targetRb.AddExplosionForce(explosionForce, bombPos, damageRadius, 1.0f, ForceMode.Impulse);
                }
            }

            // 4. Xóa quả bom khỏi màn chơi
            Destroy(gameObject);
        }

        // Vẽ vòng cầu màu đỏ trong Scene View để dễ căn chỉnh bán kính nổ
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.35f);
            Gizmos.DrawSphere(transform.position, damageRadius);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, damageRadius);
        }
    }
}