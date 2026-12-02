using System;
using UnityEngine;

namespace TER.Player.Core
{
    /// <summary>
    /// Blocks movement and look while inspect/puzzle UI is open.
    /// </summary>
    public static class PlayerInteractionLock
    {
        public static bool IsBusy { get; private set; }

        public static bool EscapeHandledThisFrame => escapeFrame == Time.frameCount;

        public static bool TabHandledThisFrame => tabFrame == Time.frameCount;

        /// <summary>
        /// Raised when an active gameplay interruption (e.g., enemy grab/jumpscare or player downed)
        /// requires open minigames and world interactions to close immediately.
        /// </summary>
        public static event Action OnForceInterrupt;

        static int escapeFrame = -1;
        static int tabFrame = -1;

        public static void SetBusy(bool busy)
        {
            IsBusy = busy;
        }

        public static void ConsumeEscape()
        {
            escapeFrame = Time.frameCount;
        }

        public static void ConsumeTab()
        {
            tabFrame = Time.frameCount;
        }

        /// <summary>
        /// Notifies all active interactions/minigames to close cleanly and clears the busy lock.
        /// </summary>
        public static void ForceInterruptAll()
        {
            OnForceInterrupt?.Invoke();
            IsBusy = false;
        }
    }
}
