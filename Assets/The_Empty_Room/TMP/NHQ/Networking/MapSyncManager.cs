using Unity.Netcode;
using UnityEngine;

namespace TER.Generator
{
    [RequireComponent(typeof(NetworkObject))]
    public class MapSyncManager : NetworkBehaviour
    {
        // Biến mạng lưu Seed (Mọi người đều được đọc, nhưng chỉ Server/Host được quyền ghi)
        public NetworkVariable<int> networkedSeed = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        [Header("Kéo WorldGenerator vào đây")]
        [SerializeField] private WorldGenerator worldGenerator;

        public override void OnNetworkSpawn()
        {
            // Nếu mình là Host, lấy cái Seed vừa tạo ở Sảnh nhét vào mạng để truyền đi
            if (IsServer)
            {
                networkedSeed.Value = TER.Services.SessionManager.TargetSeed;
            }

            // Client và Host cùng vểnh tai nghe xem Seed có thay đổi không
            networkedSeed.OnValueChanged += OnSeedReceived;

            // Đề phòng trường hợp mạng load quá nhanh (Seed đã có sẵn)
            if (networkedSeed.Value > 0)
            {
                TriggerGeneration(networkedSeed.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            networkedSeed.OnValueChanged -= OnSeedReceived;
        }

        private void OnSeedReceived(int previousValue, int newValue)
        {
            if (newValue > 0)
            {
                TriggerGeneration(newValue);
            }
        }

        private void TriggerGeneration(int syncedSeed)
        {
            if (worldGenerator != null)
            {
                worldGenerator.StartGenerationWithSeed(syncedSeed);
            }
        }
    }
}