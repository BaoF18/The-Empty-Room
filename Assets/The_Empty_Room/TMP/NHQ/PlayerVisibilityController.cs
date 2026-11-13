using System.Collections.Generic;
using TER.Player.Core;
using Unity.Netcode;
using UnityEngine;

namespace TER.Player.Visibility
{
    public class PlayerVisibilityController : NetworkBehaviour
    {
        [Header("Cấu hình Hiển thị (Kéo các mesh muốn GIẤU vào đây)")]
        [SerializeField] private List<Renderer> bodyPartsToHide = new List<Renderer>();

        [Header("Thành phần cần tắt của người chơi khác")]
        [SerializeField] private Camera playerCamera;
        [SerializeField] private AudioListener audioListener;

        [Header("Các Script điều khiển (Tắt ở Sảnh & Tắt ở máy người khác)")]
        [SerializeField] private List<MonoBehaviour> controlScripts = new List<MonoBehaviour>();

        [Header("Trạng thái Game")]
        public bool isInLobby = false;

        public static readonly List<PlayerVisibilityController> ActivePlayers = new List<PlayerVisibilityController>(4);

        // Đồng bộ máu của Player qua mạng
        private readonly NetworkVariable<float> netHealth = new NetworkVariable<float>(
            100f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        private HealthComponent healthComponent;

        private void Awake()
        {
            healthComponent = GetComponent<HealthComponent>();
        }

        private void OnEnable()
        {
            if (!ActivePlayers.Contains(this))
                ActivePlayers.Add(this);
        }

        private void OnDisable()
        {
            ActivePlayers.Remove(this);
        }

        private void Start()
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            {
                ApplyVisibility();
            }
        }

        public override void OnNetworkSpawn()
        {
            string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            isInLobby = (sceneName == "Home" || sceneName == "Multiplayer");

            SetupHealthNetworkSync();
            ApplyVisibility();

            if (isInLobby)
                PlaceInLobbySlot();
        }

        public override void OnNetworkDespawn()
        {
            CleanupHealthNetworkSync();
        }

        private void SetupHealthNetworkSync()
        {
            if (healthComponent == null) return;

            healthComponent.isNetworkControlled = true;
            healthComponent.isServerAuthority = IsServer;

            if (IsServer)
            {
                netHealth.Value = healthComponent.CurrentHealth;
                healthComponent.OnServerHealthModified += HandleServerHealthModified;
            }
            else
            {
                healthComponent.ApplyNetworkHealth(netHealth.Value);
                netHealth.OnValueChanged += HandleNetHealthChanged;
                if (IsOwner)
                {
                    healthComponent.OnLocalHealRequested += HandleClientHealRequested;
                }
            }
        }

        private void CleanupHealthNetworkSync()
        {
            if (healthComponent != null)
            {
                healthComponent.OnServerHealthModified -= HandleServerHealthModified;
                healthComponent.OnLocalHealRequested -= HandleClientHealRequested;
                healthComponent.isNetworkControlled = false;
                healthComponent.isServerAuthority = true;
            }
            netHealth.OnValueChanged -= HandleNetHealthChanged;
        }

        private void HandleServerHealthModified(float newHealth)
        {
            if (IsServer && IsSpawned)
            {
                netHealth.Value = newHealth;
            }
        }

        private void HandleNetHealthChanged(float previousValue, float newValue)
        {
            if (!IsServer && healthComponent != null)
            {
                healthComponent.ApplyNetworkHealth(newValue);
            }
        }

        private void HandleClientHealRequested(float healAmount)
        {
            if (IsOwner && !IsServer)
            {
                RequestHealServerRpc(healAmount);
            }
        }

        [ServerRpc]
        private void RequestHealServerRpc(float healAmount)
        {
            if (healthComponent != null)
            {
                healthComponent.Heal(healAmount);
            }
        }

        public void SetLobbyState(bool inLobby)
        {
            isInLobby = inLobby;
            if (inLobby)
            {
                PlaceInLobbySlot();
                if (IsServer)
                {
                    var survival = GetComponent<TER.Player.Survival.PlayerSurvivalState>();
                    if (survival != null)
                        survival.ResetSurvivalOnServer();
                    else if (healthComponent != null)
                        healthComponent.ResetHealth();
                }

                if (IsOwner)
                {
                    var spectator = GetComponent<TER.Player.Survival.PlayerSpectatorController>();
                    if (spectator != null)
                        spectator.ExitSpectatorMode();
                }
            }
            ApplyVisibility();
        }

        void PlaceInLobbySlot()
        {
            int maxPlayers = 4;
            ulong ownerId = IsSpawned ? OwnerClientId : 0;
            int playerIndex = (int)(ownerId % (ulong)maxPlayers);
            float spacing = 2f;
            float xPos = (playerIndex * spacing) - ((maxPlayers - 1) * spacing / 2f);

            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            transform.position = new Vector3(xPos, 0f, 0f);
            transform.rotation = Quaternion.Euler(0, 180, 0);

            if (cc != null) cc.enabled = true;
        }

        public void ApplyVisibility()
        {
            bool isLocal = true;
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && IsSpawned)
            {
                isLocal = IsOwner;
            }

            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>(true);
            if (audioListener == null) audioListener = GetComponentInChildren<AudioListener>(true);

            var survivalState = GetComponent<TER.Player.Survival.PlayerSurvivalState>();
            bool isDead = survivalState != null && survivalState.IsCompletelyDead;
            bool isDowned = survivalState != null && survivalState.IsDowned;

            // 1. XỬ LÝ BODY MESH
            foreach (Renderer part in bodyPartsToHide)
            {
                if (part != null)
                {
                    if (isDead) part.enabled = false;
                    else if (isInLobby) part.enabled = true;
                    else part.enabled = !isLocal;
                }
            }

            // 2. XỬ LÝ CAMERA & AUDIO
            if (isInLobby)
            {
                if (playerCamera != null)
                {
                    playerCamera.enabled = false;
                    playerCamera.gameObject.SetActive(false);
                }
                if (audioListener != null) audioListener.enabled = false;
            }
            else if (!isDead)
            {
                bool spectated = TER.Player.Survival.PlayerSpectatorController.LocalSpectator != null &&
                                 TER.Player.Survival.PlayerSpectatorController.LocalSpectator.IsSpectating &&
                                 TER.Player.Survival.PlayerSpectatorController.LocalSpectator.CurrentTargetClientId == OwnerClientId;

                if (playerCamera != null)
                {
                    playerCamera.gameObject.SetActive(true);
                    playerCamera.enabled = isLocal || spectated;
                }
                if (audioListener != null) audioListener.enabled = isLocal || spectated;
            }

            // 3. XỬ LÝ SCRIPT ĐIỀU KHIỂN & CÁCH LY SCRIPT CÁ NHÂN
            bool canControl = !isInLobby && isLocal && !isDead;

            foreach (MonoBehaviour script in controlScripts)
            {
                if (script != null) script.enabled = canControl;
            }

            ToggleComponent<TER.Player.Core.PlayerMovementController>(canControl);
            ToggleComponent<TER.Player.Core.PlayerCameraController>(canControl);
            ToggleComponent<TER.Player.Animation.PlayerAnimationController>(canControl);
            ToggleComponent<TER.Interaction.PlayerInteractor>(canControl && !isDowned);
            ToggleComponent<TER.Interaction.InteractionPromptUI>(canControl);
            ToggleComponent<TER.Story.StoryInspectUI>(canControl);
            ToggleComponent<TER.Puzzles.PuzzleSession>(canControl);
            ToggleComponent<TER.TDKHOA.Items.InventoryToolbarUI>(canControl);
            ToggleComponent<TER.TDKHOA.Items.ItemDropController>(canControl && !isDowned);
            ToggleComponent<TER.PlayerSystems.SensoryDevice>(canControl && !isDowned);
            ToggleComponent<TER.Player.Systems.PlayerItemConsumer>(canControl && !isDowned);

            var flashlight = GetComponent<TER.Flashlight.FlashlightController>();
            if (flashlight != null) flashlight.SetRemoteMode(!isLocal);

            var radar = GetComponent<TER.Items.RadarSystem>();
            if (radar != null) radar.SetRemoteMode(!isLocal);

            var cc = GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.enabled = isInLobby || isLocal;
            }

            // 4. XỬ LÝ CON TRỎ CHUỘT
            if (isLocal)
            {
                if (isInLobby || PlayerInteractionLock.IsBusy)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                else
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }

        private void ToggleComponent<T>(bool state) where T : MonoBehaviour
        {
            T comp = GetComponent<T>();
            if (comp != null) comp.enabled = state;
        }
    }
}