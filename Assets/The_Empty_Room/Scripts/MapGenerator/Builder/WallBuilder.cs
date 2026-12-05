using System;
using System.Collections.Generic;
using TER.Data;
using TER.Definitions;
using UnityEngine;

namespace TER.Builder
{
    public class WallBuilder : MonoBehaviour
    {
        //==================================================
        // Definitions
        //==================================================

        [Header("Wall Set")]
        [SerializeField]
        private WallSetDefinition wallSet;

        //==================================================
        // World
        //==================================================

        [Header("World")]
        [SerializeField]
        private float cellSize = 5f;

        [SerializeField]
        private float wallHeight = 3f;

        [SerializeField]
        private float floorHeight = 5f;

        //==================================================
        // Prefab Convention
        //==================================================

        [Header("Prefab Convention")]
        [Tooltip(
            "OneConnection prefab must have its connection end " +
            "pointing toward local +X when its authored rotation is used."
        )]
        [SerializeField]
        private bool oneConnectionAtPositiveX = true;

        //==================================================
        // Random
        //==================================================

        [Header("Random")]
        [SerializeField]
        private int seed = 12345;

        private System.Random random;

        //==================================================
        // Grid Cache
        //==================================================

        private int currentGridWidth;
        private int currentGridHeight;

        //==================================================
        // Unity
        //==================================================

        private void Awake()
        {
            random = new System.Random(seed);
        }

        public void SetSeed(int masterSeed)
        {
            seed = masterSeed;
            random = new System.Random(seed);
        }

        //==================================================
        // Build
        //==================================================

        public void Build(
            GridData grid,
            int chunkX,
            int chunkY,
            int floorIndex)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(
                    nameof(grid)
                );
            }

            if (wallSet == null)
            {
                Debug.LogError(
                    "WallBuilder requires WallSetDefinition."
                );

                return;
            }

            currentGridWidth = grid.GridWidth;
            currentGridHeight = grid.GridHeight;

            //==================================================
            // Build connectivity map.
            //
            // IMPORTANT:
            //
            // A connection point is NOT only a perpendicular
            // junction.
            //
            // Any point shared by 2 or more wall segments is
            // a junction point.
            //
            // This gives:
            //
            // 1C [J] 2C [J] 2C [J] 1C
            //
            // for a continuous straight wall.
            //==================================================

            Dictionary<GridPoint, List<WallData>>
                pointWalls =
                BuildPointWallMap(grid);

            HashSet<GridPoint> connectionPoints =
                FindConnectionPoints(pointWalls);

            //Debug.Log(
            //    $"WallBuilder: " +
            //    $"Grid ({grid.GridWidth}x{grid.GridHeight}) " +
            //    $"Chunk ({chunkX},{chunkY}) " +
            //    $"ConnectionPoints={connectionPoints.Count}"
            //);

            //==================================================
            // Build every individual wall.
            //==================================================

            foreach (WallData wall in grid.Walls)
            {
                if (wall == null)
                {
                    continue;
                }

                if (!wall.Exists)
                {
                    continue;
                }

                BuildWall(
                    wall,
                    connectionPoints,
                    chunkX,
                    chunkY,
                    floorIndex
                );
            }

            //==================================================
            // Build ONE junction at every shared endpoint.
            //
            // This includes:
            //
            // Straight:
            //
            // Wall [J] Wall
            //
            // L:
            //
            //      Wall
            //       |
            // [J]----+
            //
            // T:
            //
            //       |
            //       |
            // [J]---+
            //       |
            //
            // Cross:
            //
            //       |
            //       |
            // ---[J]---
            //       |
            //       |
            //==================================================

            foreach (GridPoint point in connectionPoints)
            {
                BuildJunction(
                    point,
                    chunkX,
                    chunkY,
                    floorIndex
                );
            }
        }

        //==================================================
        // Build Point Wall Map
        //==================================================

        private Dictionary<GridPoint, List<WallData>>
            BuildPointWallMap(
                GridData grid)
        {
            Dictionary<GridPoint, List<WallData>>
                map =
                new Dictionary<GridPoint, List<WallData>>();

            foreach (WallData wall in grid.Walls)
            {
                if (wall == null)
                {
                    continue;
                }

                if (!wall.Exists)
                {
                    continue;
                }

                GridPoint start =
                    GetStartPoint(wall);

                GridPoint end =
                    GetEndPoint(wall);

                AddWallToPoint(
                    map,
                    start,
                    wall
                );

                AddWallToPoint(
                    map,
                    end,
                    wall
                );
            }

            return map;
        }

        //==================================================
        // Add Wall To Point
        //==================================================

        private void AddWallToPoint(
            Dictionary<GridPoint, List<WallData>> map,
            GridPoint point,
            WallData wall)
        {
            if (!map.TryGetValue(
                    point,
                    out List<WallData> walls))
            {
                walls =
                    new List<WallData>();

                map.Add(
                    point,
                    walls
                );
            }

            if (!walls.Contains(wall))
            {
                walls.Add(wall);
            }
        }

        //==================================================
        // Find Connection Points
        //==================================================

        private HashSet<GridPoint> FindConnectionPoints(
            Dictionary<GridPoint, List<WallData>>
                pointWalls)
        {
            HashSet<GridPoint> result =
                new HashSet<GridPoint>();

            foreach (
                KeyValuePair<
                    GridPoint,
                    List<WallData>
                > pair
                in pointWalls)
            {
                //==================================================
                // Two or more walls share this point.
                //
                // Therefore this point needs a junction.
                //
                // This intentionally includes:
                //
                // - same orientation
                // - perpendicular
                // - L
                // - T
                // - Cross
                //==================================================

                if (pair.Value.Count >= 2)
                {
                    result.Add(pair.Key);
                }
            }

            return result;
        }

        //==================================================
        // Build Wall
        //==================================================

        private void BuildWall(
            WallData wall,
            HashSet<GridPoint> connectionPoints,
            int chunkX,
            int chunkY,
            int floorIndex)
        {
            GridPoint start =
                GetStartPoint(wall);

            GridPoint end =
                GetEndPoint(wall);

            bool startConnected =
                connectionPoints.Contains(start);

            bool endConnected =
                connectionPoints.Contains(end);

            //==================================================
            // Definition
            //
            // 2 connections:
            //
            // [J] ===== [J]
            //
            // 1 connection:
            //
            // [J] =====
            //
            // or
            //
            // ===== [J]
            //
            // 0:
            //
            // =====
            //==================================================

            WallDefinition definition;

            if (startConnected &&
                endConnected)
            {
                definition =
                    wallSet.TwoConnections;
            }
            else if (startConnected ||
                     endConnected)
            {
                definition =
                    wallSet.OneConnection;
            }
            else
            {
                definition =
                    wallSet.NoConnection;
            }

            if (definition == null)
            {
                Debug.LogWarning(
                    $"Missing WallDefinition for wall " +
                    $"{wall.Direction} " +
                    $"at {start} -> {end}"
                );

                return;
            }

            //==================================================
            // Random prefab
            //==================================================

            GameObject prefab =
                definition.GetRandomPrefab(
                    random
                );

            if (prefab == null)
            {
                Debug.LogWarning(
                    "WallDefinition has no valid prefab."
                );

                return;
            }

            //==================================================
            // Position
            //==================================================

            Vector3 position =
                CalculateWallPosition(
                    wall,
                    chunkX,
                    chunkY,
                    floorIndex
                );

            //==================================================
            // Rotation
            //==================================================

            Quaternion rotation =
                CalculateWallRotation(
                    wall,
                    startConnected,
                    endConnected,
                    prefab
                );

            //==================================================
            // Spawn
            //==================================================

            GameObject instance =
                Instantiate(
                    prefab,
                    position,
                    rotation,
                    transform
                );

            if (instance == null)
            {
                return;
            }

            instance.name =
                $"Wall_{wall.Direction}_{start}_{end}";

            wall.IsBuilt = true;
        }

        //==================================================
        // Build Junction
        //==================================================

        private void BuildJunction(
            GridPoint point,
            int chunkX,
            int chunkY,
            int floorIndex)
        {
            if (wallSet.Junction == null)
            {
                Debug.LogWarning(
                    "WallSetDefinition has no Junction definition."
                );

                return;
            }

            GameObject prefab =
                wallSet.Junction.GetRandomPrefab(
                    random
                );

            if (prefab == null)
            {
                Debug.LogWarning(
                    "No Junction prefab assigned."
                );

                return;
            }

            Vector3 position =
                GridPointToWorld(
                    point,
                    chunkX,
                    chunkY,
                    floorIndex
                );

            //==================================================
            // Junction keeps its authored rotation.
            //==================================================

            Quaternion rotation =
                prefab.transform.rotation;

            GameObject instance =
                Instantiate(
                    prefab,
                    position,
                    rotation,
                    transform
                );

            if (instance != null)
            {
                instance.name =
                    $"Junction_{point.X}_{point.Y}";
            }
        }

        //==================================================
        // Wall Position
        //==================================================

        private Vector3 CalculateWallPosition(
            WallData wall,
            int chunkX,
            int chunkY,
            int floorIndex)
        {
            GridPoint start =
                GetStartPoint(wall);

            GridPoint end =
                GetEndPoint(wall);

            //==================================================
            // Exact midpoint of this 5m wall.
            //==================================================

            float localX =
                (start.X + end.X) *
                0.5f *
                cellSize;

            float localZ =
                (start.Y + end.Y) *
                0.5f *
                cellSize;

            //==================================================
            // Chunk dimensions are derived from GridData.
            //==================================================

            float chunkWidth =
                currentGridWidth *
                cellSize;

            float chunkHeight =
                currentGridHeight *
                cellSize;

            float worldX =
                chunkX * chunkWidth +
                localX;

            float worldZ =
                chunkY * chunkHeight +
                localZ;

            //==================================================
            // Wall pivot is at floor level.
            //==================================================

            float worldY =
                floorIndex *
                floorHeight;

            return new Vector3(
                worldX,
                worldY,
                worldZ
            );
        }

        //==================================================
        // Grid Point -> World
        //==================================================

        private Vector3 GridPointToWorld(
            GridPoint point,
            int chunkX,
            int chunkY,
            int floorIndex)
        {
            float chunkWidth =
                currentGridWidth *
                cellSize;

            float chunkHeight =
                currentGridHeight *
                cellSize;

            float worldX =
                chunkX * chunkWidth +
                point.X * cellSize;

            float worldZ =
                chunkY * chunkHeight +
                point.Y * cellSize;

            float worldY =
                floorIndex *
                floorHeight;

            return new Vector3(
                worldX,
                worldY,
                worldZ
            );
        }

        //==================================================
        // Wall Rotation
        //==================================================

        private Quaternion CalculateWallRotation(
            WallData wall,
            bool startConnected,
            bool endConnected,
            GameObject prefab)
        {
            //==================================================
            // Determine the direction from START -> END.
            //
            // Horizontal:
            //
            // START -----> END
            //       +X
            //
            // Vertical:
            //
            // START
            //   |
            //   |
            //   v
            //  END
            //
            //       +Z
            //==================================================

            Vector3 wallAxis =
                GetWallAxisDirection(wall);

            Vector3 requiredLocalXDirection;

            //==================================================
            // NO CONNECTION
            //
            // Standard wall direction.
            //==================================================

            if (!startConnected &&
                !endConnected)
            {
                requiredLocalXDirection =
                    wallAxis;
            }

            //==================================================
            // TWO CONNECTIONS
            //
            // Either direction works geometrically because
            // both ends are connection ends.
            //
            // Keep a deterministic orientation.
            //==================================================

            else if (startConnected &&
                     endConnected)
            {
                requiredLocalXDirection =
                    wallAxis;
            }

            //==================================================
            // CONNECTION AT START ONLY
            //
            // This is the critical case.
            //
            // Wall:
            //
            // [J] ========
            //  ^
            //  |
            //
            // The prefab's local +X must point LEFT,
            // from the wall body toward START/Junction.
            //
            // Therefore:
            //
            // +X -> -wallAxis
            //==================================================

            else if (startConnected)
            {
                requiredLocalXDirection =
                    -wallAxis;
            }

            //==================================================
            // CONNECTION AT END ONLY
            //
            // Wall:
            //
            // ======== [J]
            //              ^
            //
            // local +X must point RIGHT toward END/Junction.
            //==================================================

            else
            {
                requiredLocalXDirection =
                    wallAxis;
            }

            //==================================================
            // Safety.
            //==================================================

            if (requiredLocalXDirection.sqrMagnitude <
                0.0001f)
            {
                requiredLocalXDirection =
                    Vector3.right;
            }

            requiredLocalXDirection.Normalize();

            //==================================================
            // Topology rotation
            //
            // We want:
            //
            // prefab local +X
            //
            // to point toward the actual connection.
            //==================================================

            Quaternion directionRotation =
                Quaternion.FromToRotation(
                    Vector3.right,
                    requiredLocalXDirection
                );

            //==================================================
            // Authored prefab rotation.
            //
            // IMPORTANT:
            //
            // The OneConnection convention says the connection
            // is local +X at authored rotation.
            //
            // Therefore topology rotation is the actual
            // rotation we need to apply.
            //
            // We only preserve the prefab's authored rotation
            // if it is actually being used as a local offset.
            //==================================================

            Quaternion authoredRotation =
                prefab.transform.rotation;

            if (!oneConnectionAtPositiveX)
            {
                //==================================================
                // If the project convention is changed so that
                // the connection is local -X, reverse it.
                //==================================================

                directionRotation *=
                    Quaternion.Euler(
                        0f,
                        180f,
                        0f
                    );
            }

            return directionRotation *
                   authoredRotation;
        }

        //==================================================
        // Wall Axis Direction
        //==================================================

        private Vector3 GetWallAxisDirection(
            WallData wall)
        {
            //==================================================
            // North / South:
            //
            // Grid X corresponds to Unity X.
            //==================================================

            if (IsHorizontal(wall))
            {
                return Vector3.right;
            }

            //==================================================
            // East / West:
            //
            // Grid Y corresponds to Unity Z.
            //==================================================

            return Vector3.forward;
        }

        //==================================================
        // Horizontal
        //==================================================

        private bool IsHorizontal(
            WallData wall)
        {
            return wall.Direction ==
                       Direction.North ||
                   wall.Direction ==
                       Direction.South;
        }

        //==================================================
        // Start Point
        //==================================================

        private GridPoint GetStartPoint(
            WallData wall)
        {
            CellData cell =
                wall.CellA;

            if (IsHorizontal(wall))
            {
                int y =
                    wall.Direction ==
                        Direction.North
                        ? cell.CellY + 1
                        : cell.CellY;

                return new GridPoint(
                    cell.CellX,
                    y
                );
            }

            int x =
                wall.Direction ==
                    Direction.East
                    ? cell.CellX + 1
                    : cell.CellX;

            return new GridPoint(
                x,
                cell.CellY
            );
        }

        //==================================================
        // End Point
        //==================================================

        private GridPoint GetEndPoint(
            WallData wall)
        {
            CellData cell =
                wall.CellA;

            if (IsHorizontal(wall))
            {
                int y =
                    wall.Direction ==
                        Direction.North
                        ? cell.CellY + 1
                        : cell.CellY;

                return new GridPoint(
                    cell.CellX + 1,
                    y
                );
            }

            int x =
                wall.Direction ==
                    Direction.East
                    ? cell.CellX + 1
                    : cell.CellX;

            return new GridPoint(
                x,
                cell.CellY + 1
            );
        }
    }
}