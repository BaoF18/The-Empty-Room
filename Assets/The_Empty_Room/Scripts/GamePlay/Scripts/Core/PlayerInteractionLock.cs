namespace TER.Player.Core
{
    /// <summary>
    /// Blocks movement and look while inspect/puzzle UI is open.
    /// </summary>
    public static class PlayerInteractionLock
    {
        public static bool IsBusy { get; private set; }

        public static void SetBusy(bool busy)
        {
            IsBusy = busy;
        }
    }
}
