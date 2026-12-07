using TER.Flags;
using UnityEngine;

namespace TER.TDKHOA.Level29_Urania
{
    /// <summary>
    /// Shared helper for emitting Level 29 Urania mission signals without redundant multi-path dispatch.
    /// </summary>
    internal static class UraniaSignalUtility
    {
        private static GameFlagStore cachedFlagStore;
        private static MissionManager cachedMissionManager;

        public static GameFlagStore ResolveFlagStore(GameFlagStore preferred = null)
        {
            if (preferred != null)
            {
                cachedFlagStore = preferred;
                return cachedFlagStore;
            }

            if (cachedFlagStore == null)
                cachedFlagStore = GameFlagStore.FindActiveStore();

            return cachedFlagStore;
        }

        public static void Emit(
            string signal,
            MissionEventChannel eventChannel,
            GameFlagStore preferredFlags = null)
        {
            if (string.IsNullOrEmpty(signal))
                return;

            GameFlagStore flags = ResolveFlagStore(preferredFlags);
            bool hadFlag = flags != null && flags.Has(signal);
            flags?.Set(signal);

            // GameFlagStore.Set already forwards to MissionManager -> MissionEventChannel when active.
            // Raise directly only when no store exists, the flag was already set, or no MissionManager bridges it.
            if (flags == null || hadFlag)
            {
                if (eventChannel != null)
                    eventChannel.Raise(signal);
                else
                    ResolveMissionManager()?.ReceiveSignal(signal);
            }
            else if (eventChannel != null && ResolveMissionManager() == null)
            {
                eventChannel.Raise(signal);
            }
        }

        private static MissionManager ResolveMissionManager()
        {
            if (cachedMissionManager == null)
                cachedMissionManager = Object.FindFirstObjectByType<MissionManager>();

            return cachedMissionManager;
        }
    }
}
