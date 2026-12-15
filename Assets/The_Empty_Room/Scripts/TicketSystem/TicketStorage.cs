using UnityEngine;

namespace TER.TicketSystem
{
    /// <summary>
    /// Persists the player's last claimed gift code locally, scoped by account userId,
    /// so players can reopen and copy their code after closing the ticket UI.
    /// </summary>
    public static class TicketStorage
    {
        private const string KeyPrefix = "ter.ticket.claimedCode.";
        private const string AnonymousUserKey = "guest";

        public static void SaveClaimedCodeForUser(string userId, string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return;

            PlayerPrefs.SetString(BuildStorageKey(userId), code.Trim());
            PlayerPrefs.Save();
        }

        public static bool TryLoadSavedCodeForUser(string userId, out string savedCode)
        {
            savedCode = PlayerPrefs.GetString(BuildStorageKey(userId), string.Empty);
            return !string.IsNullOrWhiteSpace(savedCode);
        }

        public static void ClearSavedCodeForUser(string userId)
        {
            string storageKey = BuildStorageKey(userId);
            if (!PlayerPrefs.HasKey(storageKey))
                return;

            PlayerPrefs.DeleteKey(storageKey);
            PlayerPrefs.Save();
        }

        private static string BuildStorageKey(string userId)
        {
            string normalizedUser = string.IsNullOrWhiteSpace(userId) ? AnonymousUserKey : userId.Trim();
            return KeyPrefix + normalizedUser;
        }
    }
}
