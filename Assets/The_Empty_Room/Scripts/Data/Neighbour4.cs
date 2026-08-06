namespace TER.Data
{
    public class Neighbour4
    {
        private CellData north;
        private CellData south;
        private CellData east;
        private CellData west;

        public CellData North => north;
        public CellData South => south;
        public CellData East => east;
        public CellData West => west;

        public bool HasNorth => north != null;

        public bool HasSouth => south != null;

        public bool HasEast => east != null;

        public bool HasWest => west != null;

        public Neighbour4(
            CellData north,
            CellData south,
            CellData east,
            CellData west)
        {
            this.north = north;
            this.south = south;
            this.east = east;
            this.west = west;
        }
    }
}