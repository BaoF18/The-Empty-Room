using TER.Interaction;
using UnityEngine;

namespace TER.Story
{
    public static class StoryFeedback
    {
        public static void Notify(InteractionContext context, string message)
        {
            if (context == null || context.Player == null || string.IsNullOrWhiteSpace(message))
                return;

            EnsureUi(context.Player)?.ShowNotice(message);
        }

        public static void Play(InteractionContext context, SubtitleSequenceDefinition sequence, AudioSource speaker = null)
        {
            if (context == null || context.Player == null || sequence == null)
                return;

            EnsureUi(context.Player)?.Play(sequence, speaker);
        }

        public static StorySubtitleUI EnsureUi(GameObject player)
        {
            if (player == null)
                return null;

            StorySubtitleUI ui = player.GetComponent<StorySubtitleUI>();
            if (ui == null)
                ui = player.AddComponent<StorySubtitleUI>();
            return ui;
        }
    }
}
