using System;
using UnityEngine;

namespace TER.Story
{
    [Serializable]
    public class SubtitleLine
    {
        [TextArea(2, 6)]
        public string text;

        public AudioClip voice;

        [Tooltip("0 = dùng tốc độ mặc định của sequence.")]
        public float charsPerSecond;

        [Tooltip("Giữ dòng sau khi gõ xong, trước dòng tiếp.")]
        public float holdAfter = 0.6f;
    }

    [CreateAssetMenu(fileName = "SubtitleSequence", menuName = "TER/Story/Subtitle Sequence")]
    public class SubtitleSequenceDefinition : ScriptableObject
    {
        public SubtitleLine[] lines =
        {
            new SubtitleLine { text = "..." }
        };

        [Min(8f)]
        public float defaultCharsPerSecond = 36f;

        public bool playOnce = true;

        [Tooltip("Chờ cả chữ lẫn audio xong mới sang dòng sau.")]
        public bool waitForVoice = true;
    }
}
