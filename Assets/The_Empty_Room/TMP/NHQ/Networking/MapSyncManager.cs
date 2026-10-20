using System.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TER.Generator
{
    [RequireComponent(typeof(NetworkObject))]
    public class MapSyncManager : NetworkBehaviour
    {
        public NetworkVariable<int> networkedSeed = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        [Header("Kéo WorldGenerator vào đây")]
        [SerializeField] private WorldGenerator worldGenerator;

        // Cờ đánh dấu để tránh việc Gen Map 2 lần
        private bool hasTriggered = false;

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                // Host đợi 0.5s rồi mới nhét Seed vào mạng để tránh kẹt tín hiệu
                StartCoroutine(HostSetSeedDelay());
            }

            networkedSeed.OnValueChanged += OnSeedReceived;

            if (networkedSeed.Value > 0)
            {
                TriggerOnce(networkedSeed.Value);
            }
        }

        private IEnumerator HostSetSeedDelay()
        {
            yield return new WaitForSeconds(0.5f);
            networkedSeed.Value = TER.Services.SessionManager.TargetSeed;
        }

        public override void OnNetworkDespawn()
        {
            networkedSeed.OnValueChanged -= OnSeedReceived;
        }

        private void OnSeedReceived(int previousValue, int newValue)
        {
            if (newValue > 0)
            {
                TriggerOnce(newValue);
            }
        }

        private void TriggerOnce(int syncedSeed)
        {
            if (hasTriggered) return;
            hasTriggered = true;

            StartCoroutine(TriggerGenerationRoutine(syncedSeed));
        }

        // --- LUỒNG CHẠY TUẦN TỰ TRÁNH LỖI MẠNG ---
        private IEnumerator TriggerGenerationRoutine(int syncedSeed)
        {
            // 1. TẮT GIAO DIỆN SẢNH (UI)
            // Lệnh (true) giúp tìm quét sâu cả những UI đang bị lấp hoặc khóa
            var lobbyUI = FindObjectOfType<TER.UI.MultiplayerUIManager>(true);
            if (lobbyUI != null)
            {
                lobbyUI.gameObject.SetActive(false);
            }

            // 2. RA LỆNH ĐẺ MAP
            if (worldGenerator != null)
            {
                worldGenerator.StartGenerationWithSeed(syncedSeed);
            }

            // 3. CHỜ 1 GIÂY ĐỂ ĐẢM BẢO NHÂN VẬT ĐÃ ĐƯỢC MẠNG BÊ SANG TỚI NƠI
            yield return new WaitForSeconds(1.0f);

            // 4. TÌM VÀ ĐÁNH THỨC CAMERA CỦA NHÂN VẬT
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.SpawnManager != null)
            {
                var localPlayer = NetworkManager.Singleton.SpawnManager.GetLocalPlayerObject();
                if (localPlayer != null)
                {
                    var visibility = localPlayer.GetComponent<TER.Player.Visibility.PlayerVisibilityController>();
                    if (visibility != null)
                    {
                        visibility.SetLobbyState(false);
                        Debug.Log("<color=green>[MapSyncManager] Đã bật Camera thành công!</color>");
                    }
                }
                else
                {
                    Debug.LogWarning("[MapSyncManager] Vẫn chưa tìm thấy Player(Clone) do mạng quá chậm!");
                }
            }
        }
    }
}