using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace TER.Auth
{
    /// <summary>
    /// Reusable component that adds a cooldown timer to a UI Button.
    /// Automatically disables the button and updates button text during cooldown.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class CooldownButton : MonoBehaviour
    {
        [Header("UI References")]
        [Tooltip("Text on the button to update with countdown.")]
        [SerializeField] private TMP_Text buttonText;

        [Header("Cooldown Settings")]
        [Tooltip("Default text when the button is ready to click.")]
        [SerializeField] private string defaultText = "Gửi lại mã";

        [Tooltip("Format for countdown text. {0} will be replaced by remaining seconds.")]
        [SerializeField] private string countdownFormat = "Gửi lại ({0}s)";

        [Tooltip("Default cooldown duration in seconds.")]
        [SerializeField] private int cooldownDuration = 30;

        private Button _button;
        private Coroutine _coroutine;

        private void Awake()
        {
            _button = GetComponent<Button>();
            if (buttonText == null)
            {
                buttonText = GetComponentInChildren<TMP_Text>();
            }
        }

        private void OnDisable()
        {
            ResetCooldown();
        }

        /// <summary>
        /// Starts the cooldown countdown.
        /// </summary>
        public void StartCooldown(int duration = -1)
        {
            int time = duration > 0 ? duration : cooldownDuration;
            if (_coroutine != null)
            {
                StopCoroutine(_coroutine);
            }
            _coroutine = StartCoroutine(CooldownRoutine(time));
        }

        /// <summary>
        /// Resets the button back to its active, clickable state.
        /// </summary>
        public void ResetCooldown()
        {
            if (_coroutine != null)
            {
                StopCoroutine(_coroutine);
                _coroutine = null;
            }

            if (_button != null)
            {
                _button.interactable = true;
            }

            if (buttonText != null)
            {
                buttonText.text = defaultText;
            }
        }

        private IEnumerator CooldownRoutine(int time)
        {
            if (_button != null)
            {
                _button.interactable = false;
            }

            while (time > 0)
            {
                if (buttonText != null)
                {
                    buttonText.text = string.Format(countdownFormat, time);
                }
                yield return new WaitForSeconds(1f);
                time--;
            }

            ResetCooldown();
        }
    }
}
