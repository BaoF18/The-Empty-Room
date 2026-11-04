using TER.Interaction;
using TER.Story;
using UnityEngine;

namespace TER.TerminalPC
{
    public class TerminalInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private InteractionGate requirement;

        public string Prompt => "Press [E] to access Terminal";

        public bool CanInteract(InteractionContext context)
        {
            var hackManager = FindObjectOfType<TerminalHackingManager>(true);
            return hackManager != null && !hackManager.gameObject.activeInHierarchy;
        }

        public void Interact(InteractionContext context)
        {
            if (requirement.HasAnyCondition && !requirement.IsSatisfied(context))
            {
                StoryFeedback.Notify(
                    context,
                    requirement.ResolveFailMessage("Chưa đủ điều kiện."));
                return;
            }

            var hackManager = FindObjectOfType<TerminalHackingManager>(true);
            if (hackManager != null)
            {
                hackManager.OpenTerminal(context != null ? context.Flags : null);
            }
            else
            {
                Debug.LogWarning("TerminalHackingManager not found in scene!");
            }
        }
    }
}
