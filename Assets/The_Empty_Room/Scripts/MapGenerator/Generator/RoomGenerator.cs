using System;
using System.Collections.Generic;
using TER.Data;

namespace TER.Generator
{
    public class RoomGenerator
    {
        /// <summary>
        /// Creates an empty room.
        /// </summary>
        public RoomData CreateRoom(int roomId)
        {
            return new RoomData(roomId);
        }
        /// <summary>
        /// Adds every cell into the room.
        /// </summary>
        public void AddCells(
            RoomData room,
            IEnumerable<CellData> cells)
        {
            if (room == null)
            {
                throw new ArgumentNullException(nameof(room));
            }

            if (cells == null)
            {
                throw new ArgumentNullException(nameof(cells));
            }

            foreach (CellData cell in cells)
            {
                room.AddCell(cell);
            }
        }
    }
}