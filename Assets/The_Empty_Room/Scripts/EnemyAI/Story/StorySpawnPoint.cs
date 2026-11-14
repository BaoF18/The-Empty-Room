using UnityEngine;

namespace TER.EnemyAI
{
    /// <summary>
    /// Điểm spawn ambient. Đặt trong prefab phòng story để điểm đi theo phòng khi map được dựng.
    /// Gọi SetAvailable(false) khi phòng đã xong để director không đẻ lại chỗ đó.
    /// </summary>
    [AddComponentMenu("The Empty Room/Story Spawn Point")]
    public class StorySpawnPoint : MonoBehaviour
    {
        [Tooltip("Tầng cố định. -1 thì lấy theo vị trí Y và floorHeight của director.")]
        [SerializeField] private int floorIndexOverride = -1;

        [SerializeField] private bool available = true;

        public bool IsUsable => isActiveAndEnabled && available;

        public void SetAvailable(bool value)
        {
            available = value;
        }

        public int ResolveFloor(float floorHeight)
        {
            if (floorIndexOverride >= 0)
                return floorIndexOverride;

            float height = floorHeight > 0.01f ? floorHeight : 5f;
            return Mathf.RoundToInt(transform.position.y / height);
        }

        void OnEnable()
        {
            Register();
        }

        void Start()
        {
            Register();
        }

        void OnDisable()
        {
            if (StoryEnemyDirector.Instance != null)
                StoryEnemyDirector.Instance.UnregisterPoint(this);
        }

        void Register()
        {
            if (StoryEnemyDirector.Instance != null)
                StoryEnemyDirector.Instance.RegisterPoint(this);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = available
                ? new Color(0.2f, 0.85f, 0.35f, 0.9f)
                : new Color(0.9f, 0.25f, 0.2f, 0.7f);
            Gizmos.DrawWireSphere(transform.position, 0.45f);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward * 1.2f);

#if UNITY_EDITOR
            UnityEditor.Handles.Label(
                transform.position + Vector3.up * 0.6f,
                available ? "Spawn" : "Spawn tắt");
#endif
        }
    }
}
