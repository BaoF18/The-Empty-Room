using System;
using TER.Interaction;
using UnityEngine;

namespace TER.MiniGame.Casino
{
    /// <summary>
    /// Gắn lên chiếc máy Casino Bar-777 3D trong thế giới.
    /// Tích hợp trực tiếp với hệ thống Raycast IInteractable của game.
    /// Quản lý âm thanh 3D thu hút ngoài đời (Idle Outside Loop) độc lập với Canvas.
    /// Cho phép bạn thoải mái tắt SetActive(false) CanvasCasino trong Editor.
    /// </summary>
    public class CasinoMachineInteractable : MonoBehaviour, IInteractable
    {
        [Header("Tích hợp Casino Game")]
        [Tooltip("Kéo trực tiếp GameObject CanvasCasino vào đây (thoải mái tắt SetActive false trong Editor)")]
        [SerializeField] private GameObject casinoCanvasRoot;

        [Tooltip("Script CasinoGame (sẽ tự động lấy từ casinoCanvasRoot nếu chưa gán)")]
        [SerializeField] private CasinoGame casinoGame;

        [Header("Âm thanh Thu hút Bên ngoài (3D Idle Attraction)")]
        [Tooltip("Nhạc nền máy slot phát lặp lại trong không gian 3D khi người chơi đứng bên ngoài (lại gần mới nghe)")]
        [SerializeField] private AudioClip idleOutsideLoopClip;

        [Tooltip("AudioSource 3D trên máy SlotMachine (tự động nhận nếu có trên GameObject)")]
        [SerializeField] private AudioSource machineAudioSource;

        [Tooltip("Khoảng cách tối đa nghe được tiếng máy ngoài đời (mét)")]
        [SerializeField] private float maxSoundDistance = 10f;

        [Tooltip("Khoảng cách nghe rõ nhất (mét)")]
        [SerializeField] private float minSoundDistance = 1.5f;

        [Header("Giao diện tương tác")]
        [Tooltip("Dòng chữ nhắc lệnh của hệ thống Raycast")]
        [SerializeField] private string interactPrompt = "E - Play";

        [Tooltip("UI Prompt tùy chỉnh (ô chữ nhật màu đen bọc nút E-Play nếu có)")]
        [SerializeField] private GameObject customBlackBoxPromptUI;

        public string Prompt => interactPrompt;

        private void Awake()
        {
            if (machineAudioSource == null)
            {
                machineAudioSource = GetComponent<AudioSource>();
                if (machineAudioSource == null)
                {
                    machineAudioSource = gameObject.AddComponent<AudioSource>();
                }
            }

            ResolveReferences();

            if (customBlackBoxPromptUI != null)
            {
                customBlackBoxPromptUI.SetActive(false);
            }

            // Cảnh báo nếu máy chưa có Collider (Raycast sẽ bị xuyên qua)
            if (GetComponent<Collider>() == null && GetComponentInChildren<Collider>() == null)
            {
                Debug.LogWarning($"[CasinoMachineInteractable] '{gameObject.name}' chưa có Collider! Hãy thêm BoxCollider để tia Raycast của người chơi có thể bắn trúng máy.");
            }
        }

        private void Start()
        {
            // Bắt đầu phát nhạc thu hút 3D ngoài đời ngay khi vào game
            PlayOutsideIdleSound();
        }

        private void ResolveReferences()
        {
            if (casinoCanvasRoot != null && casinoGame == null)
            {
                casinoGame = casinoCanvasRoot.GetComponentInChildren<CasinoGame>(true);
            }

            if (casinoGame != null && casinoCanvasRoot == null)
            {
                casinoCanvasRoot = casinoGame.gameObject;
            }

            if (casinoGame == null && casinoCanvasRoot == null)
            {
                casinoGame = GetComponentInChildren<CasinoGame>(true);
                if (casinoGame == null)
                {
                    casinoGame = FindObjectOfType<CasinoGame>(true);
                }
                if (casinoGame != null)
                {
                    casinoCanvasRoot = casinoGame.gameObject;
                }
            }

            if (casinoGame != null)
            {
                casinoGame.OnGameClosed -= HandleGameClosed;
                casinoGame.OnGameClosed += HandleGameClosed;
            }
        }

        public void PlayOutsideIdleSound()
        {
            if (idleOutsideLoopClip == null || machineAudioSource == null) return;

            machineAudioSource.clip = idleOutsideLoopClip;
            machineAudioSource.loop = true;
            machineAudioSource.spatialBlend = 1f; // 3D Audio - lại gần mới nghe
            machineAudioSource.minDistance = minSoundDistance;
            machineAudioSource.maxDistance = maxSoundDistance;
            machineAudioSource.rolloffMode = AudioRolloffMode.Linear;
            machineAudioSource.playOnAwake = false;

            if (!machineAudioSource.isPlaying)
            {
                machineAudioSource.Play();
            }
        }

        public void StopOutsideIdleSound()
        {
            if (machineAudioSource != null && machineAudioSource.isPlaying)
            {
                machineAudioSource.Stop();
            }
        }

        private void HandleGameClosed()
        {
            // Khi đóng Canvas thì bật lại nhạc 3D ngoài đời của cây máy
            PlayOutsideIdleSound();
        }

        public bool CanInteract(InteractionContext context)
        {
            // Cho phép tương tác khi Canvas đang bị tắt (chưa mở chơi)
            if (casinoCanvasRoot != null)
            {
                return !casinoCanvasRoot.activeSelf;
            }

            if (casinoGame != null)
            {
                return !casinoGame.IsGameOpen;
            }

            return true;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context)) return;

            // 1. Tắt nhạc thu hút 3D bên ngoài
            StopOutsideIdleSound();

            if (customBlackBoxPromptUI != null)
            {
                customBlackBoxPromptUI.SetActive(false);
            }

            // 2. Đánh thức GameObject CanvasCasino dậy
            if (casinoCanvasRoot != null)
            {
                casinoCanvasRoot.SetActive(true);
            }

            // 3. Lấy lại tham chiếu CasinoGame nếu chưa có
            if (casinoGame == null && casinoCanvasRoot != null)
            {
                casinoGame = casinoCanvasRoot.GetComponentInChildren<CasinoGame>(true);
            }

            // 4. Mở giao diện chơi game
            if (casinoGame != null)
            {
                casinoGame.OnGameClosed -= HandleGameClosed;
                casinoGame.OnGameClosed += HandleGameClosed;
                casinoGame.OpenGame();
            }
        }

        public void SetCustomPromptVisible(bool visible)
        {
            if (customBlackBoxPromptUI != null)
            {
                customBlackBoxPromptUI.SetActive(visible);
            }
        }

        private void OnDestroy()
        {
            if (casinoGame != null)
            {
                casinoGame.OnGameClosed -= HandleGameClosed;
            }
        }
    }
}
