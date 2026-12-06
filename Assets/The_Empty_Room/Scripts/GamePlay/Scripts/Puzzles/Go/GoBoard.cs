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
        static readonly int[] Neighbor8Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] Neighbor8Dy = { 0, 0, 1, -1, 1, -1, 1, -1 };
        static readonly ulong[] Zobrist = BuildZobrist();

        readonly int[] cells = new int[CellCount];
        readonly int[] undoCells = new int[CellCount];
        readonly int[] seen = new int[CellCount];
        readonly int[] libertySeen = new int[CellCount];
        readonly int[] floodStack = new int[CellCount];
        readonly List<int> group = new List<int>(CellCount);
        readonly List<int> captured = new List<int>(CellCount);
        readonly HashSet<ulong> history = new HashSet<ulong>();

        ulong hash;
        ulong koForbidden;
        bool koActive;
        int consecutivePasses;
        int lastMove = Pass;
        int seenGeneration;
        int libertyGeneration;
        int libertyCount;
        int lastLiberty = Pass;

        ulong undoHash;
        ulong undoKoForbidden;
        bool undoKoActive;
        int undoPasses;
        int undoLastMove = Pass;
        bool undoAddedHistory;
        ulong undoAddedHash;

        public GoBoard()
        {
            history.Add(0UL);
        }

        public int ConsecutivePasses => consecutivePasses;
        public int LastMove => lastMove;
        public int LastCapturedCount => captured.Count;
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
            lastMove = Pass;
            history.Clear();
            history.Add(0UL);
        }

        public void CopyFrom(GoBoard other)
        {
            Array.Copy(other.cells, cells, CellCount);
            hash = other.hash;
            koForbidden = other.koForbidden;
            koActive = other.koActive;
            consecutivePasses = other.consecutivePasses;
            lastMove = other.lastMove;
            history.Clear();
            foreach (ulong pastHash in other.history)
                history.Add(pastHash);
        }

        public GoBoard Clone()
        {
            GoBoard copy = new GoBoard();
            copy.CopyFrom(this);
            return copy;
        }

        public bool TryPlay(int move, int color)
        {
            if (color != Black && color != White)
                return false;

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

        public bool TryRandomPoint(int color, Random random, out int playedMove)
        {
            int opponent = Opposite(color);
            if (lastMove >= 0)
            {
                int lx = lastMove % Size;
                int ly = lastMove / Size;

                Flood(lastMove, opponent);
                if (libertyCount == 1 && lastLiberty >= 0 && TryPlay(lastLiberty, color))
                {
                    playedMove = lastLiberty;
                    return true;
                }

                for (int d = 0; d < 4; d++)
                {
                    int nx = lx + Dx[d];
                    int ny = ly + Dy[d];
                    if (!Inside(nx, ny))
                        continue;

                    int neighbor = Index(nx, ny);
                    if (cells[neighbor] != color)
                        continue;

                    Flood(neighbor, color);
                    if (libertyCount == 1 && lastLiberty >= 0)
                    {
                        int saveMove = lastLiberty;
                        if (!IsOwnSinglePointEye(saveMove, color) && TryPlay(saveMove, color))
                        {
                            Flood(saveMove, color);
                            if (libertyCount >= 2)
                            {
                                playedMove = saveMove;
                                return true;
                            }

                            Undo();
                        }
                    }
                }

                int startDir = random.Next(8);
                for (int i = 0; i < 8; i++)
                {
                    int dir = (startDir + i) & 7;
                    int nx = lx + Neighbor8Dx[dir];
                    int ny = ly + Neighbor8Dy[dir];
                    if (!Inside(nx, ny))
                        continue;

                    int localMove = Index(nx, ny);
                    if (IsOwnSinglePointEye(localMove, color))
                        continue;

                    if (TryPlay(localMove, color))
                    {
                        playedMove = localMove;
                        return true;
                    }
                }
            }

            for (int attempt = 0; attempt < 24; attempt++)
            {
                int move = random.Next(CellCount);
                if (IsOwnSinglePointEye(move, color))
                    continue;

                if (TryPlay(move, color))
                {
                    playedMove = move;
                    return true;
                }
            }

            playedMove = Pass;
            return false;
        }

        public bool IsOwnSinglePointEye(int index, int color)
        {
            if (index < 0 || index >= CellCount || cells[index] != Empty)
                return false;

            int x = index % Size;
            int y = index / Size;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + Dx[d];
                int ny = y + Dy[d];
                if (!Inside(nx, ny))
                    continue;

                if (cells[Index(nx, ny)] != color)
                    return false;
            }

            int diagonalEnemies = 0;
            int diagonalTotal = 0;
            for (int d = 4; d < 8; d++)
            {
                int nx = x + Neighbor8Dx[d];
                int ny = y + Neighbor8Dy[d];
                if (!Inside(nx, ny))
                    continue;

                diagonalTotal++;
                if (cells[Index(nx, ny)] == Opposite(color))
                    diagonalEnemies++;
            }

            return diagonalTotal == 4 ? diagonalEnemies <= 1 : diagonalEnemies == 0;
        }

        public int ScoreMoveHeuristic(int move, int color, int previousMove)
        {
            if (move < 0)
                return -500;

            int score = 0;
            int opponent = Opposite(color);
            int x = move % Size;
            int y = move / Size;

            for (int d = 0; d < 4; d++)
            {
                int nx = x + Dx[d];
                int ny = y + Dy[d];
                if (!Inside(nx, ny))
                    continue;

                int neighbor = Index(nx, ny);
                int occupant = cells[neighbor];
                if (occupant == opponent)
                {
                    Flood(neighbor, opponent);
                    if (libertyCount == 1)
                        score += 120 + group.Count * 35;
                    else if (libertyCount == 2)
                        score += 32 + group.Count * 6;
                    else
                        score += 8;
                }
                else if (occupant == color)
                {
                    Flood(neighbor, color);
                    if (libertyCount == 1)
                        score += 95 + group.Count * 25;
                    else if (libertyCount == 2)
                        score += 20;
                    else
                        score += 5;
                }
            }

            if (previousMove >= 0)
            {
                int px = previousMove % Size;
                int py = previousMove / Size;
                int dist = Math.Abs(x - px) + Math.Abs(y - py);
                if (dist == 1)
                    score += 55;
                else if (dist == 2)
                    score += 30;
                else if (dist == 3)
                    score += 12;
            }

            if (IsStarPoint(x, y))
                score += 14;
            else if (x >= 2 && x <= Size - 3 && y >= 2 && y <= Size - 3)
                score += 6;
            else if (x == 0 || y == 0 || x == Size - 1 || y == Size - 1)
                score -= 8;

            score += ScoreOpeningBook(x, y);
            score += ScoreLocalShape(x, y, color, opponent);

            if (IsOwnSinglePointEye(move, color))
                score -= 200;

            return score;
        }

        int ScoreOpeningBook(int x, int y)
        {
            int stones = CountStones();
            if (stones >= 14)
                return 0;

            int bonus = 0;
            bool cornerX = x == 3 || x == 15 || x == 2 || x == 16;
            bool cornerY = y == 3 || y == 15 || y == 2 || y == 16;
            if (cornerX && cornerY)
            {
                int cx = x < 9 ? 3 : 15;
                int cy = y < 9 ? 3 : 15;
                if (IsAreaClear(cx, cy, 2))
                    bonus += (x == cx && y == cy) ? 42 : 34;
            }

            int[] cornersX = { 3, 15, 3, 15 };
            int[] cornersY = { 3, 3, 15, 15 };
            for (int i = 0; i < 4; i++)
            {
                int cx = cornersX[i];
                int cy = cornersY[i];
                if (cells[Index(cx, cy)] == Empty)
                    continue;

                int dx = Math.Abs(x - cx);
                int dy = Math.Abs(y - cy);
                if ((dx == 2 && dy == 0) || (dx == 0 && dy == 2) || (dx == 2 && dy == 1) || (dx == 1 && dy == 2))
                {
                    if (x >= 2 && x <= Size - 3 && y >= 2 && y <= Size - 3)
                        bonus += 26;
                }
            }

            return bonus;
        }

        bool IsAreaClear(int centerX, int centerY, int radius)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int nx = centerX + dx;
                    int ny = centerY + dy;
                    if (Inside(nx, ny) && cells[Index(nx, ny)] != Empty)
                        return false;
                }
            }

            return true;
        }

        int ScoreLocalShape(int x, int y, int color, int opponent)
        {
            int shape = 0;

            int n = CellAt(x, y + 1);
            int s = CellAt(x, y - 1);
            int e = CellAt(x + 1, y);
            int w = CellAt(x - 1, y);
            int ne = CellAt(x + 1, y + 1);
            int nw = CellAt(x - 1, y + 1);
            int se = CellAt(x + 1, y - 1);
            int sw = CellAt(x - 1, y - 1);

            // Hane (Bẻ đầu quân đối phương khi hai bên đang áp sát)
            if ((n == opponent && (ne == color || nw == color)) ||
                (s == opponent && (se == color || sw == color)) ||
                (e == opponent && (ne == color || se == color)) ||
                (w == opponent && (nw == color || sw == color)))
            {
                shape += 24;
            }

            // Cut / Connect (Chặt hoặc nối tại điểm khuyết chữ L của đối phương hoặc của mình)
            if ((n == opponent && e == opponent && ne != opponent) ||
                (n == opponent && w == opponent && nw != opponent) ||
                (s == opponent && e == opponent && se != opponent) ||
                (s == opponent && w == opponent && sw != opponent))
            {
                shape += 32;
            }

            if ((n == color && e == color && ne == opponent) ||
                (n == color && w == color && nw == opponent) ||
                (s == color && e == color && se == opponent) ||
                (s == color && w == color && sw == opponent))
            {
                shape += 30;
            }

            // Tiger's Mouth (Miệng hổ: nối chéo bảo vệ điểm cắt)
            if ((ne == color && nw == color && n == Empty) ||
                (se == color && sw == color && s == Empty) ||
                (ne == color && se == color && e == Empty) ||
                (nw == color && sw == color && w == Empty))
            {
                shape += 20;
            }

            // Phạt Empty Triangle (Tam giác rỗng — hình cờ xấu không có quân địch ở góc khuyết)
            if ((n == color && e == color && ne == Empty) ||
                (n == color && w == color && nw == Empty) ||
                (s == color && e == color && se == Empty) ||
                (s == color && w == color && sw == Empty))
            {
                shape -= 28;
            }

            return shape;
        }

        int CellAt(int x, int y)
        {
            return Inside(x, y) ? cells[Index(x, y)] : -1;
        }

        static bool IsStarPoint(int x, int y)
        {
            bool sx = x == 3 || x == 9 || x == 15;
            bool sy = y == 3 || y == 9 || y == 15;
            return sx && sy;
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
                lastMove = Pass;
                return true;
            }

            ulong previousHash = hash;
            bool previousKo = koActive;
            ulong previousForbidden = koForbidden;

            cells[move] = color;
            hash ^= Zobrist[ZobristKey(move, color)];
            consecutivePasses = 0;
            lastMove = move;

            RemoveCapturedNeighbors(move, Opposite(color));

            Flood(move, color);
            if (libertyCount == 0)
                return false;

            if (previousKo && hash == previousForbidden)
                return false;

            if (history.Contains(hash))
                return false;

            undoAddedHistory = history.Add(hash);
            undoAddedHash = hash;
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
            lastLiberty = Pass;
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
                        lastLiberty = next;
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
            undoLastMove = lastMove;
            undoAddedHistory = false;
        }

        void RestoreUndo()
        {
            if (undoAddedHistory)
            {
                history.Remove(undoAddedHash);
                undoAddedHistory = false;
            }

            Array.Copy(undoCells, cells, CellCount);
            hash = undoHash;
            koForbidden = undoKoForbidden;
            koActive = undoKoActive;
            consecutivePasses = undoPasses;
            lastMove = undoLastMove;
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
