using UnityEngine;
using TER.Interaction;

namespace TER.TerminalPC
{
    public class TerminalInteractable : MonoBehaviour, IInteractable
    {
        public string Prompt => "Press [E] to access Terminal";

        public bool CanInteract(InteractionContext context)
        {
            var hackManager = FindObjectOfType<TerminalHackingManager>(true);
            return hackManager != null && !hackManager.gameObject.activeInHierarchy;
        }

        public void Interact(InteractionContext context)
        {
            var hackManager = FindObjectOfType<TerminalHackingManager>(true);
            if (hackManager != null)
            {
                hackManager.OpenTerminal();
            }
            else
            {
                Debug.LogWarning("TerminalHackingManager not found in scene!");
            }
        }
    }
}
