using TER.Interaction;
using UnityEngine;

namespace TER.TDKHOA.PangeaTrade
{
    /// <summary>
    /// Lightweight interaction relay attached at runtime to the elevator mesh root (ElevatorOpen)
    /// once ElevatorTransition hands control over to ElevatorBrokenTrigger, so players can
    /// interact with the elevator doors, panel, or cabin interior cleanly.
    /// </summary>
    public sealed class ElevatorInteractRelay : MonoBehaviour, IInteractable
    {
        private ElevatorBrokenTrigger target;

        public void Bind(ElevatorBrokenTrigger trigger)
        {
            target = trigger;
        }

        public string Prompt =>
            isActiveAndEnabled && target != null ? target.Prompt : string.Empty;

        public bool CanInteract(InteractionContext context)
        {
            return isActiveAndEnabled && target != null && target.CanInteract(context);
        }

        public void Interact(InteractionContext context)
        {
            if (isActiveAndEnabled && target != null)
            {
                target.Interact(context);
            }
        }
    }
}
