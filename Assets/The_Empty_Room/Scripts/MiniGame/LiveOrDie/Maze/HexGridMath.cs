using UnityEngine;

/// <summary>
/// Handles mathematical conversions between Unity 3D World Space and Hexagonal Axial Grid Space.
/// </summary>
public static class HexGridMath
{
    // The distance from the center to any corner of the hexagon.
    // Adjust this to match your 3D model's actual scale in Unity.
    public static float hexSize = 2f;

    /// <summary>
    /// Converts a 3D world position into 2D axial coordinates (Q, R) for a Pointy-Topped hexagon.
    /// </summary>
    public static Vector2Int WorldToHex(Vector3 position)
    {
        float q = (Mathf.Sqrt(3f) / 3f * position.x - 1f / 3f * position.z) / hexSize;
        float r = (2f / 3f * position.z) / hexSize;

        return HexRound(q, r);
    }

    /// <summary>
    /// Rounds floating-point hex coordinates to the nearest integer grid coordinates.
    /// </summary>
    public static Vector2Int HexRound(float q, float r)
    {
        float s = -q - r;

        int rx = Mathf.RoundToInt(q);
        int ry = Mathf.RoundToInt(r);
        int rz = Mathf.RoundToInt(s);

        float xDiff = Mathf.Abs(rx - q);
        float yDiff = Mathf.Abs(ry - r);
        float zDiff = Mathf.Abs(rz - s);

        if (xDiff > yDiff && xDiff > zDiff)
        {
            rx = -ry - rz;
        }
        else if (yDiff > zDiff)
        {
            ry = -rx - rz;
        }

        return new Vector2Int(rx, ry);
    }
}

