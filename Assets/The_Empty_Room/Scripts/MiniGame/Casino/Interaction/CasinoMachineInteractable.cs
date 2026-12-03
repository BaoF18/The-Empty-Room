using System;
using System.Collections.Generic;
using TER.Combat;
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

        [Header("Audio Settings Routing")]
        [Tooltip("AudioManager channel controlling the 3D idle attraction loop (Master * channel).")]
        [SerializeField] private AudioType idleAudioType = AudioType.Ambient;
        [Range(0f, 1f)]
        [SerializeField] private float idleBaseVolume = 1f;

        [Tooltip("AudioManager channel controlling the 3D world spin cue when teammates spin.")]
        [SerializeField] private AudioType spinCueAudioType = AudioType.SFX;
        [Range(0f, 1f)]
        [SerializeField] private float spinCueBaseVolume = 0.9f;

        [Header("Giao diện tương tác")]
        [Tooltip("Dòng chữ nhắc lệnh của hệ thống Raycast")]
        [SerializeField] private string interactPrompt = "E - Play";

        [Tooltip("UI Prompt tùy chỉnh (ô chữ nhật màu đen bọc nút E-Play nếu có)")]
        [SerializeField] private GameObject customBlackBoxPromptUI;

        public string Prompt => interactPrompt;

        private readonly Dictionary<string, CasinoRewardDropper> sideTrayDroppers =
            new Dictionary<string, CasinoRewardDropper>(StringComparer.OrdinalIgnoreCase);
        private CasinoRewardDropper fallbackSideTrayDropper;
        private bool sideTraysInitialized;

        private static readonly (string symbolId, string[] spawnZoneNames, string[] trayBodyNames)[] SideTrayMappings =
        {
            ("super_bomb",  new[] { "SuperBomb" },                     new[] { "SuperBombTray" }),
            ("large_bomb",  new[] { "LargeBomb" },                     new[] { "LargeBombTray" }),
            ("normal_bomb", new[] { "NormalBomb" },                    new[] { "NormalBombTray" }),
            ("medkit",      new[] { "Metkit", "Medkit" },              new[] { "MetkitTray", "MedkitTray" }),
            ("heal_potion", new[] { "Heal", "HealingPotion", "HealPotion" }, new[] { "HealTray" }),
        };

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
            EnsureSideTrayDroppers();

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

        private void OnEnable()
        {
            CombatFloorDirector.OnCasinoSpinApproved += HandleNetworkSpinBroadcast;
            AudioManager.OnVolumeChanged += UpdateMachineAudioVolume;
            AudioGameSettingsManager.OnAudioSettingsChanged += UpdateMachineAudioVolume;
            UpdateMachineAudioVolume();
        }

        private void OnDisable()
        {
            CombatFloorDirector.OnCasinoSpinApproved -= HandleNetworkSpinBroadcast;
            AudioManager.OnVolumeChanged -= UpdateMachineAudioVolume;
            AudioGameSettingsManager.OnAudioSettingsChanged -= UpdateMachineAudioVolume;
        }

        private void Start()
        {
            // Bắt đầu phát nhạc thu hút 3D ngoài đời ngay khi vào game
            PlayOutsideIdleSound();
        }

        private void HandleNetworkSpinBroadcast(bool approved, int newBalance, ulong rollerClientId, string s1, string s2, string s3, int dropSeed)
        {
            if (!approved) return;
            if (casinoGame != null && casinoGame.IsGameOpen) return;

            AudioClip cueClip = casinoGame != null ? casinoGame.WorldSpinCueClip : null;
            if (cueClip == null) return;

            float volume = GetEffectiveVolume(spinCueAudioType, spinCueBaseVolume);
            if (volume <= 0.0001f) return;

            // Play the 3D spin cue independently from machineAudioSource so Ambient mute does not silence SFX cues.
            TER.EnemyAI.Base.EnemyBase.PlayClipAtPoint3D(
                cueClip,
                transform.position,
                volume,
                minSoundDistance,
                maxSoundDistance);
        }

        private void UpdateMachineAudioVolume()
        {
            if (machineAudioSource != null)
            {
                machineAudioSource.volume = GetEffectiveVolume(idleAudioType, idleBaseVolume);
            }
        }

        private static float GetEffectiveVolume(AudioType channel, float baseVolume)
        {
            float clampedBase = Mathf.Clamp01(baseVolume);
            if (AudioManager.Instance != null)
            {
                return AudioManager.Instance.GetFinalVolume(channel) * clampedBase;
            }

            float master = PlayerPrefs.GetFloat("Vol_Master", 1f);
            float channelVol = channel == AudioType.Master
                ? 1f
                : PlayerPrefs.GetFloat("Vol_" + channel, 1f);
            return Mathf.Clamp01(master) * Mathf.Clamp01(channelVol) * clampedBase;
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

        /// <summary>
        /// Automatically discovers the 5 physical side trays on SlotMachine.prefab
        /// (Right: NormalBomb/LargeBomb/SuperBomb; Left: Heal/Metkit), attaches a CasinoRewardDropper
        /// to each inner spawn-zone BoxCollider, and sets the spawn-zone colliders to IsTrigger
        /// while keeping the parent tray mesh colliders solid to catch dropped items.
        /// </summary>
        public void EnsureSideTrayDroppers()
        {
            if (sideTraysInitialized && sideTrayDroppers.Count > 0)
                return;

            sideTraysInitialized = true;
            sideTrayDroppers.Clear();
            fallbackSideTrayDropper = null;

            Transform[] allChildren = GetComponentsInChildren<Transform>(true);

            for (int m = 0; m < SideTrayMappings.Length; m++)
            {
                var mapping = SideTrayMappings[m];
                bool matchedInnerZone = true;
                Transform target = FindChildMatchingAny(allChildren, mapping.spawnZoneNames);

                if (target == null)
                {
                    matchedInnerZone = false;
                    target = FindChildMatchingAny(allChildren, mapping.trayBodyNames);
                }

                if (target == null)
                    continue;

                BoxCollider areaCollider = target.GetComponent<BoxCollider>();
                if (areaCollider == null)
                    continue;

                if (!target.TryGetComponent<CasinoRewardDropper>(out var dropper))
                {
                    dropper = target.gameObject.AddComponent<CasinoRewardDropper>();
                }

                // Mark only the dedicated inner spawn volume as Trigger; keep parent tray body solid if fallen back.
                dropper.ConfigureDropArea(areaCollider, makeTrigger: matchedInnerZone);
                sideTrayDroppers[mapping.symbolId] = dropper;

                if (fallbackSideTrayDropper == null)
                    fallbackSideTrayDropper = dropper;
            }
        }

        /// <summary>
        /// Returns the dedicated side-tray CasinoRewardDropper for the given symbolId on this SlotMachine.
        /// </summary>
        public CasinoRewardDropper ResolveTrayDropperForSymbol(string symbolId)
        {
            EnsureSideTrayDroppers();

            if (!string.IsNullOrWhiteSpace(symbolId) &&
                sideTrayDroppers.TryGetValue(symbolId.Trim(), out var dropper) &&
                dropper != null)
            {
                return dropper;
            }

            return fallbackSideTrayDropper;
        }

        private static Transform FindChildMatchingAny(Transform[] children, string[] candidateNames)
        {
            if (children == null || candidateNames == null)
                return null;

            for (int n = 0; n < candidateNames.Length; n++)
            {
                string expected = candidateNames[n];
                for (int i = 0; i < children.Length; i++)
                {
                    Transform c = children[i];
                    if (c != null && string.Equals(c.name, expected, StringComparison.OrdinalIgnoreCase))
                        return c;
                }
            }

            return null;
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
            machineAudioSource.volume = GetEffectiveVolume(idleAudioType, idleBaseVolume);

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
