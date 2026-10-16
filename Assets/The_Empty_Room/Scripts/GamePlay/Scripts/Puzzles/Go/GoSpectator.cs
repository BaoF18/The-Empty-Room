using UnityEngine;

namespace TER.Puzzles.Go
{
    public class GoSpectator : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private string watchTrigger = "Watch";
        [SerializeField] private string flinchTrigger = "Flinch";
        [SerializeField] private string smirkTrigger = "Smirk";
        [SerializeField] private string advanceTrigger = "Advance";
        [SerializeField] private string retreatTrigger = "Retreat";
        [SerializeField] private string thinkTrigger = "Think";

        GoMatch match;
        float busyUntil;

        public void Listen(GoMatch source)
        {
            StopListening();
            match = source;
            if (match == null)
                return;

            match.MovePlayed += HandleMove;
            match.MoveRejected += HandleRejected;
            match.PhaseChanged += HandlePhase;
        }

        public void StopListening()
        {
            if (match == null)
                return;

            match.MovePlayed -= HandleMove;
            match.MoveRejected -= HandleRejected;
            match.PhaseChanged -= HandlePhase;
            match = null;
        }

        public void OnThinking()
        {
            Fire(thinkTrigger, false);
        }

        public void OnEnded(bool playerWon)
        {
            Fire(playerWon ? retreatTrigger : advanceTrigger, true);
        }

        void OnDisable()
        {
            StopListening();
        }

        void HandleMove(GoPlayResult result)
        {
            if (!result.Accepted || result.Passed)
                return;

            if (result.Captured != null && result.Captured.Length > 0)
            {
                Fire(result.Color == GoBoard.Black ? flinchTrigger : smirkTrigger, true);
                return;
            }

            if (result.Color == GoBoard.Black)
                Fire(watchTrigger, false);
        }

        void HandleRejected(GoPlayResult result)
        {
            Fire(smirkTrigger, true);
        }

        void HandlePhase(GoMatchPhase phase)
        {
            Fire(advanceTrigger, true);
        }

        void Fire(string trigger, bool important)
        {
            if (animator == null || string.IsNullOrEmpty(trigger))
                return;

            if (!important && Time.time < busyUntil)
                return;

            animator.ResetTrigger(trigger);
            animator.SetTrigger(trigger);
            busyUntil = Time.time + (important ? 1.1f : 0.35f);
        }
    }
}
