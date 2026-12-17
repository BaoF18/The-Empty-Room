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
            return StepFiltered(currentId, direction, null);
        }

        /// <summary>
        /// Steps to the next or previous character that satisfies <paramref name="isAllowed"/>.
        /// Skips locked/unowned characters and falls back to the default character if none match.
        /// </summary>
        public CharacterDefinition StepFiltered(string currentId, int direction, System.Func<string, bool> isAllowed)
        {
            if (characters.Count == 0)
                return GetOrDefault(currentId);

            if (direction == 0)
            {
                CharacterDefinition current = GetOrDefault(currentId);
                if (current != null && (isAllowed == null || isAllowed(current.characterId)))
                    return current;

                return GetOrDefault(DefaultId);
            }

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

                CharacterDefinition candidate = characters[index];
                if (candidate != null && (isAllowed == null || isAllowed(candidate.characterId)))
                    return candidate;
            }

            return GetOrDefault(DefaultId);
        }

        /// <summary>
        /// Counts how many non-null characters in the catalog satisfy <paramref name="isAllowed"/>.
        /// </summary>
        public int CountAllowed(System.Func<string, bool> isAllowed)
        {
            if (isAllowed == null)
                return Count;

            int allowed = 0;
            for (int i = 0; i < characters.Count; i++)
            {
                if (characters[i] != null && isAllowed(characters[i].characterId))
                    allowed++;
            }

            return allowed;
        }

        CharacterDefinition Find(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId))
                return null;

            string normalized = characterId.Trim();
            for (int i = 0; i < characters.Count; i++)
            {
                CharacterDefinition entry = characters[i];
                if (entry != null && string.Equals(entry.characterId, normalized, System.StringComparison.OrdinalIgnoreCase))
                    return entry;
            }

            return null;
        }

        int IndexOf(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId))
                return -1;

            string normalized = characterId.Trim();
            for (int i = 0; i < characters.Count; i++)
            {
                CharacterDefinition entry = characters[i];
                if (entry != null && string.Equals(entry.characterId, normalized, System.StringComparison.OrdinalIgnoreCase))
                    return i;
            }

            return -1;
        }
    }
}
