using System.Collections.Generic;

namespace TER.Data
{
    public class RoomData
    {
        //==================================================
        // Identity
        //==================================================

        private readonly int roomId;

        public int RoomId => roomId;

        //==================================================
        // Cells
        //==================================================

        private readonly List<CellData> cells;

        public IReadOnlyList<CellData> Cells =>
            cells;

        //==================================================
        // Flags
        //==================================================

        private bool isStoryRoom;
        private bool isLocked;

        public bool IsStoryRoom
        {
            get => isStoryRoom;
            set => isStoryRoom = value;
        }

        public bool IsLocked
        {
            get => isLocked;
            set => isLocked = value;
        }

        //==================================================
        // Constructor
        //==================================================

        public RoomData(int roomId)
        {
            this.roomId = roomId;

            cells =
                new List<CellData>();

            isStoryRoom = false;
            isLocked = false;
        }

        //==================================================
        // Add Cell
        //==================================================

        public void AddCell(CellData cell)
        {
            if (cell == null)
                return;

            if (cells.Contains(cell))
                return;

            cells.Add(cell);

            cell.RoomId = roomId;
        }
    }
}