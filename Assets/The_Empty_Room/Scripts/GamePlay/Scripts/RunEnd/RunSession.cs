using System;
using UnityEngine;

namespace TER.RunEnd
{
    [DisallowMultipleComponent]
    [AddComponentMenu("TER/Run End/Run Session")]
    public class RunSession : MonoBehaviour
    {
        public static RunSession Instance { get; private set; }

        public bool HasEnded { get; private set; }

        public event Action<string> Ended;

        /// <summary>
        /// Optional handler for in-place respawn when the player clicks Retry on GameOverScreen.
        /// Return true if in-place respawn was handled so GameOverScreen skips reloading the scene.
        /// </summary>
        public event Func<bool> InPlaceRetryRequested;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("Scene đã có RunSession. Component này sẽ tắt.", this);
                enabled = false;
                return;
            }

            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void RequestEnd(string message)
        {
            if (!isActiveAndEnabled || HasEnded)
                return;

            HasEnded = true;
            if (string.IsNullOrWhiteSpace(message))
                message = "Bạn đã thua.";

            Ended?.Invoke(message);
        }

        /// <summary>
        /// Resets the ended flag so subsequent deaths in the same scene can trigger the Game Over flow again.
        /// </summary>
        public void ResetSession()
        {
            HasEnded = false;
        }

        /// <summary>
        /// Invokes any registered in-place retry handler. Returns true if a handler consumed the retry.
        /// </summary>
        public bool TryRequestInPlaceRetry()
        {
            if (InPlaceRetryRequested == null)
                return false;

            Delegate[] handlers = InPlaceRetryRequested.GetInvocationList();
            for (int i = 0; i < handlers.Length; i++)
            {
                if (handlers[i] is Func<bool> handler && handler())
                    return true;
            }

            return false;
        }
    }
}
