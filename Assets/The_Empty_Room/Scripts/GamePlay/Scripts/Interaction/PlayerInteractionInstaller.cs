using TER.Flags;
using TER.Flashlight;
using TER.Interaction;
using TER.Items;
using TER.Puzzles;
using TER.Puzzles.Pouring;
using TER.Story;
using UnityEngine;

namespace TER.Player.Core
{
    public static class PlayerInteractionInstaller
    {
        public static void Install(GameObject player)
        {
            if (player == null)
                return;

            Require<Inventory>(player);
            Require<GameFlagStore>(player);
            Require<InteractionPromptUI>(player);
            Require<LootGlanceUI>(player);
            Require<StoryInspectUI>(player);
            Require<StorySubtitleUI>(player);
            Require<FlashlightController>(player);
            Require<PuzzleSession>(player);
            Require<PouringPuzzleHub>(player);
            Require<PlayerInteractor>(player);
            Require<LookFocusController>(player);
        }

        private static T Require<T>(GameObject player) where T : Component
        {
            T component = player.GetComponent<T>();
            if (component == null)
                component = player.AddComponent<T>();
            return component;
        }
    }
}
