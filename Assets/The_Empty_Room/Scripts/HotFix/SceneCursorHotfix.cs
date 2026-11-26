using UnityEngine;

namespace TER.HotFix
{
    /// <summary>
    /// Ensures the mouse cursor visibility and lock state match the configured mode
    /// for UI/menu scenes without requiring per-frame Update polling.
    /// </summary>
    public class SceneCursorHotfix : MonoBehaviour
    {
        [Header("Cursor Settings")]
        [Tooltip("True: always show and unlock the cursor for UI interaction. False: hide and lock the cursor.")]
        [SerializeField] private bool showCursor = true;

        private void Awake()
        {
            ApplyCursorState();
        }

        private void OnEnable()
        {
            ApplyCursorState();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
            {
                ApplyCursorState();
            }
        }

        /// <summary>
        /// Checks current cursor state and updates visibility and lock mode to match <see cref="showCursor"/>.
        /// </summary>
        [ContextMenu("Apply Cursor State")]
        public void ApplyCursorState()
        {
            if (showCursor)
            {
                if (!Cursor.visible)
                {
                    Cursor.visible = true;
                }

                if (Cursor.lockState != CursorLockMode.None)
                {
                    Cursor.lockState = CursorLockMode.None;
                }
            }
            else
            {
                if (Cursor.visible)
                {
                    Cursor.visible = false;
                }

                if (Cursor.lockState != CursorLockMode.Locked)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                }
            }
        }

        /// <summary>
        /// Sets the desired cursor mode at runtime (e.g., from a UI Button OnClick) and applies it immediately.
        /// </summary>
        public void SetShowCursor(bool visible)
        {
            showCursor = visible;
            ApplyCursorState();
        }

        /// <summary>
        /// Toggles between showing/unlocking and hiding/locking the cursor.
        /// </summary>
        [ContextMenu("Toggle Cursor")]
        public void ToggleCursor()
        {
            SetShowCursor(!showCursor);
        }
    }
}

