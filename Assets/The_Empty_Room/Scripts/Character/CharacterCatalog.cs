using System.Collections.Generic;
using UnityEngine;

namespace TER.Player.Character
{
    /// <summary>
    /// Lookup table for character visuals. Unknown ids fall back to the default entry.
    /// </summary>
    [CreateAssetMenu(fileName = "CharacterCatalog", menuName = "The Empty Room/Character Catalog")]
    public class CharacterCatalog : ScriptableObject
    {
        public string defaultCharacterId = CharacterSelection.DefaultId;
        public List<CharacterDefinition> characters = new List<CharacterDefinition>();

        public string DefaultId => string.IsNullOrWhiteSpace(defaultCharacterId)
            ? CharacterSelection.DefaultId
            : defaultCharacterId;

        public int Count
        {
            get
            {
                int count = 0;
                for (int i = 0; i < characters.Count; i++)
                {
                    if (characters[i] != null)
                        count++;
                }

                return count;
            }
        }

        public CharacterDefinition GetOrDefault(string characterId)
        {
            CharacterDefinition found = Find(characterId);
            if (found != null)
                return found;

            found = Find(DefaultId);
            if (found != null)
                return found;

            for (int i = 0; i < characters.Count; i++)
            {
                if (characters[i] != null)
                    return characters[i];
            }

            return null;
        }

        public CharacterDefinition Step(string currentId, int direction)
        {
            if (direction == 0 || characters.Count == 0)
                return GetOrDefault(currentId);

            int index = IndexOf(currentId);
            if (index < 0)
                index = IndexOf(DefaultId);
            if (index < 0)
                index = 0;

            int count = characters.Count;
            for (int step = 0; step < count; step++)
            {
                index = (index + direction) % count;
                if (index < 0)
                    index += count;

                if (characters[index] != null)
                    return characters[index];
            }

            return null;
        }

        CharacterDefinition Find(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId))
                return null;

            for (int i = 0; i < characters.Count; i++)
            {
                CharacterDefinition entry = characters[i];
                if (entry != null && entry.characterId == characterId)
                    return entry;
            }

            return null;
        }

        int IndexOf(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId))
                return -1;

            for (int i = 0; i < characters.Count; i++)
            {
                CharacterDefinition entry = characters[i];
                if (entry != null && entry.characterId == characterId)
                    return i;
            }

            return -1;
        }
    }
}
