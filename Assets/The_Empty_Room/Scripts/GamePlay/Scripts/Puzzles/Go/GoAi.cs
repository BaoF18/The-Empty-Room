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
        const double Exploration = 0.7;
        const double RaveEquivalence = 300.0;
        const double WideningFactor = 3.0;
        const double WideningExponent = 0.5;
        const int MinWideningChildren = 4;

        readonly Random random = new Random();
        readonly GoBoard origin = new GoBoard();
        readonly GoBoard work = new GoBoard();
        readonly int[] firstMoveColor = new int[GoBoard.CellCount];
        readonly List<int> playedPoints = new List<int>(64);
        Node lastChosenNode;

        public void Reset()
        {
            lastChosenNode = null;
        }

        public int Choose(GoBoard source, int color, GoDifficulty difficulty)
        {
            if (source.ConsecutivePasses >= 1 && IsWinningOnScore(source, color))
            {
                lastChosenNode = null;
                return GoBoard.Pass;
            }

            int simulations = SimulationCount(difficulty);
            double mistakeChance = MistakeChance(difficulty);

            GoBoard probe = source.Clone();
            List<int> legal = OrderedCandidates(probe, color, out int bestHeuristic);
            if (legal.Count == 0)
            {
                lastChosenNode = null;
                return GoBoard.Pass;
            }

            if (source.CurrentPhase() == GoMatchPhase.Endgame &&
                IsWinningOnScore(source, color) &&
                bestHeuristic <= 6)
            {
                lastChosenNode = null;
                return GoBoard.Pass;
            }

            if (random.NextDouble() < mistakeChance)
            {
                lastChosenNode = null;
                return RandomPointOrPass(legal);
            }

            Node root = ResolveRoot(source, legal);
            origin.CopyFrom(source);

            for (int i = 0; i < simulations; i++)
            {
                work.CopyFrom(origin);
                Array.Clear(firstMoveColor, 0, firstMoveColor.Length);
                playedPoints.Clear();

                Node node = root;
                int turn = color;

                while (!work.IsOver)
                {
                    if (ShouldExpand(node))
                    {
                        int move = TakeBestUntried(node.Untried);
                        work.TryPlay(move, turn);
                        RecordFirstMove(move, turn);

                        Node child = new Node();
                        child.Move = move;
                        child.PlayedBy = turn;
                        child.Parent = node;
                        child.Untried = work.IsOver
                            ? new List<int>()
                            : OrderedCandidates(work, GoBoard.Opposite(turn), out _);
                        node.Children[move] = child;
                        node = child;
                        turn = GoBoard.Opposite(turn);
                        break;
                    }

                    if (node.Children.Count == 0)
                        break;

                    node = Select(node);
                    work.TryPlay(node.Move, turn);
                    RecordFirstMove(node.Move, turn);
                    turn = GoBoard.Opposite(turn);
                }

                int guard = 0;
                while (!work.IsOver && guard < 48)
                {
                    guard++;
                    if (work.TryRandomPoint(turn, random, out int simMove))
                        RecordFirstMove(simMove, turn);
                    else
                        work.TryPlay(GoBoard.Pass, turn);

                    turn = GoBoard.Opposite(turn);
                }

                bool blackWon = work.BlackScore > work.WhiteScore;
                Backpropagate(node, blackWon);
            }

            Node best = null;
            foreach (Node child in root.Children.Values)
            {
                if (best == null || child.Visits > best.Visits)
                    best = child;
            }

            if (best == null)
            {
                lastChosenNode = null;
                return RandomPointOrPass(legal);
            }

            if (source.ConsecutivePasses == 0 &&
                source.CurrentPhase() == GoMatchPhase.Endgame &&
                IsWinningOnScore(source, color) &&
                best.Visits > 0 &&
                best.Wins / best.Visits < 0.35)
            {
                lastChosenNode = null;
                return GoBoard.Pass;
            }

            lastChosenNode = best;
            return best.Move;
        }

        Node ResolveRoot(GoBoard source, List<int> legal)
        {
            if (lastChosenNode != null &&
                source.CountStones() > 1 &&
                lastChosenNode.Children.TryGetValue(source.LastMove, out Node reused) &&
                reused != null)
            {
                reused.Parent = null;
                return reused;
            }

            Node fresh = new Node();
            fresh.Untried = legal;
            return fresh;
        }

        static bool IsWinningOnScore(GoBoard board, int color)
        {
            return color == GoBoard.White
                ? board.WhiteScore >= board.BlackScore
                : board.BlackScore > board.WhiteScore;
        }

        void RecordFirstMove(int move, int color)
        {
            if (move < 0 || move >= GoBoard.CellCount)
                return;

            if (firstMoveColor[move] != GoBoard.Empty)
                return;

            firstMoveColor[move] = color;
            playedPoints.Add(move);
        }

        void Backpropagate(Node leaf, bool blackWon)
        {
            for (Node current = leaf; current != null; current = current.Parent)
            {
                current.Visits++;
                if (current.PlayedBy == GoBoard.Black && blackWon)
                    current.Wins++;
                else if (current.PlayedBy == GoBoard.White && !blackWon)
                    current.Wins++;

                if (current.Children.Count == 0)
                    continue;

                for (int i = 0; i < playedPoints.Count; i++)
                {
                    int point = playedPoints[i];
                    if (!current.Children.TryGetValue(point, out Node sibling))
                        continue;

                    int colorAtPoint = firstMoveColor[point];
                    if (colorAtPoint != sibling.PlayedBy)
                        continue;

                    sibling.AmafVisits++;
                    if (colorAtPoint == GoBoard.Black && blackWon)
                        sibling.AmafWins++;
                    else if (colorAtPoint == GoBoard.White && !blackWon)
                        sibling.AmafWins++;
                }
            }
        }

        static bool ShouldExpand(Node node)
        {
            if (node.Untried.Count == 0)
                return false;

            int maxChildren = Math.Max(
                MinWideningChildren,
                (int)Math.Ceiling(WideningFactor * Math.Pow(node.Visits + 1, WideningExponent)));

            return node.Children.Count < maxChildren;
        }

        List<int> OrderedCandidates(GoBoard board, int color, out int bestHeuristic)
        {
            List<int> legal = board.LegalMoves(color);
            int previousMove = board.LastMove;
            bool leading = IsWinningOnScore(board, color);
            List<ScoredMove> scored = new List<ScoredMove>(legal.Count);
            bestHeuristic = int.MinValue;

            for (int i = 0; i < legal.Count; i++)
            {
                int move = legal[i];
                if (move < 0)
                    continue;

                int heuristic = board.ScoreMoveHeuristic(move, color, previousMove);
                if (heuristic <= -150)
                    continue;

                if (heuristic > bestHeuristic)
                    bestHeuristic = heuristic;

                int jitter = random.Next(5);
                scored.Add(new ScoredMove(move, heuristic + jitter));
            }

            if (board.ConsecutivePasses >= 1 && leading)
            {
                scored.Add(new ScoredMove(GoBoard.Pass, 1000));
            }

            if (scored.Count == 0)
            {
                bestHeuristic = 0;
                scored.Add(new ScoredMove(GoBoard.Pass, 0));
            }
            else
            {
                scored.Sort((a, b) => a.Score.CompareTo(b.Score));
            }

            List<int> ordered = new List<int>(scored.Count);
            for (int i = 0; i < scored.Count; i++)
                ordered.Add(scored[i].Move);

            return ordered;
        }

        static int TakeBestUntried(List<int> moves)
        {
            int last = moves.Count - 1;
            int move = moves[last];
            moves.RemoveAt(last);
            return move;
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

        static Node Select(Node parent)
        {
            Node best = null;
            double bestValue = double.NegativeInfinity;
            double logVisits = Math.Log(Math.Max(1, parent.Visits));

            foreach (Node child in parent.Children.Values)
            {
                if (child.Visits == 0 && child.AmafVisits == 0)
                    return child;

                double q = child.Visits > 0 ? child.Wins / child.Visits : 0.5;
                double uct = child.Visits > 0
                    ? Exploration * Math.Sqrt(logVisits / child.Visits)
                    : Exploration * 2.0;

                double value;
                if (child.AmafVisits > 0)
                {
                    double amafQ = child.AmafWins / child.AmafVisits;
                    double beta = child.AmafVisits /
                        (child.Visits + child.AmafVisits + 4.0 * child.Visits * child.AmafVisits / (RaveEquivalence * RaveEquivalence));
                    value = (1.0 - beta) * q + beta * amafQ + uct;
                }
                else
                {
                    value = q + uct;
                }

                if (value > bestValue)
                {
                    bestValue = value;
                    best = child;
                }
            }

            return best;
        }

        readonly struct ScoredMove
        {
            public readonly int Move;
            public readonly int Score;

            public ScoredMove(int move, int score)
            {
                Move = move;
                Score = score;
            }
        }

        sealed class Node
        {
            public int Move;
            public int PlayedBy;
            public int Visits;
            public double Wins;
            public int AmafVisits;
            public double AmafWins;
            public Node Parent;
            public List<int> Untried = new List<int>();
            public Dictionary<int, Node> Children = new Dictionary<int, Node>();
        }
    }
}
