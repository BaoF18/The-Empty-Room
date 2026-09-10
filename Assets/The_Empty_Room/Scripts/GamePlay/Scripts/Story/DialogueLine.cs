using System;
using UnityEngine;

namespace TER.Story
{
    [Serializable]
    public struct DialogueLine
    {
        [Tooltip("Ưu tiên dùng Story Entry nếu có.")]
        public StoryEntryDefinition entry;

        public string title;

        [TextArea(2, 8)]
        public string body;

        public AudioClip voice;

        public bool HasContent
        {
            get
            {
                if (entry != null)
                    return true;

                return !string.IsNullOrWhiteSpace(title) || !string.IsNullOrWhiteSpace(body);
            }
        }

        public string ResolveTitle()
        {
            if (entry != null && !string.IsNullOrWhiteSpace(entry.Title))
                return entry.Title;

            return title ?? string.Empty;
        }

        public string ResolveBody()
        {
            if (entry != null && !string.IsNullOrWhiteSpace(entry.Body))
                return entry.Body;

            return body ?? string.Empty;
        }

        public AudioClip ResolveVoice()
        {
            if (entry != null && entry.Voice != null)
                return entry.Voice;

            return voice;
        }
    }
}
