using System;
using System.Collections.Generic;

namespace TER.Puzzles.Go
{
    public sealed class GoBoard
    {
        public const int Size = 19;
        public const int CellCount = Size * Size;
        public const int Empty = 0;
        public const int Black = 1;
        public const int White = 2;
        public const int Pass = -1;
        public const float Komi = 5.5f;

        static readonly int[] Dx = { 1, -1, 0, 0 };
        static readonly int[] Dy = { 0, 0, 1, -1 };
        static readonly ulong[] Zobrist = BuildZobrist();

        readonly int[] cells = new int[CellCount];
        readonly int[] undoCells = new int[CellCount];
        readonly int[] seen = new int[CellCount];
        readonly int[] libertySeen = new int[CellCount];
        readonly int[] floodStack = new int[CellCount];
        readonly List<int> group = new List<int>(CellCount);
        readonly List<int> captured = new List<int>(CellCount);

        ulong hash;
        ulong koForbidden;
        bool koActive;
        int consecutivePasses;
        int seenGeneration;
        int libertyGeneration;
        int libertyCount;

        ulong undoHash;
        ulong undoKoForbidden;
        bool undoKoActive;
        int undoPasses;

        public int ConsecutivePasses => consecutivePasses;
        public bool IsOver => consecutivePasses >= 2;
        public float BlackScore => Area(Black);
        public float WhiteScore => Area(White) + Komi;

        public static int Opposite(int color)
        {
            return color == Black ? White : Black;
        }

        public static int Index(int x, int y)
        {
            return y * Size + x;
        }

        public int Get(int index)
        {
            return cells[index];
        }

        public void Clear()
        {
            Array.Clear(cells, 0, cells.Length);
            hash = 0;
            koForbidden = 0;
            koActive = false;
            consecutivePasses = 0;
        }

        public void CopyFrom(GoBoard other)
        {
            Array.Copy(other.cells, cells, CellCount);
            hash = other.hash;
            koForbidden = other.koForbidden;
            koActive = other.koActive;
            consecutivePasses = other.consecutivePasses;
        }

        public GoBoard Clone()
        {
            GoBoard copy = new GoBoard();
            copy.CopyFrom(this);
            return copy;
        }

        public bool TryPlay(int move, int color)
        {
            captured.Clear();
            if (move >= 0 && (move >= CellCount || cells[move] != Empty))
                return false;

            SaveUndo();
            if (!Apply(move, color))
            {
                RestoreUndo();
                return false;
            }

            return true;
        }

        public GoPlayResult Commit(int move, int color)
        {
            if (!TryPlay(move, color))
                return GoPlayResult.Reject(move, color, CurrentPhase(), CountStones());

            return GoPlayResult.Accept(
                move,
                color,
                captured.ToArray(),
                CurrentPhase(),
                CountStones());
        }

        public int CountStones()
        {
            int count = 0;
            for (int i = 0; i < CellCount; i++)
            {
                if (cells[i] != Empty)
                    count++;
            }

            return count;
        }

        public GoMatchPhase CurrentPhase()
        {
            float fill = CountStones() / (float)CellCount;
            if (fill < 0.15f)
                return GoMatchPhase.Opening;

            if (fill < 0.6f)
                return GoMatchPhase.Middle;

            return GoMatchPhase.Endgame;
        }

        public void Undo()
        {
            RestoreUndo();
        }

        public List<int> LegalMoves(int color)
        {
            List<int> moves = new List<int>();
            for (int i = 0; i < CellCount; i++)
            {
                if (cells[i] != Empty)
                    continue;

                if (TryPlay(i, color))
                {
                    Undo();
                    moves.Add(i);
                }
            }

            moves.Add(Pass);
            return moves;
        }

        public bool TryRandomPoint(int color, Random random)
        {
            for (int attempt = 0; attempt < 16; attempt++)
            {
                int move = random.Next(CellCount);
                if (TryPlay(move, color))
                    return true;
            }

            return false;
        }

        int Area(int color)
        {
            int score = 0;
            for (int i = 0; i < CellCount; i++)
            {
                if (cells[i] == color)
                    score++;
            }

            int regionGeneration = NextSeenGeneration();
            for (int i = 0; i < CellCount; i++)
            {
                if (cells[i] != Empty || seen[i] == regionGeneration)
                    continue;

                int size = 0;
                int touch = 0;
                int top = 0;
                floodStack[top++] = i;
                seen[i] = regionGeneration;

                while (top > 0)
                {
                    int current = floodStack[--top];
                    size++;
                    int x = current % Size;
                    int y = current / Size;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + Dx[d];
                        int ny = y + Dy[d];
                        if (!Inside(nx, ny))
                            continue;

                        int next = Index(nx, ny);
                        int occupant = cells[next];
                        if (occupant == Empty)
                        {
                            if (seen[next] == regionGeneration)
                                continue;

                            seen[next] = regionGeneration;
                            floodStack[top++] = next;
                        }
                        else if (occupant == Black)
                        {
                            touch |= 1;
                        }
                        else
                        {
                            touch |= 2;
                        }
                    }
                }

                int ownerBit = color == Black ? 1 : 2;
                if (touch == ownerBit)
                    score += size;
            }

            return score;
        }

        bool Apply(int move, int color)
        {
            if (move < 0)
            {
                consecutivePasses++;
                koActive = false;
                return true;
            }

            ulong previousHash = hash;
            bool previousKo = koActive;
            ulong previousForbidden = koForbidden;

            cells[move] = color;
            hash ^= Zobrist[ZobristKey(move, color)];
            consecutivePasses = 0;

            RemoveCapturedNeighbors(move, Opposite(color));

            Flood(move, color);
            if (libertyCount == 0)
                return false;

            if (previousKo && hash == previousForbidden)
                return false;

            koForbidden = previousHash;
            koActive = true;
            return true;
        }

        void RemoveCapturedNeighbors(int move, int opponent)
        {
            int x = move % Size;
            int y = move / Size;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + Dx[d];
                int ny = y + Dy[d];
                if (!Inside(nx, ny))
                    continue;

                int neighbor = Index(nx, ny);
                if (cells[neighbor] != opponent)
                    continue;

                Flood(neighbor, opponent);
                if (libertyCount > 0)
                    continue;

                for (int i = 0; i < group.Count; i++)
                {
                    int index = group[i];
                    int capturedColor = cells[index];
                    cells[index] = Empty;
                    hash ^= Zobrist[ZobristKey(index, capturedColor)];
                    captured.Add(index);
                }
            }
        }

        void Flood(int start, int color)
        {
            group.Clear();
            libertyCount = 0;
            int generation = NextSeenGeneration();
            libertyGeneration++;
            if (libertyGeneration == int.MaxValue)
            {
                Array.Clear(libertySeen, 0, libertySeen.Length);
                libertyGeneration = 1;
            }

            int top = 0;
            floodStack[top++] = start;
            seen[start] = generation;

            while (top > 0)
            {
                int current = floodStack[--top];
                group.Add(current);
                int x = current % Size;
                int y = current / Size;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + Dx[d];
                    int ny = y + Dy[d];
                    if (!Inside(nx, ny))
                        continue;

                    int next = Index(nx, ny);
                    int occupant = cells[next];
                    if (occupant == Empty)
                    {
                        if (libertySeen[next] == libertyGeneration)
                            continue;

                        libertySeen[next] = libertyGeneration;
                        libertyCount++;
                    }
                    else if (occupant == color && seen[next] != generation)
                    {
                        seen[next] = generation;
                        floodStack[top++] = next;
                    }
                }
            }
        }

        int NextSeenGeneration()
        {
            seenGeneration++;
            if (seenGeneration == int.MaxValue)
            {
                Array.Clear(seen, 0, seen.Length);
                seenGeneration = 1;
            }

            return seenGeneration;
        }

        void SaveUndo()
        {
            Array.Copy(cells, undoCells, CellCount);
            undoHash = hash;
            undoKoForbidden = koForbidden;
            undoKoActive = koActive;
            undoPasses = consecutivePasses;
        }

        void RestoreUndo()
        {
            Array.Copy(undoCells, cells, CellCount);
            hash = undoHash;
            koForbidden = undoKoForbidden;
            koActive = undoKoActive;
            consecutivePasses = undoPasses;
        }

        static int ZobristKey(int index, int color)
        {
            return index * 2 + (color - 1);
        }

        static bool Inside(int x, int y)
        {
            return (uint)x < Size && (uint)y < Size;
        }

        static ulong[] BuildZobrist()
        {
            Random random = new Random(20260315);
            ulong[] table = new ulong[CellCount * 2];
            byte[] buffer = new byte[8];
            for (int i = 0; i < table.Length; i++)
            {
                random.NextBytes(buffer);
                table[i] = BitConverter.ToUInt64(buffer, 0);
            }

            return table;
        }
    }
}
