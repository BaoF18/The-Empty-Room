using TER.MiniGame.SafeKeypad.UI;
using TER.Story;
using UnityEngine;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Emits the safe-keypad-closed mission signal and shows a hint when the player closes the SafeKeypadUI.
    /// </summary>
    public class UraniaSafeKeypadSignal : MonoBehaviour
    {
        [Header("Safe Keypad UI")]
        [SerializeField] private SafeKeypadUI keypadUI;

        [Header("Mission Signal")]
        [SerializeField] private string completionSignal = "signal.urania.safe_keypad_closed";
        [SerializeField] private MissionEventChannel missionEventChannel;
        [SerializeField] private bool triggerOnce = true;

        [Header("Feedback")]
        [TextArea(1, 3)]
        [SerializeField] private string hintMessage = "Két sắt yêu cầu mã bảo mật 4 chữ số... Mình cần tìm manh mối mật mã quanh căn phòng.";

        private bool hasTriggered;
        private bool wasOpen;

        private void Awake()
        {
            if (keypadUI == null)
            {
                keypadUI = GetComponent<SafeKeypadUI>()
                    ?? GetComponentInChildren<SafeKeypadUI>(true)
                    ?? FindFirstObjectByType<SafeKeypadUI>(FindObjectsInactive.Include);
            }

            if (keypadUI != null)
                keypadUI.OnCloseRequested += HandleCloseRequested;
        }

        private void OnDestroy()
        {
            if (keypadUI != null)
                keypadUI.OnCloseRequested -= HandleCloseRequested;
        }

        private void Update()
        {
            if (keypadUI == null || (triggerOnce && hasTriggered))
                return;

            // Fallback detection in case the UI closes without invoking OnCloseRequested.
            if (keypadUI.IsOpen)
            {
                wasOpen = true;
            }
            else if (wasOpen)
            {
                wasOpen = false;
                TriggerCompletion();
            }
        }

        private void HandleCloseRequested()
        {
            wasOpen = false;
            TriggerCompletion();
        }

        /// <summary>
        /// Emits the completion signal and displays the hint message.
        /// </summary>
        public void TriggerCompletion()
        {
            if (triggerOnce && hasTriggered)
                return;

            hasTriggered = true;
            UraniaSignalUtility.Emit(completionSignal, missionEventChannel);

            if (!string.IsNullOrEmpty(hintMessage))
                StoryFeedback.Notify(null, hintMessage);
        }
    }
}
