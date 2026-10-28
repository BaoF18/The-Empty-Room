using System;

namespace TER.Puzzles.Go
{
    public sealed class GoMatch
    {
        readonly GoAi ai = new GoAi();

        public GoBoard Board { get; } = new GoBoard();

        public event Action<GoPlayResult> MovePlayed;
        public event Action<GoPlayResult> MoveRejected;
        public event Action<GoMatchPhase> PhaseChanged;

        public GoPlayResult Commit(int move, int color)
        {
            GoMatchPhase before = Board.CurrentPhase();
            GoPlayResult result = Board.Commit(move, color);
            if (!result.Accepted)
            {
                MoveRejected?.Invoke(result);
                return result;
            }

            MovePlayed?.Invoke(result);
            if (result.Phase != before)
                PhaseChanged?.Invoke(result.Phase);

            return result;
        }

        public int ChooseWhite(GoDifficulty difficulty)
        {
            return ai.Choose(Board, GoBoard.White, difficulty);
        }

        public void ResetBoard()
        {
            Board.Clear();
            ai.Reset();
        }

        public bool PlayerWon()
        {
            return Board.BlackScore > Board.WhiteScore;
        }
    }
}
