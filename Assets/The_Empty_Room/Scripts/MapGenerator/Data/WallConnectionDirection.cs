namespace TER.Data
{
    /// <summary>
    /// Direction from a junction/connection point
    /// toward the connected wall.
    ///
    /// World mapping:
    ///
    /// North = +Z
    /// South = -Z
    /// East  = +X
    /// West  = -X
    /// </summary>
    public enum WallConnectionDirection
    {
        North,
        South,
        East,
        West
    }
}