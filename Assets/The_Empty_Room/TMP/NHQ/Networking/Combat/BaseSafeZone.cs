using System.Collections.Generic;
using UnityEngine;

namespace TER.Combat
{
    /// <summary>
    /// Khu vực Căn cứ (Base) an toàn tuyệt đối (GDD Mục 2).
    /// - Người chơi đứng trong vùng này không nhận sát thương.
    /// - Quái vật không chọn mục tiêu trong Base và tự lùi ra nếu tiến vào mép vùng.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class BaseSafeZone : MonoBehaviour
    {
        public static readonly List<BaseSafeZone> ActiveZones = new List<BaseSafeZone>();

        private BoxCollider zoneCollider;

        private void Awake()
        {
            zoneCollider = GetComponent<BoxCollider>();
            if (zoneCollider != null)
                zoneCollider.isTrigger = true;
        }

        private void OnEnable()
        {
            if (!ActiveZones.Contains(this))
                ActiveZones.Add(this);
        }

        private void OnDisable()
        {
            ActiveZones.Remove(this);
        }

        public bool ContainsPoint(Vector3 worldPos)
        {
            if (zoneCollider == null)
                return false;

            return zoneCollider.bounds.Contains(worldPos);
        }

        public Vector3 GetNearestExitPoint(Vector3 fromPos, float extraMargin = 2.0f)
        {
            Bounds b = zoneCollider.bounds;
            Vector3 center = b.center;
            Vector3 dir = fromPos - center;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f)
                dir = Vector3.forward;
            dir.Normalize();

            float halfExtent = Mathf.Max(b.extents.x, b.extents.z) + extraMargin;
            Vector3 exit = center + dir * halfExtent;
            exit.y = fromPos.y;
            return exit;
        }

        public static bool IsPositionSafe(Vector3 worldPos)
        {
            for (int i = 0; i < ActiveZones.Count; i++)
            {
                BaseSafeZone zone = ActiveZones[i];
                if (zone != null && zone.isActiveAndEnabled && zone.ContainsPoint(worldPos))
                    return true;
            }
            return false;
        }

        public static bool TryGetSafeZoneAt(Vector3 worldPos, out BaseSafeZone foundZone)
        {
            for (int i = 0; i < ActiveZones.Count; i++)
            {
                BaseSafeZone zone = ActiveZones[i];
                if (zone != null && zone.isActiveAndEnabled && zone.ContainsPoint(worldPos))
                {
                    foundZone = zone;
                    return true;
                }
            }
            foundZone = null;
            return false;
        }

        private void OnDrawGizmosSelected()
        {
            BoxCollider col = GetComponent<BoxCollider>();
            if (col == null) return;

            Gizmos.color = new Color(0.1f, 0.9f, 0.3f, 0.25f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(col.center, col.size);
            Gizmos.color = new Color(0.1f, 1f, 0.3f, 0.9f);
            Gizmos.DrawWireCube(col.center, col.size);
        }
    }
}

