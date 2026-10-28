using System;
using System.Collections.Generic;
using TER.Flags;
using UnityEngine;

namespace TER.RunEnd
{
    [DisallowMultipleComponent]
    [AddComponentMenu("TER/Run End/Signal Trigger")]
    public class SignalRunEndTrigger : RunEndTrigger
    {
        [Tooltip("Kênh signal của nhiệm vụ. Để trống nếu chỉ nghe flag.")]
        [SerializeField] private MissionEventChannel eventChannel;

        [Tooltip("Nghe GameFlagStore.FlagSet.")]
        [SerializeField] private bool listenToFlagStore = true;

        [SerializeField] private RunEndSignal[] signals = Array.Empty<RunEndSignal>();

        private void OnEnable()
        {
            if (eventChannel != null)
                eventChannel.OnSignalRaised += OnSignal;

            if (listenToFlagStore)
                GameFlagStore.FlagSet += OnSignal;
        }

        private void OnDisable()
        {
            if (eventChannel != null)
                eventChannel.OnSignalRaised -= OnSignal;

            if (listenToFlagStore)
                GameFlagStore.FlagSet -= OnSignal;
        }

        public void CollectSignalIds(ICollection<string> destination)
        {
            if (destination == null || signals == null)
                return;

            for (int i = 0; i < signals.Length; i++)
            {
                if (!string.IsNullOrEmpty(signals[i].signalId))
                    destination.Add(signals[i].signalId);
            }
        }

        private void OnSignal(string signalId)
        {
            if (string.IsNullOrEmpty(signalId) || signals == null)
                return;

            for (int i = 0; i < signals.Length; i++)
            {
                RunEndSignal entry = signals[i];
                if (!string.Equals(entry.signalId, signalId, StringComparison.Ordinal))
                    continue;

                RequestEnd(entry.message);
                return;
            }
        }
    }

    [Serializable]
    public struct RunEndSignal
    {
        public string signalId;

        [TextArea(1, 3)]
        [Tooltip("Để trống thì dùng câu Message của trigger.")]
        public string message;
    }
}
