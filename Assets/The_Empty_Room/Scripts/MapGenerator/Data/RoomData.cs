using System.Collections.Generic;
using TER.Definitions;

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
        // Story Room
        //==================================================

        private StoryRoomDefinition storyRoomDefinition;

        public StoryRoomDefinition StoryRoomDefinition =>
            storyRoomDefinition;

        public void SetStoryRoomDefinition(
            StoryRoomDefinition definition)
        {
            storyRoomDefinition = definition;
        }

        //==================================================
        // Origin
        //==================================================

        private int originX;
        private int originY;

        public int OriginX =>
            originX;

        public int OriginY =>
            originY;

        public void SetOrigin(
            int x,
            int y)
        {
            originX = x;
            originY = y;
        }

        //==================================================
        // Size
        //==================================================

        private int width;
        private int height;

        public int Width =>
            width;

        public int Height =>
            height;

        public void SetSize(
            int roomWidth,
            int roomHeight)
        {
            width = roomWidth;
            height = roomHeight;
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