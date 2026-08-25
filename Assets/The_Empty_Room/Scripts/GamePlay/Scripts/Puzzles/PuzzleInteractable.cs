using TER.Interaction;
using UnityEngine;

namespace TER.Puzzles
{
    public class PuzzleInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private PuzzleDefinition puzzle;

        private bool solved;

        public PuzzleDefinition Puzzle
        {
            get => puzzle;
            set => puzzle = value;
        }

        public string Prompt
        {
            get
            {
                if (puzzle == null)
                    return "Nhấn E — Giải đố";

                if (solved)
                    return "Đã giải";

                return string.IsNullOrEmpty(puzzle.Prompt)
                    ? $"Nhấn E — {puzzle.DisplayName}"
                    : puzzle.Prompt;
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            return puzzle != null && !solved;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context))
                return;

            PuzzleSession session = context.Player.GetComponent<PuzzleSession>();
            if (session == null)
                return;

            session.Begin(puzzle, success =>
            {
                if (!success)
                    return;

                solved = true;

                if (!string.IsNullOrEmpty(puzzle.UnlockFlag))
                    context.Flags?.Set(puzzle.UnlockFlag);
            });
        }
    }
}
