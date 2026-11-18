using TER.Data;
using TER.Player.Core;
using UnityEngine;

namespace TER.Generator
{
    public class PlayerMapPlacement : MonoBehaviour
    {
        [SerializeField]
        [Min(0f)]
        [Tooltip("Player thấp hơn mặt sàn bao nhiêu mét thì bị kéo lên.")]
        private float fallClearance = 2f;

        [SerializeField]
        [Tooltip("Bật thì lần kéo lên dùng đúng tọa độ Fixed Return Point.")]
        private bool useFixedReturnPoint;

        [SerializeField]
        [Tooltip("Tọa độ world của transform player khi bị kéo lên.")]
        private Vector3 fixedReturnPoint;

        private const float SpawnClearance = 0.5f;

        private GameObject player;
        private WorldData world;
        private float cellSize;
        private float floorHeight;
        private Transform surfaceSpace;
        private bool watching;
        private float nextFallRecoverTime;

        public void Begin(
            GameObject playerObject,
            WorldData worldData,
            float worldCellSize,
            float worldFloorHeight,
            Transform floorSurfaceSpace)
        {
            player = playerObject;
            world = worldData;
            cellSize = worldCellSize;
            floorHeight = worldFloorHeight;
            surfaceSpace = floorSurfaceSpace;
            watching = player != null;

            if (!watching)
                return;

            CharacterController cc = player.GetComponent<CharacterController>();
            PlayerMovementController movement = player.GetComponent<PlayerMovementController>();
            Vector3 currentPosition = player.transform.position;

            if (FloorStillThere(currentPosition, player))
            {
                if (movement != null)
                {
                    movement.ClearFallVelocity();
                    movement.RememberSafePosition(currentPosition);
                }

                Debug.Log($"<color=green>[WORLD GEN] Player đã có sàn tại {currentPosition}, giữ nguyên.</color>");
                return;
            }

            if (TryFindStandPosition(currentPosition, cc, out Vector3 stand))
            {
                TeleportPlayer(player, cc, stand);
                if (movement != null)
                {
                    movement.ClearFallVelocity();
                    movement.RememberSafePosition(stand);
                }

                Debug.Log($"<color=green>[WORLD GEN] Player không có chỗ đứng, đặt lên sàn gần nhất tại {stand}.</color>");
            }
        }

        private void Update()
        {
            if (!watching || player == null || !player.activeInHierarchy)
                return;

            if (Time.time < nextFallRecoverTime)
                return;

            if (player.transform.position.y >= LowestFloorY() - fallClearance)
                return;

            RecoverFallenPlayer();
        }

        private void RecoverFallenPlayer()
        {
            CharacterController cc = player.GetComponent<CharacterController>();
            PlayerMovementController movement = player.GetComponent<PlayerMovementController>();

            Vector3 destination;
            bool restoredSafeSpot = false;

            if (useFixedReturnPoint)
            {
                destination = fixedReturnPoint;
            }
            else if (movement != null &&
                movement.HasLastSafePosition &&
                FloorStillThere(movement.LastSafePosition, player))
            {
                destination = movement.LastSafePosition;
                restoredSafeSpot = true;
            }
            else if (!TryFindStandPosition(player.transform.position, cc, out destination))
            {
                return;
            }

            if (!useFixedReturnPoint && destination.y < LowestFloorY() - fallClearance)
                return;

            TeleportPlayer(player, cc, destination);
            if (movement != null)
            {
                movement.ClearFallVelocity();
                movement.RememberSafePosition(destination);
            }

            nextFallRecoverTime = Time.time + 0.5f;
            string pullBackReason = useFixedReturnPoint
                ? "tọa độ cố định"
                : restoredSafeSpot
                    ? "chỗ đứng cuối"
                    : "ô sàn gần nhất";
            Debug.Log($"[WORLD GEN] Player rơi dưới map, đưa về {pullBackReason} {destination}.");
        }

        private static void TeleportPlayer(GameObject target, CharacterController cc, Vector3 worldPosition)
        {
            if (cc != null)
                cc.enabled = false;

            target.transform.position = worldPosition;

            if (cc != null)
                cc.enabled = true;
        }

        private static bool FloorStillThere(Vector3 standPosition, GameObject target)
        {
            Vector3 origin = standPosition + Vector3.up * 1.25f;
            RaycastHit[] hits = Physics.RaycastAll(
                origin,
                Vector3.down,
                3f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null)
                    continue;

                if (target != null && hits[i].collider.transform.IsChildOf(target.transform))
                    continue;

                return true;
            }

            return false;
        }

        private float LowestFloorY()
        {
            if (surfaceSpace != null)
                return surfaceSpace.position.y;

            return transform.position.y;
        }

        private bool TryFindStandPosition(Vector3 near, CharacterController cc, out Vector3 stand)
        {
            stand = near;

            if (world == null || cellSize <= 0f)
                return false;

            float bestDistance = float.MaxValue;
            Vector3 bestSurface = near;
            bool found = false;

            foreach (FloorData floor in world.Floors)
            {
                foreach (ChunkData chunk in floor.Chunks)
                {
                    GridData grid = chunk.Grid;
                    if (grid == null)
                        continue;

                    for (int y = 0; y < grid.GridHeight; y++)
                    {
                        for (int x = 0; x < grid.GridWidth; x++)
                        {
                            CellData cell = grid.GetCell(x, y);
                            if (!HasStandingFloor(cell))
                                continue;

                            Vector3 surface = CellSurfaceWorld(floor, cell);
                            float dx = surface.x - near.x;
                            float dz = surface.z - near.z;
                            float distance = dx * dx + dz * dz;
                            if (distance >= bestDistance)
                                continue;

                            bestDistance = distance;
                            bestSurface = surface;
                            found = true;
                        }
                    }
                }
            }

            if (!found)
                return false;

            stand = ToStandPosition(bestSurface, cc);
            return true;
        }

        private static bool HasStandingFloor(CellData cell)
        {
            return cell != null &&
                   cell.Floor != null &&
                   cell.Floor.Walkable &&
                   cell.Floor.Prefab != null;
        }

        private Vector3 CellSurfaceWorld(FloorData floor, CellData cell)
        {
            float halfCell = cellSize * 0.5f;
            Vector3 local = new Vector3(
                cell.CellX * cellSize + halfCell,
                floor.FloorIndex * floorHeight,
                cell.CellY * cellSize + halfCell
            );

            if (surfaceSpace != null)
                return surfaceSpace.TransformPoint(local);

            return transform.TransformPoint(local);
        }

        private static Vector3 ToStandPosition(Vector3 surface, CharacterController cc)
        {
            float feetOffset = 0f;
            if (cc != null)
                feetOffset = cc.center.y - cc.height * 0.5f;

            return new Vector3(
                surface.x,
                surface.y + SpawnClearance - feetOffset,
                surface.z
            );
        }
    }
}
