using System;
using System.Linq;
using TER.Data;

namespace TER.Utilities
{
    public static class RoomUtility
    {
        /// <summary>
        /// Returns the number of cells in the room.
        /// </summary>
        public static int GetRoomSize(RoomData room)
        {
            if (room == null)
            {
                throw new ArgumentNullException(nameof(room));
            }

            return room.Cells.Count;
        }
        /// <summary>
        /// Returns true if the room contains the specified cell.
        /// </summary>
        public static bool Contains(RoomData room, CellData cell)
        {
            if (room == null)
            {
                throw new ArgumentNullException(nameof(room));
            }

            return room.Cells.Contains(cell);
        }
    }
}