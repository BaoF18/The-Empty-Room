using TER.Data;
using UnityEngine;

namespace TER.Builder
{
    /// <summary>
    /// Builds every wall in a GridData.
    /// This class only visualizes WallData.
    /// </summary>
    public class WallBuilder : MonoBehaviour
    {
        [Header("Cell")]
        [SerializeField]
        private float cellSize = 5f;

        [Header("Wall")]
        [SerializeField]
        private float wallHeight = 3f;

        [SerializeField]
        private float wallThickness = 0.2f;

        public void Build(GridData grid)
        {
            if (grid == null)
            {
                Debug.LogError("Grid is null.");
                return;
            }

            foreach (WallData wall in grid.Walls)
            {
                BuildWall(wall);
            }
        }

        private void BuildWall(WallData wall)
        {
            //Check wall Definition, wall Prefab, status Exits return if null
            if (wall.Definition == null)
            {
                Debug.LogWarning("Wall has no Definition");
                return;
            }

            if (wall.Definition.Prefab == null)
            {
                Debug.LogWarning("Wall prefab missing");
                return;
            }
            if (!wall.Exists)
            {
                return;
            }


            GameObject wallObject = Instantiate(wall.Definition.Prefab, transform);


            wallObject.name = $"Wall_{wall.Direction}_{wall.CellA.CellX}_{wall.CellA.CellY}";

            wallObject.transform.SetParent(transform);

            SetupTransform(wallObject.transform, wall);
        }

        private void SetupTransform(Transform t, WallData wall)
        {
            Vector3 position = Vector3.zero;
            Quaternion rotation = Quaternion.identity;

            Vector3 center = new Vector3(wall.CellA.CellX * cellSize, 0f, wall.CellA.CellY * cellSize);

            switch (wall.Direction)
            {
                case Direction.North:

                    position = center + new Vector3(0, 0, cellSize * 0.5f);
                    rotation = Quaternion.identity;
                    
                    break;

                case Direction.South:

                    position = center - new Vector3(0, 0, cellSize * 0.5f);
                    rotation = Quaternion.Euler(0f, 180f, 0f);

                    break;

                case Direction.East:

                    position = center + new Vector3(cellSize * 0.5f, 0, 0);
                    rotation = Quaternion.Euler(0f, 90f, 0f);

                    break;

                case Direction.West:

                    position = center - new Vector3(cellSize * 0.5f, 0, 0);
                    rotation = Quaternion.Euler(0f, -90f, 0f);

                    break;
            }

            t.localPosition = position;
            t.localRotation = rotation * wall.Definition.Prefab.transform.localRotation;
            t.localScale = wall.Definition.Prefab.transform.localScale;
        }
    }
}