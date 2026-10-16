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

        static int escapeFrame = -1;

        public static void SetBusy(bool busy)
        {
            IsBusy = busy;
        }

        public static void ConsumeEscape()
        {
            escapeFrame = Time.frameCount;
        }
    }
}
