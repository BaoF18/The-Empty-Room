using System;
using TER.Interaction;
using UnityEngine;

namespace TER.Story
{
    [Serializable]
    public class SubtitleStep
    {
        public SubtitleSequenceDefinition sequence;

        [Tooltip("Trống = nghe được ngay. Có chữ = phải có flag này mới phát bước này.")]
        public string requiredFlag;

        [TextArea(1, 3)]
        [Tooltip("Hiện khi bấm E nhưng chưa có flag. Trống thì dùng câu mặc định.")]
        public string failMessage;

        [Tooltip("Set ngay khi bước này bắt đầu phát, không đợi hết chữ.")]
        public string completeFlag;
    }

    public class SubtitleChainInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private SubtitleStep[] steps;
        [SerializeField] private AudioSource voiceSpeaker;
        [SerializeField] private string prompt = "Nhấn E — Nghe";

        private int index;

        public string Prompt
        {
            get
            {
                if (steps == null || index >= steps.Length)
                    return string.Empty;

                return string.IsNullOrEmpty(prompt) ? "Nhấn E — Nghe" : prompt;
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            if (steps == null || index < 0 || index >= steps.Length)
                return false;

            SubtitleStep step = steps[index];
            return step != null && step.sequence != null;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context))
                return;

            SubtitleStep step = steps[index];
            if (!HasRequiredFlag(context, step))
            {
                string message = string.IsNullOrEmpty(step.failMessage)
                    ? "Chưa đủ điều kiện."
                    : step.failMessage;
                StoryFeedback.Notify(context, message);
                return;
            }

            StoryFeedback.Play(context, step.sequence, voiceSpeaker);

            if (!string.IsNullOrEmpty(step.completeFlag))
                context.Flags?.Set(step.completeFlag);

            index++;
        }

        private static bool HasRequiredFlag(InteractionContext context, SubtitleStep step)
        {
            if (string.IsNullOrEmpty(step.requiredFlag))
                return true;

            return context != null &&
                   context.Flags != null &&
                   context.Flags.Has(step.requiredFlag);
        }
    }
}
