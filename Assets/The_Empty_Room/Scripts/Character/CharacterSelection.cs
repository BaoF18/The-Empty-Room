using UnityEngine;

namespace TER.Player.Character
{
    /// <summary>
    /// Local appearance choice shared by Home, the multiplayer lobby, and the next spawn.
    /// </summary>
    public static class CharacterSelection
    {
        public const string PlayerPrefsKey = "ter.selectedCharacterId";
        public const string DefaultId = "kane";

        public static string SelectedId
        {
            get
            {
                string id = PlayerPrefs.GetString(PlayerPrefsKey, DefaultId);
                return string.IsNullOrWhiteSpace(id) ? DefaultId : id;
            }
            set
            {
                string id = string.IsNullOrWhiteSpace(value) ? DefaultId : value.Trim();
                PlayerPrefs.SetString(PlayerPrefsKey, id);
                PlayerPrefs.Save();
            }
        }
    }
}
