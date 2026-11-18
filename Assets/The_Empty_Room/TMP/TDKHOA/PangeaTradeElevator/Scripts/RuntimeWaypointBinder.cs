using UnityEngine;

namespace TER.TDKHOA.PangeaTrade
{
    /// <summary>
    /// Gắn lên GameObject chứa TargetWaypoint để tự động dò tìm Transform của mục tiêu
    /// theo tên (GameObject Name) khi bản đồ được sinh ra tại Runtime bởi WorldGenerator.
    /// </summary>
    [RequireComponent(typeof(TargetWaypoint))]
    public class RuntimeWaypointBinder : MonoBehaviour
    {
        [Header("Target Search Settings")]
        [Tooltip("Tên chính xác của GameObject cần trỏ tới (ví dụ: BUTON1, BUTON2, BUTON3, NPC_Pangea_Trade, Elevator_Broken_Trigger)")]
        [SerializeField] private string targetGameObjectName = "BUTON1";

        [Tooltip("Tần suất thử tìm lại (giây) phòng trường hợp WorldGenerator mất vài giây để sinh xong mê cung")]
        [SerializeField] private float retryInterval = 1.0f;

        [Tooltip("Giới hạn thời gian tối đa để thử tìm kiếm (giây)")]
        [SerializeField] private float maxSearchTimeout = 30.0f;

        private TargetWaypoint waypoint;
        private float nextRetryTime;
        private float searchStartTime;
        private bool isBound = false;

        private void Awake()
        {
            waypoint = GetComponent<TargetWaypoint>();
            searchStartTime = Time.time;
        }

        private void Update()
        {
            if (isBound) return;

            if (Time.time >= nextRetryTime)
            {
                nextRetryTime = Time.time + retryInterval;
                TryBindTarget();

                if (Time.time - searchStartTime > maxSearchTimeout)
                {
                    // Hết thời gian tìm kiếm
                    enabled = false;
                }
            }
        }

        private void TryBindTarget()
        {
            if (string.IsNullOrWhiteSpace(targetGameObjectName) || waypoint == null) return;

            GameObject targetObj = GameObject.Find(targetGameObjectName);
            if (targetObj == null)
            {
                var allTransforms = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                foreach (var t in allTransforms)
                {
                    if (t == null) continue;
                    string n = t.name;
                    if (n.Equals(targetGameObjectName, System.StringComparison.OrdinalIgnoreCase) ||
                        n.StartsWith(targetGameObjectName + "(Clone)", System.StringComparison.OrdinalIgnoreCase) ||
                        n.StartsWith(targetGameObjectName + " ", System.StringComparison.OrdinalIgnoreCase))
                    {
                        targetObj = t.gameObject;
                        break;
                    }
                }
            }

            if (targetObj == null)
            {
                if (targetGameObjectName.Equals("ThatHoleOne", System.StringComparison.OrdinalIgnoreCase) ||
                    targetGameObjectName.Equals("Sinkhole", System.StringComparison.OrdinalIgnoreCase) ||
                    targetGameObjectName.Equals("Hole", System.StringComparison.OrdinalIgnoreCase))
                {
                    var sink = FindFirstObjectByType<SinkholeController>();
                    if (sink != null) targetObj = sink.gameObject;
                }
            }

            if (targetObj != null)
            {
                waypoint.SetTarget(targetObj.transform);
                isBound = true;
                Debug.Log($"<color=#33FF33>[WAYPOINT BINDER]</color> Đã tự động gán target '{targetObj.name}' cho Waypoint '{gameObject.name}' thành công!");
                enabled = false;
            }
        }
    }
}

