using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Gắn component này trực tiếp lên prefab hoặc GameObject UraniaRoom.
    /// Tự động Bake NavMesh RIÊNG BIỆT CHỈ CHO CĂN PHÒNG URANIAROOM,
    /// hoàn toàn không đụng chạm hay phụ thuộc vào WorldBuilder / Mê cung bên ngoài.
    /// </summary>
    [RequireComponent(typeof(NavMeshSurface))]
    public class UraniaRoomNavMesh : MonoBehaviour
    {
        [Header("Bake Settings")]
        [Tooltip("Tự động Bake lại NavMesh cho phòng ngay khi phòng được sinh ra/kích hoạt")]
        [SerializeField] private bool bakeOnStart = true;

        [Tooltip("Chỉ thu thập đồ đạc và sàn là con của căn phòng này")]
        [SerializeField] private CollectObjects collectObjects = CollectObjects.Children;

        [Tooltip("Sử dụng Physics Colliders hay Render Meshes để tạo sàn đi")]
        [SerializeField] private NavMeshCollectGeometry geometrySource = NavMeshCollectGeometry.PhysicsColliders;

        private NavMeshSurface navMeshSurface;

        private void Reset()
        {
            SetupSurface();
        }

        private void Awake()
        {
            SetupSurface();
        }

        private void Start()
        {
            if (bakeOnStart)
            {
                BakeRoomNavMesh();
            }
        }

        private void SetupSurface()
        {
            if (navMeshSurface == null)
            {
                navMeshSurface = GetComponent<NavMeshSurface>();
            }

            if (navMeshSurface != null)
            {
                // CẤU HÌNH CỐT LÕI: Chỉ bake cho các Object CON bên trong UraniaRoom
                navMeshSurface.collectObjects = collectObjects;
                navMeshSurface.useGeometry = geometrySource;
            }
        }

        /// <summary>
        /// Gọi lệnh Bake NavMesh cho riêng phòng này ngay lập tức.
        /// Có thể click chuột phải gọi trong Editor hoặc gọi bằng code.
        /// </summary>
        [ContextMenu("Bake Room NavMesh Now")]
        public void BakeRoomNavMesh()
        {
            SetupSurface();

            if (navMeshSurface != null)
            {
                navMeshSurface.BuildNavMesh();
                Debug.Log($"[UraniaRoomNavMesh] ĐÃ BAKE THÀNH CÔNG NAVMESH RIÊNG CHO PHÒNG '{name}'!", this);
            }
        }
    }
}
