using TER.Interaction;
using UnityEngine;

namespace TER.Story
{
    public class SubtitleInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private SubtitleSequenceDefinition sequence;
        [SerializeField] private AudioSource voiceSpeaker;
        [SerializeField] private InteractionGate requirement;
        [SerializeField] private string prompt = "Nhấn E — Nghe";
        [SerializeField] private string completeFlag;
        [SerializeField] private bool playOnce = true;

        private bool played;

        public SubtitleSequenceDefinition Sequence
        {
            get => sequence;
            set => sequence = value;
        }

        public InteractionGate Requirement
        {
            get => requirement;
            set => requirement = value;
        }

        public string CompleteFlag
        {
            get => completeFlag;
            set => completeFlag = value;
        }

        public string Prompt
        {
            get
            {
                if (played && playOnce)
                    return string.Empty;

                return string.IsNullOrEmpty(prompt) ? "Nhấn E — Nghe" : prompt;
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            if (sequence == null)
                return false;

            if (played && (playOnce || sequence.playOnce))
                return false;

            return true;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context))
                return;

            if (requirement.HasAnyCondition && !requirement.IsSatisfied(context))
            {
                StoryFeedback.Notify(context, requirement.ResolveFailMessage("Chưa đủ điều kiện."));
                return;
            }

            StoryFeedback.Play(context, sequence, voiceSpeaker);
            played = true;

            if (!string.IsNullOrEmpty(completeFlag))
                context.Flags?.Set(completeFlag);
        }
    }
}
