using System.Collections.Generic;
using TER.Definitions;

namespace TER.Data
{
    /// <summary>
    /// One logical grid cell.
    /// Contains only world data.
    /// </summary>
    public class CellData
    {
        //==================================================
        // Position
        //==================================================

        private readonly int cellX;
        private readonly int cellY;

        public int CellX => cellX;
        public int CellY => cellY;

        //==================================================
        // Visited
        //==================================================

        private bool visited;

        public bool Visited
        {
            get => visited;
            set => visited = value;
        }

        //==================================================
        // Room
        //==================================================

        private int roomId;

        public int RoomId
        {
            get => roomId;
            set => roomId = value;
        }

        //==================================================
        // Build State
        //==================================================

        private bool isBuilt;

        public bool IsBuilt
        {
            get => isBuilt;
            set => isBuilt = value;
        }

        //==================================================
        // Floor / Ceiling
        //==================================================

        private FloorDefinition floor;
        private CeilingDefinition ceiling;

        public FloorDefinition Floor
        {
            get => floor;
            set => floor = value;
        }

        public CeilingDefinition Ceiling
        {
            get => ceiling;
            set => ceiling = value;
        }

        //==================================================
        // Specials
        //==================================================

        private readonly List<SpecialDefinition> specials;

        public IReadOnlyList<SpecialDefinition> Specials =>
            specials;

        //==================================================
        // Shared Walls
        //==================================================

        private WallData northWall;
        private WallData eastWall;
        private WallData southWall;
        private WallData westWall;

        public WallData NorthWall
        {
            get => northWall;
            set => northWall = value;
        }

        public WallData EastWall
        {
            get => eastWall;
            set => eastWall = value;
        }

        public WallData SouthWall
        {
            get => southWall;
            set => southWall = value;
        }

        public WallData WestWall
        {
            get => westWall;
            set => westWall = value;
        }

        //==================================================
        // Special Room
        //==================================================

        private bool replacedBySpecial;

        public bool ReplacedBySpecial =>
            replacedBySpecial;

        public void SetReplacedBySpecial(bool value)
        {
            replacedBySpecial = value;
        }

        //==================================================
        // Constructor
        //==================================================

        public CellData(int x, int y)
        {
            cellX = x;
            cellY = y;

            roomId = -1;

            isBuilt = false;
            visited = false;

            floor = null;
            ceiling = null;

            specials =
                new List<SpecialDefinition>();
        }

        //==================================================
        // Special Management
        //==================================================

        public void AddSpecial(
            SpecialDefinition special)
        {
            if (special == null)
                return;

            if (!specials.Contains(special))
            {
                specials.Add(special);
            }
        }

        public void RemoveSpecial(
            SpecialDefinition special)
        {
            if (special == null)
                return;

            specials.Remove(special);
        }

        public void ClearSpecials()
        {
            specials.Clear();
        }

        public bool HasSpecial(
            SpecialDefinition special)
        {
            if (special == null)
                return false;

            return specials.Contains(special);
        }
    }
}