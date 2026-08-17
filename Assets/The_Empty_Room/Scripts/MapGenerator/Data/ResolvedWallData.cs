namespace TER.Data
{
    public enum WallPieceType
    {
        NoConnection,
        OneConnection,
        TwoConnections,
        Junction
    }

    /// <summary>
    /// Result after resolving one WallData.
    /// </summary>
    public class WallResolvedData
    {
        public WallData Wall { get; }

        public WallPieceType PieceType { get; }

        /// <summary>
        /// True if another wall connects to the start of this wall.
        /// </summary>
        public bool StartConnected { get; }

        /// <summary>
        /// True if another wall connects to the end of this wall.
        /// </summary>
        public bool EndConnected { get; }

        public WallResolvedData(
            WallData wall,
            WallPieceType pieceType,
            bool startConnected,
            bool endConnected)
        {
            Wall = wall;
            PieceType = pieceType;
            StartConnected = startConnected;
            EndConnected = endConnected;
        }
    }
}