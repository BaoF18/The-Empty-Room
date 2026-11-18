using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;
using TER.Generator;

namespace TER.TDKHOA.PangeaTrade
{
    /// <summary>
    /// Tự động Bake NavMesh cho Mê Cung được sinh ra bởi WorldGenerator tại Runtime.
    /// Đảm bảo các NPC như Pangea và quái vật có NavMesh hợp lệ để di chuyển,
    /// đồng thời loại trừ Layer 'Door' để NPC có thể đi qua cửa thông suốt.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshSurface))]
    public class RuntimeNavMeshBuilder : MonoBehaviour
    {
        private static RuntimeNavMeshBuilder instance;
        private NavMeshSurface navMeshSurface;
        private bool isBaking = false;

        public static RuntimeNavMeshBuilder Instance => instance;

        private void Awake()
        {
            instance = this;
            navMeshSurface = GetComponent<NavMeshSurface>();
        }

        private IEnumerator Start()
        {
            WorldGenerator worldGen = FindFirstObjectByType<WorldGenerator>();

            // Chờ WorldGenerator xây xong bản đồ
            while (worldGen == null || !worldGen.IsReady)
            {
                if (worldGen == null)
                    worldGen = FindFirstObjectByType<WorldGenerator>();

                yield return null;
            }

            // Chờ thêm 1 frame cuối để các Story Room Prefabs khởi tạo đầy đủ Colliders
            yield return new WaitForEndOfFrame();

            BuildNavMesh();
        }

        /// <summary>
        /// Thực hiện Bake lại NavMesh tại Runtime
        /// </summary>
        public void BuildNavMesh()
        {
            if (isBaking) return;
            isBaking = true;

            if (navMeshSurface == null)
                navMeshSurface = GetComponent<NavMeshSurface>() ?? gameObject.AddComponent<NavMeshSurface>();

            navMeshSurface.collectObjects = CollectObjects.All;
            navMeshSurface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;

            // Thu thập các vật cản hợp lệ: Sàn, Tường, Mặc định, Tủ
            // ĐẶC BIỆT: Không thu thập layer "Door" để lối vào phòng Trade và các phòng luôn có NavMesh liên tục
            int mask = LayerMask.GetMask("Ground", "Wall", "Default", "Wardrobes");
            if (mask == 0)
                mask = ~LayerMask.GetMask("Door", "Player", "UI", "Ignore Raycast");

            navMeshSurface.layerMask = mask;

            Debug.Log("<color=cyan>[RUNTIME NAVMESH]</color> Đang bake NavMesh cho Mê Cung tại Runtime...");
            navMeshSurface.BuildNavMesh();
            Debug.Log("<color=green>[RUNTIME NAVMESH]</color> Bake NavMesh thành công!");

            // Đặt tất cả NavMeshAgent (bao gồm NPC Pangea) lên NavMesh vừa bake
            PlaceAgentsOnNavMesh();

            isBaking = false;
        }

        private void PlaceAgentsOnNavMesh()
        {
            NavMeshAgent[] allAgents = FindObjectsByType<NavMeshAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (NavMeshAgent agent in allAgents)
            {
                if (agent == null) continue;

                if (NavMesh.SamplePosition(agent.transform.position, out NavMeshHit hit, 5.0f, NavMesh.AllAreas))
                {
                    if (agent.enabled)
                    {
                        agent.Warp(hit.position);
                    }
                    else
                    {
                        agent.transform.position = hit.position;
                    }

                    Debug.Log($"<color=green>[RUNTIME NAVMESH]</color> Đã định vị Agent '{agent.gameObject.name}' lên NavMesh tại {hit.position}");
                }
                else
                {
                    Debug.LogWarning($"[RUNTIME NAVMESH] Không tìm thấy điểm NavMesh gần Agent '{agent.gameObject.name}'!");
                }
            }
        }

        /// <summary>
        /// Hàm tiện ích để gọi bake lại bất kỳ lúc nào từ các script khác
        /// </summary>
        public static void Rebake()
        {
            if (instance != null)
                instance.BuildNavMesh();
        }
    }
}

