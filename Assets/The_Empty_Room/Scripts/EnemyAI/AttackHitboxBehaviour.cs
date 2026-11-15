using UnityEngine;

namespace TER.EnemyAI
{
    /// <summary>
    /// Gắn script này TRỰC TIẾP vào một Node Animation (VD: MonsterAttack) trong cửa sổ Animator.
    /// Nó sẽ tự động Bật/Tắt Collider của tay/vũ khí quái khớp chính xác với thời gian diễn ra đòn đánh.
    /// </summary>
    public class AttackHitboxBehaviour : StateMachineBehaviour
    {
        [Header("Hitbox Timing (Normalized 0 - 1)")]
        [Tooltip("Lúc nào thì tay quái bắt đầu có lực sát thương? (VD: 0.3 là chạy được 30% animation)")]
        [Range(0f, 1f)] public float startHitboxTime = 0.3f;

        [Tooltip("Lúc nào thì tay quái hết lực? (VD: 0.6 là 60% animation kết thúc cú vung tay)")]
        [Range(0f, 1f)] public float endHitboxTime = 0.6f;

        [Header("Hitbox Reference")]
        [Tooltip("Tên chính xác của GameObject gắn DamageDealer (VD: mixamorig:RightHand)")]
        public string hitboxObjectName = "mixamorig:RightHand";

        private Collider hitboxCollider;
        private bool hasHitboxStarted = false;
        private bool hasHitboxEnded = false;

        // Chạy một lần khi quái BẮT ĐẦU vung tay
        override public void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
        {
            hasHitboxStarted = false;
            hasHitboxEnded = false;

            // Tìm bàn tay quái (chỉ tìm 1 lần đầu tiên)
            if (hitboxCollider == null)
            {
                Transform hitboxTransform = FindChildRecursive(animator.transform, hitboxObjectName);
                if (hitboxTransform != null)
                {
                    hitboxCollider = hitboxTransform.GetComponent<Collider>();
                }

                if (hitboxCollider == null)
                {
                    Debug.LogWarning($"[HitboxBehaviour] Không tìm thấy Collider ở: {hitboxObjectName}");
                }
            }

            // Đảm bảo lúc bắt đầu vung tay, hitbox đang bị tắt
            if (hitboxCollider != null) hitboxCollider.enabled = false;
        }

        // Chạy liên tục TỪNG KHUNG HÌNH khi quái đang múa võ
        override public void OnStateUpdate(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
        {
            if (hitboxCollider == null) return;

            // Destroy chạy cuối frame. Không được bật lại hitbox sau khi enemy đã chết.
            if (IsOwnerDead(animator))
            {
                hitboxCollider.enabled = false;
                hasHitboxStarted = true;
                hasHitboxEnded = true;
                return;
            }

            // Lấy thời gian hiện tại của đòn đánh (chạy từ 0.00 đến 1.00)
            float normalizedTime = stateInfo.normalizedTime % 1f;

            // BẬT HITBOX khi tay quái vung tới mốc thời gian bắt đầu
            if (normalizedTime >= startHitboxTime && !hasHitboxStarted)
            {
                hitboxCollider.enabled = true;
                hasHitboxStarted = true;
                // Debug.Log("Hitbox ON!");
            }

            // TẮT HITBOX khi tay quái vung xong (thu tay về)
            if (normalizedTime >= endHitboxTime && !hasHitboxEnded)
            {
                hitboxCollider.enabled = false;
                hasHitboxEnded = true;
                // Debug.Log("Hitbox OFF!");
            }
        }

        // Chạy một lần khi quái ĐÁNH XONG (thu tay hoặc bị ngắt đòn)
        override public void OnStateExit(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
        {
            // Failsafe: Chắc chắn phải tắt hitbox khi kết thúc, đề phòng lỗi
            if (hitboxCollider != null)
            {
                hitboxCollider.enabled = false;
            }
        }

        // Hàm hỗ trợ tìm kiếm thẻ con giấu sâu bên trong xương (Bones)
        private static bool IsOwnerDead(Animator animator)
        {
            if (animator == null) return false;
            HealthComponent health = animator.GetComponentInParent<HealthComponent>();
            return health != null && health.IsDead;
        }

        private Transform FindChildRecursive(Transform parent, string exactName)
        {
            if (parent.name == exactName) return parent;

            foreach (Transform child in parent)
            {
                Transform found = FindChildRecursive(child, exactName);
                if (found != null) return found;
            }
            return null;
        }
    }
}