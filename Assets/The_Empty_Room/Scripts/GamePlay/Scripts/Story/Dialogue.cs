using TER.Interaction;
using UnityEngine;

namespace TER.Story
{
    public static class Dialogue
    {
        public static bool Show(InteractionContext context, DialogueLine line)
        {
            if (context == null)
                return false;

            return Show(context.Player, line);
        }

        public static bool Show(GameObject player, DialogueLine line)
        {
            if (player == null || !line.HasContent)
                return false;

            StoryInspectUI ui = player.GetComponent<StoryInspectUI>();
            if (ui == null)
                return false;

            ui.Open(line.ResolveTitle(), line.ResolveBody(), line.ResolveVoice());
            return true;
        }

        public static bool Show(GameObject player, StoryEntryDefinition entry)
        {
            if (player == null || entry == null)
                return false;

            StoryInspectUI ui = player.GetComponent<StoryInspectUI>();
            if (ui == null)
                return false;

            ui.Open(entry);
            return true;
        }

        public static bool Show(GameObject player, string title, string body, AudioClip voice = null)
        {
            if (player == null)
                return false;

            StoryInspectUI ui = player.GetComponent<StoryInspectUI>();
            if (ui == null)
                return false;

            ui.Open(title, body, voice);
            return true;
        }
    }
}
