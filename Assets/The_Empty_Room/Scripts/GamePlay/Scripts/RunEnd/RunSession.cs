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
    }
}
