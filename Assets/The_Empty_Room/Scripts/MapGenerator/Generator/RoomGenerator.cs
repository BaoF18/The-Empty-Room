using System;
using TER.Data;
using TER.Utilities;

namespace TER.Generator
{
    public class RoomGenerator
    {
        private readonly int roomSize;

        public RoomGenerator(int roomSize)
        {
            if (roomSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(roomSize));
            }

            this.roomSize = roomSize;
        }

        //==================================================
        // Generate Rooms
        //==================================================

        public void Generate(GridData grid)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            grid.ClearRooms();

            int roomId = 0;

            for (int startX = 0; startX < grid.GridWidth; startX += roomSize)
            {
                for (int startY = 0; startY < grid.GridHeight; startY += roomSize)
                {
                    RoomData room = CreateRoom( grid, roomId, startX, startY);

                    if (room != null)
                    {
                        grid.AddRoom(room);
                        roomId++;
                    }
                }
            }
        }

        //==================================================
        // Create Room
        //==================================================

        private RoomData CreateRoom( GridData grid, int roomId, int startX, int startY)
        {
            RoomData room = new RoomData(roomId);

            int endX =
                Math.Min(startX + roomSize, grid.GridWidth);

            int endY =
                Math.Min(startY + roomSize, grid.GridHeight);

            for (int x = startX; x < endX; x++)
            {
                for (int y = startY; y < endY; y++)
                {
                    CellData cell =
                        GridUtility.GetCellSafe(grid, x, y);

                    if (cell == null)
                    {
                        continue;
                    }

                    room.AddCell(cell);
                }
            }

            if (room.Cells.Count == 0)
            {
                return null;
            }

            return room;
        }
    }
}