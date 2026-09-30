using Photon.Pun;
using TER.Flags;
using TER.Interaction;
using TER.Items;
using UnityEngine;

namespace TER.Story
{
    [RequireComponent(typeof(Collider))]
    public class SubtitleTriggerZone : MonoBehaviour
    {
        [SerializeField] private SubtitleSequenceDefinition sequence;
        [SerializeField] private AudioSource voiceSpeaker;
        [SerializeField] private InteractionGate requirement;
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

        private void Reset()
        {
            Collider zone = GetComponent<Collider>();
            if (zone != null)
                zone.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (sequence == null || other == null)
                return;

            if (played && (playOnce || sequence.playOnce))
                return;

            PlayerInteractor interactor = other.GetComponentInParent<PlayerInteractor>();
            if (interactor == null)
                return;

            GameObject player = interactor.gameObject;
            PhotonView view = player.GetComponent<PhotonView>();
            if (view != null && !view.IsMine)
                return;

            Inventory inventory = player.GetComponent<Inventory>();
            GameFlagStore flags = player.GetComponent<GameFlagStore>();
            InteractionContext context = new InteractionContext(player, inventory, flags);

            if (requirement.HasAnyCondition && !requirement.IsSatisfied(context))
                return;

            StoryFeedback.Play(context, sequence, voiceSpeaker);
            played = true;

            if (!string.IsNullOrEmpty(completeFlag))
                flags?.Set(completeFlag);
        }
    }
}
