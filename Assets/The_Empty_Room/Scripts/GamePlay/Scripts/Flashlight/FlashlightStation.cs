using TER.Interaction;
using TER.Story;
using UnityEngine;

namespace TER.Flashlight
{
    public class FlashlightStation : MonoBehaviour, IInteractable
    {
        [SerializeField] private float chargePerUse = 100f;
        [SerializeField] private string prompt = "Nhấn E — Nạp đèn pin";
        [SerializeField] private string fullMessage = "Pin đã đầy.";
        [SerializeField] private string missingMessage = "Cần cầm đèn pin.";

        public string Prompt => string.IsNullOrEmpty(prompt) ? "Nhấn E — Nạp đèn pin" : prompt;

        public bool CanInteract(InteractionContext context)
        {
            return context != null && context.Player != null;
        }

        public void Interact(InteractionContext context)
        {
            FlashlightController light = context.Player.GetComponent<FlashlightController>();
            if (light == null)
            {
                StoryFeedback.Notify(context, missingMessage);
                return;
            }

            if (light.ChargeNormalized >= 0.999f)
            {
                StoryFeedback.Notify(context, fullMessage);
                return;
            }

            light.AddCharge(chargePerUse);
            StoryFeedback.Notify(
                context,
                $"Nạp pin: {Mathf.RoundToInt(light.ChargeNormalized * 100f)}%");
        }
    }
}
