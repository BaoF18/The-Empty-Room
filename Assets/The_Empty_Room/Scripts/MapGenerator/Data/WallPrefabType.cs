namespace TER.Data
{
    /// <summary>
    /// Logical prefab type for one wall piece.
    ///
    /// These are intentionally simple.
    /// Complex shapes such as L, T and Cross are created
    /// automatically by neighbouring wall pieces.
    /// </summary>
    public enum WallPrefabType
    {
        /// <summary>
        /// Wall has no connection at either end.
        /// </summary>
        Closed,

        /// <summary>
        /// Wall connects at its first/left end only.
        /// </summary>
        LeftEnd,

        /// <summary>
        /// Wall connects at its second/right end only.
        /// </summary>
        RightEnd,

        /// <summary>
        /// Wall connects at both ends.
        /// </summary>
        BothEnds,

        /// <summary>
        /// Fills a gap at one junction end.
        /// </summary>
        EndCap,

        /// <summary>
        /// Fills both sides of a junction gap.
        /// </summary>
        DoubleEndCap
    }
}