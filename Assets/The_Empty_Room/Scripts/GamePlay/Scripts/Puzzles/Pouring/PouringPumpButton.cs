using TER.Interaction;
using UnityEngine;

namespace TER.Puzzles.Pouring
{
    public class PouringPumpButton : MonoBehaviour, IInteractable
    {
        [SerializeField] private PouringPuzzleDefinition definition;
        [SerializeField] private string fromId;
        [SerializeField] private string toId;
        [Header("Audio")]
        [SerializeField] private PouringPuzzleAudio puzzleAudio;
        [SerializeField] private AudioClip pumpClip;
        [SerializeField] private AudioClip blockedClip;
        [SerializeField] private AudioClip winClip;

        [Header("Button Animation")]
        [SerializeField] private Animator buttonAnimator;
        [SerializeField] private string pressTriggerName = "Press";
        [SerializeField] private string pressStateName;
        [SerializeField] private bool animateWhenBlocked = true;

        private PouringPuzzleHub hub;
        private Animation legacyAnimation;

        public PouringPuzzleDefinition Definition
        {
            get => definition;
            set => definition = value;
        }

        public string FromId
        {
            get => fromId;
            set => fromId = value;
        }

        public string ToId
        {
            get => toId;
            set => toId = value;
        }

        public string Prompt
        {
            get
            {
                PouringPuzzleSession session = GetSession();
                if (session == null || definition == null)
                    return "Nhấn E — Bơm nước";

                if (session.IsSolved)
                    return "Đã giải";

                string toName = definition.GetDisplayName(toId);
                string fromName = definition.GetDisplayName(fromId);
                int fromAmount = session.GetAmount(fromId);
                int fromCap = definition.GetCapacity(fromId);
                int toAmount = session.GetAmount(toId);
                int toCap = definition.GetCapacity(toId);

                if (!session.CanPump(fromId, toId))
                {
                    return $"Không bơm được tới {toName} ({toAmount}/{toCap} lít)";
                }

                return $"Nhấn E — Bơm {fromName} ({fromAmount}/{fromCap} lít) → {toName} ({toAmount}/{toCap} lít)";
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            PouringPuzzleSession session = GetSession();
            return session != null && !session.IsSolved && definition != null;
        }

        public void Interact(InteractionContext context)
        {
            PouringPuzzleSession session = GetSession();
            if (session == null)
                return;

            PouringPuzzleAudio audio = GetAudio();
            if (!session.CanPump(fromId, toId))
            {
                if (animateWhenBlocked)
                    PlayPressAnimation();

                audio?.PlayBlocked(transform.position, blockedClip);
                return;
            }

            PlayPressAnimation();

            if (context != null && context.Flags != null)
                session.BindFlags(context.Flags);

            int poured = session.Pump(fromId, toId);
            if (poured > 0)
            {
                audio?.PlayPump(transform.position, pumpClip);
                if (session.IsSolved)
                    audio?.PlayWin(winClip);
            }
        }

        private void PlayPressAnimation()
        {
            if (buttonAnimator == null)
                buttonAnimator = GetComponentInChildren<Animator>();

            if (buttonAnimator != null && buttonAnimator.runtimeAnimatorController != null)
            {
                if (!string.IsNullOrEmpty(pressStateName))
                {
                    buttonAnimator.Play(pressStateName, 0, 0f);
                    return;
                }

                if (!string.IsNullOrEmpty(pressTriggerName) && HasTrigger(buttonAnimator, pressTriggerName))
                {
                    buttonAnimator.ResetTrigger(pressTriggerName);
                    buttonAnimator.SetTrigger(pressTriggerName);
                    return;
                }
            }

            if (legacyAnimation == null)
                legacyAnimation = GetComponentInChildren<Animation>();

            if (legacyAnimation != null)
            {
                legacyAnimation.Stop();
                legacyAnimation.Play();
            }
        }

        private static bool HasTrigger(Animator animator, string parameterName)
        {
            AnimatorControllerParameter[] parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].type == AnimatorControllerParameterType.Trigger &&
                    parameters[i].name == parameterName)
                {
                    return true;
                }
            }

            return false;
        }

        private PouringPuzzleAudio GetAudio()
        {
            if (puzzleAudio != null)
                return puzzleAudio;

            puzzleAudio = GetComponent<PouringPuzzleAudio>();
            if (puzzleAudio != null)
                return puzzleAudio;

            return hub != null ? hub.GetAudio() : null;
        }

        private PouringPuzzleSession GetSession()
        {
            if (definition == null)
                return null;

            if (hub == null)
                hub = FindFirstObjectByType<PouringPuzzleHub>();

            return hub != null ? hub.GetOrCreate(definition) : null;
        }
    }
}
