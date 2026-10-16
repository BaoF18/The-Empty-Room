namespace TER.Puzzles.Go
{
    public enum GoMatchPhase
    {
        Opening,
        Middle,
        Endgame
    }

    public readonly struct GoPlayResult
    {
        public readonly bool Accepted;
        public readonly int Move;
        public readonly int Color;
        public readonly bool Passed;
        public readonly int[] Captured;
        public readonly GoMatchPhase Phase;
        public readonly int StoneCount;

        GoPlayResult(
            bool accepted,
            int move,
            int color,
            bool passed,
            int[] captured,
            GoMatchPhase phase,
            int stoneCount)
        {
            Accepted = accepted;
            Move = move;
            Color = color;
            Passed = passed;
            Captured = captured;
            Phase = phase;
            StoneCount = stoneCount;
        }

        public static GoPlayResult Accept(
            int move,
            int color,
            int[] captured,
            GoMatchPhase phase,
            int stoneCount)
        {
            return new GoPlayResult(
                true,
                move,
                color,
                move < 0,
                captured ?? System.Array.Empty<int>(),
                phase,
                stoneCount);
        }

        public static GoPlayResult Reject(int move, int color, GoMatchPhase phase, int stoneCount)
        {
            return new GoPlayResult(
                false,
                move,
                color,
                move < 0,
                System.Array.Empty<int>(),
                phase,
                stoneCount);
        }
    }
}
