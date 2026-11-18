using System.Collections;
using UnityEngine;
using TER.Interaction;

namespace TER.TDKHOA.PangeaTrade
{
    /// <summary>
    /// Gắn vào cánh cửa phòng Trade (WoodDoor).
    /// Hỗ trợ mở và đóng 2 chiều bằng phím [E] (quay 90 độ, thời gian mượt 0.6s).
    /// </summary>
    public class TradeRoomDoor : MonoBehaviour, IInteractable
    {
        [Header("Door Rotation Settings")]
        [Tooltip("Trục hoặc cánh cửa sẽ xoay. Nếu để trống sẽ xoay chính Transform này.")]
        [SerializeField] private Transform doorHinge;
        [SerializeField] private float openAngle = 90f;
        [SerializeField] private float openDuration = 0.6f;

        [Header("Audio (Tùy chọn)")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip doorOpenClip;
        [SerializeField] private AudioClip doorCloseClip;

        private bool isOpen = false;
        private bool isRotating = false;
        private Quaternion initialRotation;
        private Coroutine rotateCoroutine;

        public string Prompt => isOpen ? "[E] Đóng cửa" : "[E] Mở cửa";

        public bool CanInteract(InteractionContext context)
        {
            return !isRotating;
        }

        private void Awake()
        {
            if (doorHinge == null)
                doorHinge = transform;

            initialRotation = doorHinge.localRotation;

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();
        }

        public void Interact(InteractionContext context)
        {
            if (isRotating) return;

            Transform playerTransform = context?.Player?.transform;
            ToggleDoor(playerTransform);
        }

        public void ToggleDoor(Transform player = null)
        {
            if (isRotating) return;

            if (rotateCoroutine != null)
                StopCoroutine(rotateCoroutine);

            rotateCoroutine = StartCoroutine(RotateDoorRoutine(player));
        }

        private IEnumerator RotateDoorRoutine(Transform player)
        {
            isRotating = true;

            Quaternion startRot = doorHinge.localRotation;
            Quaternion targetRot;

            if (!isOpen)
            {
                // Mở cửa 2 chiều: Xác định người chơi đứng phía trước hay phía sau cánh cửa
                float angle = openAngle;
                if (player != null)
                {
                    Vector3 toPlayer = (player.position - doorHinge.position).normalized;
                    float dot = Vector3.Dot(doorHinge.forward, toPlayer);
                    if (dot > 0f)
                    {
                        // Người chơi đang ở phía trước -> Mở đẩy ra sau
                        angle = -openAngle;
                    }
                    else
                    {
                        // Người chơi đang ở phía sau -> Mở đẩy ra trước
                        angle = openAngle;
                    }
                }

                targetRot = initialRotation * Quaternion.Euler(0f, angle, 0f);

                if (audioSource != null && doorOpenClip != null)
                    audioSource.PlayOneShot(doorOpenClip);
            }
            else
            {
                // Đóng cửa về vị trí gốc
                targetRot = initialRotation;

                if (audioSource != null && doorCloseClip != null)
                    audioSource.PlayOneShot(doorCloseClip);
            }

            float elapsed = 0f;
            while (elapsed < openDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / openDuration);
                // Easing mượt
                float smoothT = Mathf.SmoothStep(0f, 1f, t);
                doorHinge.localRotation = Quaternion.Slerp(startRot, targetRot, smoothT);
                yield return null;
            }

            doorHinge.localRotation = targetRot;
            isOpen = !isOpen;
            isRotating = false;
        }
    }
}

