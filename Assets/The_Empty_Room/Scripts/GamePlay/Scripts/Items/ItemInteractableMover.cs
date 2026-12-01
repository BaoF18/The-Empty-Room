using System;
using System.Collections;
using System.Collections.Generic;
using TER.Interaction;
using UnityEngine;

namespace TER.Items
{
    public enum MovementMotionType
    {
        Rotate,     // Xoay góc (Cánh cửa tủ, lò vi sóng, nắp hòm, cửa tủ lạnh...)
        Translate,  // Trượt / Tịnh tiến (Ngăn kéo bàn, cửa lùa, đẩy tủ nặng...)
        Both        // Cả xoay và trượt cùng lúc
    }

    public enum MovementEaseProfile
    {
        EaseOut,    // Mở nhanh lúc đầu, chậm dần lúc sau (Phù hợp: Cửa tủ, tủ lạnh giật gioăng cao su, lò vi sóng)
        EaseInOut,  // Chậm lúc đầu, nhanh giữa, chậm lúc cuối (Phù hợp: Đẩy tủ nặng, vật cản ma sát cao)
        SmoothStep, // Mượt mà đều tay (Phù hợp: Ngăn kéo bàn, cửa trượt)
        Linear,     // Tốc độ đều 100% từ đầu đến cuối
        CustomCurve // Tự do vẽ đồ thị tốc độ bằng AnimationCurve trong Inspector
    }

    [Serializable]
    public class MovingPart
    {
        [Tooltip("Bộ phận chuyển động (ví dụ: Cánh cửa trái, cánh cửa phải, ngăn kéo...). Nếu để trống sẽ tác động lên chính object này.")]
        public Transform partTransform;

        [Tooltip("Loại chuyển động: Xoay (Rotate) hoặc Trượt (Translate)")]
        public MovementMotionType motionType = MovementMotionType.Rotate;

        [Tooltip("Độ lệch khi MỞ (Nếu Rotate: góc xoay Euler X, Y, Z. Nếu Translate: khoảng cách dịch chuyển X, Y, Z cục bộ)")]
        public Vector3 openOffset = new Vector3(0f, 90f, 0f);

        [HideInInspector] public Vector3 initialLocalPos;
        [HideInInspector] public Quaternion initialLocalRot;
        [HideInInspector] public Vector3 targetLocalPos;
        [HideInInspector] public Quaternion targetLocalRot;

        public void Initialize(Transform defaultTransform)
        {
            if (partTransform == null)
            {
                partTransform = defaultTransform;
            }

            initialLocalPos = partTransform.localPosition;
            initialLocalRot = partTransform.localRotation;

            // Tính toán vị trí / góc xoay đích khi mở
            targetLocalPos = initialLocalPos + openOffset;
            targetLocalRot = initialLocalRot * Quaternion.Euler(openOffset);
        }

        public void Evaluate(float progress)
        {
            if (partTransform == null) return;

            if (motionType == MovementMotionType.Rotate || motionType == MovementMotionType.Both)
            {
                partTransform.localRotation = Quaternion.Slerp(initialLocalRot, targetLocalRot, progress);
            }

            if (motionType == MovementMotionType.Translate || motionType == MovementMotionType.Both)
            {
                partTransform.localPosition = Vector3.Lerp(initialLocalPos, targetLocalPos, progress);
            }
        }
    }

    /// <summary>
    /// Script tương tác tổng quát cho các đồ đạc nội thất có thể mở hoặc xê dịch (Tủ đồ, Tủ lạnh, Lò vi sóng, Ngăn kéo, Đẩy tủ...).
    /// Kế thừa IInteractable (nhấn E để tương tác).
    /// Hỗ trợ danh sách nhiều bộ phận cùng lúc (ví dụ tủ lạnh 2 cánh, ngăn kéo đôi).
    /// </summary>
    public class ItemInteractableMover : MonoBehaviour, IInteractable
    {
        [Header("Danh sách Bộ phận Chuyển động")]
        [Tooltip("Danh sách các cánh cửa hoặc ngăn kéo sẽ cùng chuyển động khi nhấn E (ví dụ: Tủ 2 cánh)")]
        [SerializeField] private List<MovingPart> movingParts = new List<MovingPart>();

        [Header("Thời gian Chuyển động (Animation Duration)")]
        [Tooltip("Thời gian mở ra / đóng lại tính bằng giây")]
        [Min(0.05f)]
        [SerializeField] private float duration = 0.8f;

        [Header("Kiểu Gia tốc (Easing Profile)")]
        [Tooltip("Kiểu gia tốc chuyển động")]
        [SerializeField] private MovementEaseProfile easeProfile = MovementEaseProfile.EaseOut;

        [Tooltip("Đồ thị tùy biến nếu chọn EaseProfile là CustomCurve")]
        [SerializeField] private AnimationCurve customCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Header("Cơ chế Đóng/Mở (Toggle & One-Way)")]
        [Tooltip("Có cho phép nhấn E lần nữa để đóng lại hay không? (Bỏ tích nếu là đẩy tủ chặn đường 1 lần)")]
        [SerializeField] private bool canToggle = true;

        [Tooltip("Mặc định lúc vào game vật này đang mở sẵn hay đang đóng?")]
        [SerializeField] private bool startOpened = false;

        [Header("Giao diện Nhắc lệnh (Prompt UI)")]
        [SerializeField] private string openPrompt = "Nhấn E — Mở";
        [SerializeField] private string closePrompt = "Nhấn E — Đóng";

        [Header("Âm thanh 3D")]
        [Tooltip("Âm thanh khi mở ra / đẩy ra")]
        [SerializeField] private AudioClip openSound;

        [Tooltip("Âm thanh khi đóng lại")]
        [SerializeField] private AudioClip closeSound;

        [Tooltip("Nguồn phát âm thanh (để trống script sẽ tự tìm hoặc tự thêm AudioSource 3D)")]
        [SerializeField] private AudioSource audioSource;

        private bool isOpen;
        private bool isMoving;
        private Coroutine activeMoveRoutine;

        public bool IsOpen => isOpen;
        public bool IsMoving => isMoving;
        public bool CanToggle => canToggle;
        public float Duration => duration;

        public string Prompt
        {
            get
            {
                if (isMoving) return string.Empty;

                if (isOpen)
                {
                    return canToggle ? closePrompt : string.Empty;
                }

                return openPrompt;
            }
        }

        private void Awake()
        {
            // Thiết lập AudioSource 3D
            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();
                if (audioSource == null)
                {
                    audioSource = gameObject.AddComponent<AudioSource>();
                }
            }

            if (audioSource != null)
            {
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 1f; // 3D Audio
                audioSource.minDistance = 1f;
                audioSource.maxDistance = 12f;
                audioSource.rolloffMode = AudioRolloffMode.Linear;
            }

            // Nếu người dùng chưa thêm phần tử nào vào danh sách, mặc định tự thêm chính nó
            if (movingParts == null || movingParts.Count == 0)
            {
                movingParts = new List<MovingPart>
                {
                    new MovingPart { partTransform = transform, motionType = MovementMotionType.Rotate, openOffset = new Vector3(0f, 90f, 0f) }
                };
            }

            // Khởi tạo tọa độ gốc cho toàn bộ các part
            foreach (var part in movingParts)
            {
                if (part != null)
                {
                    part.Initialize(transform);
                }
            }

            isOpen = startOpened;
            if (startOpened)
                ApplyProgress(1f);
        }

        public bool CanInteract(InteractionContext context)
        {
            // Đang chạy hoạt ảnh thì khóa phím E chống spam
            if (isMoving) return false;

            // Nếu đã mở và không cho đóng lại (One-way) thì không tương tác nữa
            if (isOpen && !canToggle) return false;

            return true;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context)) return;

            if (isOpen)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        public void Open()
        {
            ApplyNetworkMotion(true, false);
        }

        public void Close()
        {
            ApplyNetworkMotion(false, false);
        }

        /// <summary>
        /// Applies an authoritative open or closed pose.
        /// Snap places the parts immediately and plays no sound. Animated motion plays the matching clip once.
        /// </summary>
        public void ApplyNetworkMotion(bool open, bool snap)
        {
            if (snap)
            {
                StopActiveMotion();
                ApplyProgress(open ? 1f : 0f);
                isOpen = open;
                isMoving = false;
                return;
            }

            if (isMoving || isOpen == open)
                return;

            if (!open && !canToggle)
                return;

            PlaySound(open ? openSound : closeSound);
            StopActiveMotion();
            float start = open ? 0f : 1f;
            float target = open ? 1f : 0f;
            activeMoveRoutine = StartCoroutine(AnimateMotionRoutine(start, target, () =>
            {
                isOpen = open;
                isMoving = false;
            }));
        }

        private void StopActiveMotion()
        {
            if (activeMoveRoutine == null)
                return;

            StopCoroutine(activeMoveRoutine);
            activeMoveRoutine = null;
        }

        private void ApplyProgress(float progress)
        {
            for (int i = 0; i < movingParts.Count; i++)
                movingParts[i]?.Evaluate(progress);
        }

        private IEnumerator AnimateMotionRoutine(float startProgress, float targetProgress, Action onComplete)
        {
            isMoving = true;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float normalizedTime = Mathf.Clamp01(elapsed / duration);

                // Tính toán gia tốc theo Easing Profile
                float curveValue = CalculateCurveValue(normalizedTime);
                float currentProgress = Mathf.Lerp(startProgress, targetProgress, curveValue);

                ApplyProgress(currentProgress);

                yield return null;
            }

            ApplyProgress(targetProgress);

            onComplete?.Invoke();
            activeMoveRoutine = null;
        }

        private float CalculateCurveValue(float t)
        {
            switch (easeProfile)
            {
                case MovementEaseProfile.EaseOut:
                    // Nhanh lúc đầu, chậm dần lúc sau: 1 - (1 - t)^2
                    return 1f - (1f - t) * (1f - t);

                case MovementEaseProfile.EaseInOut:
                    // Chậm đầu, nhanh giữa, chậm cuối (SmoothStep bậc 3)
                    return t * t * (3f - 2f * t);

                case MovementEaseProfile.SmoothStep:
                    // Mượt mà bậc 5 (SmootherStep)
                    return t * t * t * (t * (6f * t - 15f) + 10f);

                case MovementEaseProfile.CustomCurve:
                    return customCurve != null ? customCurve.Evaluate(t) : t;

                case MovementEaseProfile.Linear:
                default:
                    return t;
            }
        }

        private void PlaySound(AudioClip clip)
        {
            if (clip == null) return;

            if (audioSource != null)
            {
                audioSource.PlayOneShot(clip);
            }
            else
            {
                AudioSource.PlayClipAtPoint(clip, transform.position);
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            // Vẽ đường dẫn mô phỏng hướng trượt trong Scene view nếu là Translate
            if (movingParts == null) return;

            Gizmos.color = Color.cyan;
            foreach (var part in movingParts)
            {
                if (part != null && (part.motionType == MovementMotionType.Translate || part.motionType == MovementMotionType.Both))
                {
                    Transform t = part.partTransform != null ? part.partTransform : transform;
                    Vector3 start = t.position;
                    Vector3 end = t.TransformPoint(part.openOffset);
                    Gizmos.DrawLine(start, end);
                    Gizmos.DrawWireSphere(end, 0.05f);
                }
            }
        }
#endif
    }
}
