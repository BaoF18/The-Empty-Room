using System.Collections;
using UnityEngine;

namespace TER.UI
{
    /// <summary>
    /// Script kiểm tra và quản lý HUD của Player cùng Con trỏ chuột:
    /// 1. Tự động tìm GameObject có tag "Player" trong Scene.
    /// 2. Truy cập vào object con tìm "PlayerHUD_Canvas", sau đó tìm "HealthBackground" và tắt (SetActive = false).
    /// 3. Luôn đảm bảo con trỏ chuột (Cursor) luôn hiển thị và không bị khóa vào giữa màn hình.
    /// 4. Hỗ trợ cả trường hợp Player sinh ra sau (Dynamic Spawn / World Generator).
    /// </summary>
    public class PlayerHUDController : MonoBehaviour
    {
        [Header("Cấu hình Tìm Player & HUD")]
        [Tooltip("Tag của nhân vật Player trong scene")]
        [SerializeField] private string playerTag = "Player";

        [Tooltip("Tên object Canvas HUD nằm dưới Player")]
        [SerializeField] private string hudCanvasName = "PlayerHUD_Canvas";

        [Tooltip("Tên object hình nền máu cần tắt")]
        [SerializeField] private string healthBackgroundName = "HealthBackground";

        [Tooltip("Có tự động tắt HealthBackground khi tìm thấy không")]
        [SerializeField] private bool hideHealthBackground = true;

        [Header("Cấu hình Con Trỏ Chuột (Cursor)")]
        [Tooltip("Luôn giữ con trỏ chuột hiển thị trên màn hình, không bị khóa")]
        [SerializeField] private bool keepCursorAlwaysVisible = true;

        [Header("Kiểm tra tự động nếu Player xuất hiện trễ")]
        [Tooltip("Liên tục quét tìm Player nếu chưa xuất hiện ngay đầu Scene (vd: World Generator sinh Player sau)")]
        [SerializeField] private bool pollUntilFound = true;
        [SerializeField] private float pollInterval = 0.5f;

        // Trạng thái runtime
        private GameObject playerObj;
        private GameObject healthBackgroundObj;
        private bool hasDisabledHUD = false;
        private Coroutine pollRoutine;

        private void Start()
        {
            ApplyCursorSettings();
            CheckAndDisableHealthHUD();

            if (pollUntilFound && !hasDisabledHUD)
            {
                pollRoutine = StartCoroutine(PollForPlayerRoutine());
            }
        }

        private void LateUpdate()
        {
            // Đặt trong LateUpdate để ghi đè mọi script Camera/Movement khác cố tình khóa chuột
            if (keepCursorAlwaysVisible)
            {
                ApplyCursorSettings();
            }
        }

        /// <summary>
        /// Luôn ép con trỏ chuột hiển thị và mở khóa
        /// </summary>
        public void ApplyCursorSettings()
        {
            if (Cursor.lockState != CursorLockMode.None)
            {
                Cursor.lockState = CursorLockMode.None;
            }

            if (!Cursor.visible)
            {
                Cursor.visible = true;
            }
        }

        /// <summary>
        /// Hàm chính kiểm tra và tắt HealthBackground dưới PlayerHUD_Canvas
        /// </summary>
        [ContextMenu("Check and Disable Health HUD")]
        public void CheckAndDisableHealthHUD()
        {
            if (playerObj == null)
            {
                playerObj = GameObject.FindWithTag(playerTag);
            }

            if (playerObj == null)
            {
                return;
            }

            // 1. Tìm object PlayerHUD_Canvas trong tất cả các con của Player (kể cả object đang inactive)
            Transform hudCanvasTransform = FindChildRecursive(playerObj.transform, hudCanvasName);
            if (hudCanvasTransform == null)
            {
                return;
            }

            // 2. Tìm object HealthBackground bên trong PlayerHUD_Canvas
            Transform healthBgTransform = FindChildRecursive(hudCanvasTransform, healthBackgroundName);
            if (healthBgTransform != null)
            {
                healthBackgroundObj = healthBgTransform.gameObject;

                if (hideHealthBackground)
                {
                    healthBackgroundObj.SetActive(false);
                    hasDisabledHUD = true;
                    Debug.Log($"<color=green><b>[PlayerHUDController]</b> Đã tìm thấy và TẮT thành công '{healthBackgroundName}' thuộc '{hudCanvasName}'!</color>");
                }
            }
            else
            {
                Debug.LogWarning($"[PlayerHUDController] Tìm thấy '{hudCanvasName}' nhưng không tìm thấy con '{healthBackgroundName}'!");
            }
        }

        /// <summary>
        /// Coroutine quét tìm Player theo chu kỳ nếu Player chưa xuất hiện ngay từ đầu
        /// </summary>
        private IEnumerator PollForPlayerRoutine()
        {
            while (!hasDisabledHUD)
            {
                yield return new WaitForSeconds(pollInterval);
                CheckAndDisableHealthHUD();
            }
            pollRoutine = null;
        }

        /// <summary>
        /// Tìm kiếm đệ quy một transform con theo tên (không phân biệt độ sâu cấp bậc)
        /// </summary>
        private Transform FindChildRecursive(Transform parent, string childName)
        {
            if (parent == null) return null;

            // Kiểm tra các con trực tiếp trước
            Transform directChild = parent.Find(childName);
            if (directChild != null) return directChild;

            // Quét sâu vào tất cả các nhánh con cháu
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name == childName)
                {
                    return child;
                }

                Transform result = FindChildRecursive(child, childName);
                if (result != null)
                {
                    return result;
                }
            }

            return null;
        }

        // =========================================================================
        // PUBLIC APIS: CÓ THỂ GỌI TỪ SCRIPT KHÁC HOẶC TỪ INSPECTOR
        // =========================================================================

        public void SetHealthHUDActive(bool active)
        {
            if (healthBackgroundObj == null)
            {
                CheckAndDisableHealthHUD();
            }

            if (healthBackgroundObj != null)
            {
                healthBackgroundObj.SetActive(active);
                hideHealthBackground = !active;
            }
        }

        public void SetCursorAlwaysVisible(bool visible)
        {
            keepCursorAlwaysVisible = visible;
            if (visible)
            {
                ApplyCursorSettings();
            }
        }
    }
}

