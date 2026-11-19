using System;
using UnityEngine;
using TER.Interaction;
using TER.MiniGame.ParkingTV.Core;

namespace TER.MiniGame.ParkingTV.Interaction
{
    /// <summary>
    /// Gắn lên chiếc Tivi 3D trong thế giới.
    /// Kế thừa trực tiếp interface IInteractable (như ItemPickup / CasinoMachineInteractable).
    /// Bắt sự kiện người chơi nhìn vào TV và nhấn E:
    /// - Đánh thức CanvasParkingTV
    /// - Khóa di chuyển người chơi và bắt đầu minigame
    /// - Nếu người chơi đã hoàn thành từ trước, tương tác lại sẽ hiện ngay vé đỗ xe chứa mật khẩu
    /// </summary>
    public class TVParkingInteractable : MonoBehaviour, IInteractable
    {
        [Header("Tích hợp Minigame Đỗ Xe")]
        [Tooltip("Kéo trực tiếp GameObject CanvasParkingTV vào đây (thoải mái tắt SetActive false trong Editor)")]
        [SerializeField] private GameObject parkingCanvasRoot;

        [Tooltip("Script ParkingMiniGame (sẽ tự động lấy từ parkingCanvasRoot nếu chưa gán)")]
        [SerializeField] private ParkingMiniGame parkingMiniGame;

        [Header("Giao diện tương tác Raycast")]
        [Tooltip("Dòng chữ nhắc lệnh khi chưa hoàn thành")]
        [SerializeField] private string playPrompt = "Nhấn E — Bật TV Chơi Đỗ Xe";

        [Tooltip("Dòng chữ nhắc lệnh khi đã hoàn thành đỗ xe")]
        [SerializeField] private string completedPrompt = "Nhấn E — Xem Vé Đỗ Xe [Mật Khẩu]";

        [Header("Âm thanh TV ngoài đời (3D TV Static Hum)")]
        [Tooltip("Tiếng rè rè tivi trong không gian 3D khi lại gần TV (tùy chọn, có thể để trống)")]
        [SerializeField] private AudioClip tvIdle3DClip;
        [SerializeField] private AudioSource tvAudioSource;
        [SerializeField] private float maxDistance = 6f;
        [SerializeField] private float minDistance = 1.2f;

        public string Prompt
        {
            get
            {
                if (parkingMiniGame != null && parkingMiniGame.IsCompleted)
                {
                    return completedPrompt;
                }
                return playPrompt;
            }
        }

        private void Awake()
        {
            SetupAudio();
            ResolveReferences();

            // Cảnh báo nếu TV chưa có Collider để tia raycast bắn trúng
            if (GetComponent<Collider>() == null && GetComponentInChildren<Collider>() == null)
            {
                Debug.LogWarning($"<color=yellow>[TVParkingInteractable] '{gameObject.name}' chưa có Collider! Hãy gắn BoxCollider vào TV để người chơi có thể nhấn E tương tác.</color>");
            }
        }

        private void SetupAudio()
        {
            if (tvAudioSource == null)
            {
                tvAudioSource = GetComponent<AudioSource>();
            }

            if (tvAudioSource != null && tvIdle3DClip != null)
            {
                tvAudioSource.clip = tvIdle3DClip;
                tvAudioSource.loop = true;
                tvAudioSource.spatialBlend = 1f; // 3D Audio
                tvAudioSource.minDistance = minDistance;
                tvAudioSource.maxDistance = maxDistance;
                tvAudioSource.rolloffMode = AudioRolloffMode.Linear;
                if (!tvAudioSource.isPlaying)
                {
                    tvAudioSource.Play();
                }
            }
        }

        private void ResolveReferences()
        {
            if (parkingCanvasRoot != null && parkingMiniGame == null)
            {
                parkingMiniGame = parkingCanvasRoot.GetComponentInChildren<ParkingMiniGame>(true);
            }

            if (parkingMiniGame != null && parkingCanvasRoot == null)
            {
                parkingCanvasRoot = parkingMiniGame.gameObject;
            }

            if (parkingMiniGame == null && parkingCanvasRoot == null)
            {
                parkingMiniGame = FindObjectOfType<ParkingMiniGame>(true);
                if (parkingMiniGame != null)
                {
                    parkingCanvasRoot = parkingMiniGame.gameObject;
                }
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            if (parkingCanvasRoot != null && parkingCanvasRoot.activeSelf)
            {
                return false;
            }

            if (parkingMiniGame != null && parkingMiniGame.IsGameOpen)
            {
                return false;
            }

            return true;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context)) return;

            ResolveReferences();

            if (parkingCanvasRoot != null)
            {
                parkingCanvasRoot.SetActive(true);
            }

            if (parkingMiniGame != null)
            {
                GameObject player = context != null ? context.Player : null;
                parkingMiniGame.OpenGame(player);
            }
            else
            {
                Debug.LogError("<color=red>[TVParkingInteractable] Không tìm thấy ParkingMiniGame trong Scene!</color>");
            }
        }
    }
}

