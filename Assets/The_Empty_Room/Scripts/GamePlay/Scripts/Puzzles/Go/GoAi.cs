using System;
using System.Collections.Generic;

namespace TER.Puzzles.Go
{
    public enum GoDifficulty
    {
        Easy,
        Medium,
        Hard
    }

    public sealed class GoAi
    {
        const double Exploration = 1.4;

        readonly Random random = new Random();
        readonly GoBoard origin = new GoBoard();
        readonly GoBoard work = new GoBoard();

        public int Choose(GoBoard source, int color, GoDifficulty difficulty)
        {
            int simulations = SimulationCount(difficulty);
            double mistakeChance = MistakeChance(difficulty);

            GoBoard probe = source.Clone();
            List<int> legal = probe.LegalMoves(color);
            if (legal.Count == 0)
                return GoBoard.Pass;

            if (random.NextDouble() < mistakeChance)
                return RandomPointOrPass(legal);

            Node root = new Node();
            root.Untried = legal;
            origin.CopyFrom(source);

            for (int i = 0; i < simulations; i++)
            {
                work.CopyFrom(origin);
                Node node = root;
                int turn = color;

                while (!work.IsOver && node.Untried.Count == 0 && node.Children.Count > 0)
                {
                    node = Select(node);
                    work.TryPlay(node.Move, turn);
                    turn = GoBoard.Opposite(turn);
                }

                if (!work.IsOver && node.Untried.Count > 0)
                {
                    int move = TakeRandom(node.Untried);
                    work.TryPlay(move, turn);
                    Node child = new Node();
                    child.Move = move;
                    child.PlayedBy = turn;
                    child.Parent = node;
                    child.Untried = work.IsOver
                        ? new List<int>()
                        : work.LegalMoves(GoBoard.Opposite(turn));
                    node.Children[move] = child;
                    node = child;
                    turn = GoBoard.Opposite(turn);
                }

                int guard = 0;
                while (!work.IsOver && guard < 48)
                {
                    guard++;
                    if (!work.TryRandomPoint(turn, random))
                        work.TryPlay(GoBoard.Pass, turn);

                    turn = GoBoard.Opposite(turn);
                }

                bool blackWon = work.BlackScore > work.WhiteScore;
                for (Node current = node; current != null; current = current.Parent)
                {
                    current.Visits++;
                    if (current.PlayedBy == GoBoard.Black && blackWon)
                        current.Wins++;
                    else if (current.PlayedBy == GoBoard.White && !blackWon)
                        current.Wins++;
                }
            }

            Node best = null;
            foreach (Node child in root.Children.Values)
            {
                if (best == null || child.Visits > best.Visits)
                    best = child;
            }

            return best != null ? best.Move : RandomPointOrPass(legal);
        }

        static int SimulationCount(GoDifficulty difficulty)
        {
            if (difficulty == GoDifficulty.Easy)
                return 50;

            if (difficulty == GoDifficulty.Medium)
                return 200;

            return 800;
        }

        static double MistakeChance(GoDifficulty difficulty)
        {
            if (difficulty == GoDifficulty.Easy)
                return 0.7;

            if (difficulty == GoDifficulty.Medium)
                return 0.3;

            return 0;
        }

        int RandomPointOrPass(List<int> legal)
        {
            int pointCount = 0;
            for (int i = 0; i < legal.Count; i++)
            {
                if (legal[i] >= 0)
                    pointCount++;
            }

            if (pointCount == 0)
                return GoBoard.Pass;

            int pick = random.Next(pointCount);
            for (int i = 0; i < legal.Count; i++)
            {
                if (legal[i] < 0)
                    continue;

                if (pick == 0)
                    return legal[i];

                pick--;
            }

            return GoBoard.Pass;
        }

        int TakeRandom(List<int> moves)
        {
            int index = random.Next(moves.Count);
            int move = moves[index];
            moves.RemoveAt(index);
            return move;
        }

        static Node Select(Node parent)
        {
            Node best = null;
            double bestValue = double.NegativeInfinity;
            double logVisits = Math.Log(Math.Max(1, parent.Visits));

            foreach (Node child in parent.Children.Values)
            {
                double value = child.Visits == 0
                    ? double.PositiveInfinity
                    : (child.Wins / child.Visits) + Exploration * Math.Sqrt(logVisits / child.Visits);

                if (value > bestValue)
                {
                    bestValue = value;
                    best = child;
                }
            }

            return best;
        }

        sealed class Node
        {
            public int Move;
            public int PlayedBy;
            public int Visits;
            public double Wins;
            public Node Parent;
            public List<int> Untried = new List<int>();
            public Dictionary<int, Node> Children = new Dictionary<int, Node>();
        }
    }
}
