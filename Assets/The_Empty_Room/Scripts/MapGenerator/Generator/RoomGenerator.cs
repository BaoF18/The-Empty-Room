using System;
using System.Collections.Generic;
using TER.Data;
using TER.Utilities;

namespace TER.Generator
{
    /// <summary>
    /// Generates rooms with dynamic width and height.
    ///
    /// Room size is measured in cells.
    /// Each room can have a different width and height.
    /// </summary>
    public class RoomGenerator
    {
        //==================================================
        // Room Size Range
        //==================================================

        private readonly int minWidth;
        private readonly int maxWidth;

        private readonly int minHeight;
        private readonly int maxHeight;

        //==================================================
        // Random
        //==================================================

        private readonly Random random;

        //==================================================
        // Constructor
        //==================================================

        public RoomGenerator(
            int minWidth,
            int maxWidth,
            int minHeight,
            int maxHeight,
            int seed)
        {
            if (minWidth <= 0)
                throw new ArgumentOutOfRangeException(nameof(minWidth));

            if (maxWidth < minWidth)
                throw new ArgumentOutOfRangeException(nameof(maxWidth));

            if (minHeight <= 0)
                throw new ArgumentOutOfRangeException(nameof(minHeight));

            if (maxHeight < minHeight)
                throw new ArgumentOutOfRangeException(nameof(maxHeight));

            this.minWidth = minWidth;
            this.maxWidth = maxWidth;

            this.minHeight = minHeight;
            this.maxHeight = maxHeight;

            random = new Random(seed);
        }

        //==================================================
        // Generate
        //==================================================

        public void Generate(GridData grid)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            grid.ClearRooms();

            int roomId = 0;

            int startX = 0;

            while (startX < grid.GridWidth)
            {
                int roomWidth =
                    GetRoomSize(
                        startX,
                        grid.GridWidth,
                        minWidth,
                        maxWidth
                    );

                int startY = 0;

                while (startY < grid.GridHeight)
                {
                    int roomHeight =
                        GetRoomSize(
                            startY,
                            grid.GridHeight,
                            minHeight,
                            maxHeight
                        );

                    RoomData room =
                        CreateRoom(
                            grid,
                            roomId,
                            startX,
                            startY,
                            roomWidth,
                            roomHeight
                        );

                    grid.AddRoom(room);

                    roomId++;

                    startY += roomHeight;
                }

                startX += roomWidth;
            }
        }

        //==================================================
        // Get Room Size
        //==================================================

        private int GetRoomSize(
            int start,
            int totalSize,
            int minSize,
            int maxSize)
        {
            int remaining =
                totalSize - start;

            //==================================================
            // Remaining space is smaller than minimum
            //
            // This can happen near the edge.
            // Return all remaining cells as one room.
            //==================================================

            if (remaining <= minSize)
            {
                return remaining;
            }

            //==================================================
            // Remaining space fits normally
            //==================================================

            int maximum =
                Math.Min(
                    maxSize,
                    remaining
                );

            return random.Next(
                minSize,
                maximum + 1
            );
        }

        //==================================================
        // Create Room
        //==================================================

        private RoomData CreateRoom(
            GridData grid,
            int roomId,
            int startX,
            int startY,
            int width,
            int height)
        {
            RoomData room =
                new RoomData(roomId);

            int endX =
                Math.Min(
                    startX + width,
                    grid.GridWidth
                );

            int endY =
                Math.Min(
                    startY + height,
                    grid.GridHeight
                );

            for (int x = startX; x < endX; x++)
            {
                for (int y = startY; y < endY; y++)
                {
                    CellData cell =
                        GridUtility.GetCellSafe(
                            grid,
                            x,
                            y
                        );

                    if (cell == null)
                    {
                        continue;
                    }

                    room.AddCell(cell);
                }
            }

            return room;
        }
    }
}