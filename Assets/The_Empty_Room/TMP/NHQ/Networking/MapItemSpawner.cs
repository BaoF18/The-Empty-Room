using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using TER.Generator;
using TER.Data;

namespace TER.Items.Spawning
{
    public enum SpawnSupport
    {
        Floor = 0,
        AnySurface = 1
    }

    [System.Serializable]
    public class ItemSpawnConfig
    {
        public GameObject itemPrefab;
        [Tooltip("Số lượng tối thiểu sẽ xuất hiện trên toàn map")]
        public int minCount = 1;
        [Tooltip("Số lượng tối đa sẽ xuất hiện trên toàn map")]
        public int maxCount = 3;
        [Tooltip("Tỉ lệ xuất hiện (0-100)")]
        [Range(0f, 100f)] public float spawnChance = 100f;
        [Tooltip("Floor chỉ nhận mặt sàn map. AnySurface nhận cả mặt bàn, ghế, tủ.")]
        public SpawnSupport support = SpawnSupport.Floor;
    }

    public class MapItemSpawner : MonoBehaviour
    {
        const float SurfaceClearance = 0.02f;
        const float WallClearance = 0.3f;
        const float RayStartHeight = 4f;
        const float RayLength = 5f;
        const float MinSurfaceNormalY = 0.7f;
        const float FloorBand = 0.4f;
        const float OverlapSkin = 0.02f;

        static readonly RaycastHit[] RayHits = new RaycastHit[48];
        static readonly Collider[] OverlapHits = new Collider[32];

        [Header("Danh sách Vật phẩm Loot")]
        [SerializeField] private List<ItemSpawnConfig> itemsToSpawn;

        readonly Dictionary<int, LocalFootprint> footprintCache = new Dictionary<int, LocalFootprint>();

        struct SpawnCell
        {
            public Vector3 LocalCenter;
            public bool EastWall;
            public bool WestWall;
            public bool NorthWall;
            public bool SouthWall;
        }

        struct LocalFootprint
        {
            public Vector3 Center;
            public Vector3 Extents;
        }

        struct PlacedFootprint
        {
            public Bounds Bounds;
        }

        public void SpawnItems(WorldGenerator generator, int mapSeed)
        {
            if (generator == null || generator.World == null)
                return;
            if (itemsToSpawn == null || itemsToSpawn.Count == 0)
                return;

            Random.State previousState = Random.state;
            Random.InitState(mapSeed + 9999);

            Transform floorSpace = generator.FloorSpace;
            float cellSize = generator.CellSize;
            List<SpawnCell> cells = GetWalkableCells(generator.World, floorSpace, cellSize, generator.FloorHeight);
            Shuffle(cells);

            bool isNetwork = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            bool isServer = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

            var placed = new List<PlacedFootprint>(cells.Count);
            var spawnedRoots = new List<Transform>(cells.Count);
            int positionIndex = 0;

            // Floor props reserve their tops before coins and cups raycast onto them.
            // Both peers walk this order so the shared Random stream stays aligned.
            SpawnPass(SpawnSupport.Floor, cells, placed, spawnedRoots, floorSpace, cellSize, isNetwork, isServer, ref positionIndex);
            SpawnPass(SpawnSupport.AnySurface, cells, placed, spawnedRoots, floorSpace, cellSize, isNetwork, isServer, ref positionIndex);

            Random.state = previousState;
        }

        void SpawnPass(
            SpawnSupport pass,
            List<SpawnCell> cells,
            List<PlacedFootprint> placed,
            List<Transform> spawnedRoots,
            Transform floorSpace,
            float cellSize,
            bool isNetwork,
            bool isServer,
            ref int positionIndex)
        {
            for (int configIndex = 0; configIndex < itemsToSpawn.Count; configIndex++)
            {
                ItemSpawnConfig config = itemsToSpawn[configIndex];
                if (config == null || config.itemPrefab == null || config.support != pass)
                    continue;

                bool hasNetObj = config.itemPrefab.GetComponent<NetworkObject>() != null;
                bool instantiateLocally = !(isNetwork && hasNetObj && !isServer);
                Transform parent = (isNetwork && hasNetObj) ? null : transform;

                int spawnCount = Random.Range(config.minCount, config.maxCount + 1);
                int spawned = 0;
                LocalFootprint footprint = GetFootprint(config.itemPrefab);
                Vector3 worldScale = ExpectedScale(parent, config.itemPrefab);

                while (spawned < spawnCount && positionIndex < cells.Count)
                {
                    bool accepted = Random.Range(0f, 100f) <= config.spawnChance;
                    if (accepted &&
                        TryReserve(
                            cells[positionIndex],
                            footprint,
                            worldScale,
                            config.support,
                            floorSpace,
                            cellSize,
                            placed,
                            spawnedRoots,
                            out Vector3 spawnPos,
                            out Quaternion spawnRot,
                            out Bounds reserved))
                    {
                        if (instantiateLocally)
                        {
                            GameObject spawnedObj = Instantiate(config.itemPrefab, spawnPos, spawnRot, parent);
                            FitUndersizedBox(spawnedObj, footprint);
                            PrepareDynamicBody(spawnedObj);
                            Physics.SyncTransforms();
                            spawnedRoots.Add(spawnedObj.transform);

                            if (isNetwork && isServer && hasNetObj)
                            {
                                NetworkObject netObj = spawnedObj.GetComponent<NetworkObject>();
                                if (netObj != null)
                                    netObj.Spawn(true);
                            }
                        }

                        placed.Add(new PlacedFootprint { Bounds = reserved });
                        spawned++;
                    }

                    positionIndex++;
                }

                if (spawned < spawnCount)
                {
                    Debug.LogWarning(
                        $"[MapItemSpawner] {config.itemPrefab.name} chỉ đặt được {spawned}/{spawnCount}. Hết ô trống.");
                }
            }
        }

        bool TryReserve(
            SpawnCell cell,
            LocalFootprint footprint,
            Vector3 worldScale,
            SpawnSupport support,
            Transform floorSpace,
            float cellSize,
            List<PlacedFootprint> placed,
            List<Transform> spawnedRoots,
            out Vector3 spawnPos,
            out Quaternion spawnRot,
            out Bounds reserved)
        {
            spawnPos = default;
            reserved = default;

            float yaw = Random.Range(0f, 360f);
            spawnRot = floorSpace.rotation * Quaternion.Euler(0f, yaw, 0f);
            Bounds spun = RotateAroundY(ScaleBounds(footprint, worldScale), yaw);

            if (!TryRandomOffset(cell, spun, cellSize, out float offsetX, out float offsetZ))
                return false;

            Vector3 pivot = floorSpace.TransformPoint(cell.LocalCenter + new Vector3(offsetX, 0f, offsetZ));
            Vector3 sample = pivot + floorSpace.rotation * new Vector3(spun.center.x, 0f, spun.center.z);
            float logicalFloorY = floorSpace.TransformPoint(cell.LocalCenter).y;
            sample.y = logicalFloorY;

            if (!TryFindSupport(sample, support, logicalFloorY, placed, spawnedRoots, out RaycastHit supportHit, out Vector3 supportPoint))
                return false;

            float bottomOffset = (floorSpace.rotation * new Vector3(0f, spun.min.y, 0f)).y;
            pivot.y = supportPoint.y + SurfaceClearance - bottomOffset;
            spawnPos = pivot;
            reserved = WorldAabb(pivot, floorSpace.rotation, spun);

            return !IsBlocked(reserved, supportPoint.y, supportHit.collider, placed, spawnedRoots);
        }

        static Bounds ScaleBounds(LocalFootprint footprint, Vector3 scale)
        {
            return new Bounds(
                Vector3.Scale(scale, footprint.Center),
                Vector3.Scale(Abs(scale), footprint.Extents * 2f));
        }

        static Bounds WorldAabb(Vector3 pivot, Quaternion floorRotation, Bounds local)
        {
            Vector3 center = local.center;
            Vector3 extents = local.extents;
            Bounds world = new Bounds(pivot + floorRotation * center, Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = center + new Vector3(
                    (i & 1) == 0 ? -extents.x : extents.x,
                    (i & 2) == 0 ? -extents.y : extents.y,
                    (i & 4) == 0 ? -extents.z : extents.z);
                world.Encapsulate(pivot + floorRotation * corner);
            }

            return world;
        }

        static bool TryRandomOffset(
            SpawnCell cell,
            Bounds spun,
            float cellSize,
            out float offsetX,
            out float offsetZ)
        {
            offsetX = 0f;
            offsetZ = 0f;

            float halfCell = cellSize * 0.5f;
            float east = cell.EastWall ? WallClearance : 0f;
            float west = cell.WestWall ? WallClearance : 0f;
            float north = cell.NorthWall ? WallClearance : 0f;
            float south = cell.SouthWall ? WallClearance : 0f;

            float minX = -halfCell + west - spun.min.x;
            float maxX = halfCell - east - spun.max.x;
            float minZ = -halfCell + south - spun.min.z;
            float maxZ = halfCell - north - spun.max.z;

            if (maxX - minX < 0.0001f || maxZ - minZ < 0.0001f)
                return false;

            offsetX = Random.Range(minX, maxX);
            offsetZ = Random.Range(minZ, maxZ);
            return true;
        }

        static bool TryFindSupport(
            Vector3 sample,
            SpawnSupport support,
            float logicalFloorY,
            List<PlacedFootprint> placed,
            List<Transform> spawnedRoots,
            out RaycastHit supportHit,
            out Vector3 supportPoint)
        {
            supportHit = default;
            supportPoint = default;

            Vector3 origin = sample + Vector3.up * RayStartHeight;
            int count = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                RayHits,
                RayLength,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            SortHits(count);

            bool foundPhysics = false;
            float physicsDistance = RayLength;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = RayHits[i];
                if (hit.collider == null || hit.normal.y < MinSurfaceNormalY)
                    continue;
                if (IsUnder(hit.collider.transform, spawnedRoots) || IsActor(hit.collider.transform))
                    continue;
                if (support == SpawnSupport.Floor && Mathf.Abs(hit.point.y - logicalFloorY) > FloorBand)
                    continue;

                supportHit = hit;
                supportPoint = hit.point;
                physicsDistance = hit.distance;
                foundPhysics = true;
                break;
            }

            if (support == SpawnSupport.AnySurface &&
                TryRayPlaced(origin, RayLength, placed, out Vector3 placedPoint, out float placedDistance) &&
                (!foundPhysics || placedDistance < physicsDistance))
            {
                supportHit = default;
                supportPoint = placedPoint;
                return true;
            }

            if (foundPhysics)
                return true;

            // Floor tiles in this project only have a tiny collider, so a miss still stands on the logical floor.
            // Walls and furniture are rejected by the overlap test that follows.
            supportHit = default;
            supportPoint = new Vector3(sample.x, logicalFloorY, sample.z);
            return true;
        }

        static bool TryRayPlaced(
            Vector3 origin,
            float distance,
            List<PlacedFootprint> placed,
            out Vector3 point,
            out float hitDistance)
        {
            point = default;
            hitDistance = distance;
            bool found = false;

            for (int i = 0; i < placed.Count; i++)
            {
                Bounds bounds = placed[i].Bounds;
                if (origin.x < bounds.min.x || origin.x > bounds.max.x)
                    continue;
                if (origin.z < bounds.min.z || origin.z > bounds.max.z)
                    continue;

                float top = bounds.max.y;
                if (origin.y < top)
                    continue;

                float traveled = origin.y - top;
                if (traveled > distance || traveled >= hitDistance)
                    continue;

                hitDistance = traveled;
                point = new Vector3(origin.x, top, origin.z);
                found = true;
            }

            return found;
        }

        static bool IsBlocked(
            Bounds reserved,
            float supportY,
            Collider support,
            List<PlacedFootprint> placed,
            List<Transform> spawnedRoots)
        {
            float bottom = supportY + SurfaceClearance + 0.01f;
            float top = reserved.max.y;
            if (top - bottom < 0.01f)
                top = bottom + 0.01f;

            Vector3 center = new Vector3(reserved.center.x, (bottom + top) * 0.5f, reserved.center.z);
            Vector3 halfExtents = new Vector3(
                Mathf.Max(0.01f, reserved.extents.x - OverlapSkin),
                Mathf.Max(0.01f, (top - bottom) * 0.5f),
                Mathf.Max(0.01f, reserved.extents.z - OverlapSkin));

            int count = Physics.OverlapBoxNonAlloc(
                center,
                halfExtents,
                OverlapHits,
                Quaternion.identity,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider hit = OverlapHits[i];
                if (hit == null || hit == support)
                    continue;
                if (IsUnder(hit.transform, spawnedRoots) || IsActor(hit.transform))
                    continue;
                return true;
            }

            Bounds probe = new Bounds(center, halfExtents * 2f);
            for (int i = 0; i < placed.Count; i++)
            {
                if (probe.Intersects(placed[i].Bounds))
                    return true;
            }

            return false;
        }

        static void PrepareDynamicBody(GameObject instance)
        {
            Rigidbody body = instance.GetComponent<Rigidbody>();
            if (body == null)
                body = instance.GetComponentInChildren<Rigidbody>();
            if (body == null)
                return;

            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.useGravity = true;
            body.isKinematic = false;
            body.position = body.transform.position;
            body.rotation = body.transform.rotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        // Chair, cabinet and Sony ship with a ~2cm solid box around a much larger mesh.
        // Server physics only sees that box, so grow the smallest solid box to the reserved mesh bounds.
        static void FitUndersizedBox(GameObject instance, LocalFootprint footprint)
        {
            Vector3 visualSize = footprint.Extents * 2f;
            float visualVolume = visualSize.x * visualSize.y * visualSize.z;
            if (visualVolume <= 0.000001f)
                return;

            Vector3 worldVisual = Vector3.Scale(Abs(instance.transform.lossyScale), footprint.Extents);
            BoxCollider[] boxes = instance.GetComponentsInChildren<BoxCollider>(true);
            BoxCollider best = null;
            float bestVolume = float.MaxValue;
            for (int i = 0; i < boxes.Length; i++)
            {
                BoxCollider box = boxes[i];
                if (box == null || box.isTrigger)
                    continue;

                Vector3 extents = box.bounds.extents;
                bool tiny = extents.x < worldVisual.x * 0.25f
                    && extents.y < worldVisual.y * 0.25f
                    && extents.z < worldVisual.z * 0.25f;
                float volume = extents.x * extents.y * extents.z;
                if (tiny && volume < bestVolume)
                {
                    best = box;
                    bestVolume = volume;
                }
            }

            if (best == null)
                return;

            Transform root = instance.transform;
            if (best.transform == root)
            {
                best.center = footprint.Center;
                best.size = visualSize;
                return;
            }

            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = footprint.Center + new Vector3(
                    (i & 1) == 0 ? -footprint.Extents.x : footprint.Extents.x,
                    (i & 2) == 0 ? -footprint.Extents.y : footprint.Extents.y,
                    (i & 4) == 0 ? -footprint.Extents.z : footprint.Extents.z);
                Vector3 local = best.transform.InverseTransformPoint(root.TransformPoint(corner));
                min = Vector3.Min(min, local);
                max = Vector3.Max(max, local);
            }

            best.center = (min + max) * 0.5f;
            best.size = max - min;
        }

        List<SpawnCell> GetWalkableCells(WorldData world, Transform floorSpace, float cellSize, float floorHeight)
        {
            var cells = new List<SpawnCell>();
            if (world.Floors == null)
                return cells;

            float halfCell = cellSize * 0.5f;
            var floors = new List<FloorData>(world.Floors);
            floors.Sort((a, b) => a.FloorIndex.CompareTo(b.FloorIndex));

            for (int floorIndex = 0; floorIndex < floors.Count; floorIndex++)
            {
                FloorData floor = floors[floorIndex];
                if (floor?.Chunks == null)
                    continue;

                for (int chunkIndex = 0; chunkIndex < floor.Chunks.Count; chunkIndex++)
                {
                    ChunkData chunk = floor.Chunks[chunkIndex];
                    if (chunk?.Grid == null)
                        continue;

                    for (int x = 0; x < chunk.Grid.GridWidth; x++)
                    {
                        for (int y = 0; y < chunk.Grid.GridHeight; y++)
                        {
                            CellData cell = chunk.Grid.GetCell(x, y);
                            if (cell?.Floor == null || !cell.Floor.Walkable || cell.Floor.Prefab == null)
                                continue;

                            Vector3 localCenter = new Vector3(
                                cell.CellX * cellSize + halfCell,
                                floor.FloorIndex * floorHeight,
                                cell.CellY * cellSize + halfCell);

                            if (TER.Combat.BaseSafeZone.IsPositionSafe(floorSpace.TransformPoint(localCenter)))
                                continue;

                            cells.Add(new SpawnCell
                            {
                                LocalCenter = localCenter,
                                EastWall = WallPresent(cell.EastWall),
                                WestWall = WallPresent(cell.WestWall),
                                NorthWall = WallPresent(cell.NorthWall),
                                SouthWall = WallPresent(cell.SouthWall)
                            });
                        }
                    }
                }
            }

            return cells;
        }

        LocalFootprint GetFootprint(GameObject prefab)
        {
            int id = prefab.GetInstanceID();
            if (footprintCache.TryGetValue(id, out LocalFootprint cached))
                return cached;

            Transform root = prefab.transform;
            bool any = false;
            Bounds combined = new Bounds(Vector3.zero, Vector3.zero);

            MeshFilter[] meshes = prefab.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < meshes.Length; i++)
            {
                MeshFilter mesh = meshes[i];
                if (mesh == null || mesh.sharedMesh == null)
                    continue;
                Encapsulate(root, mesh.transform, mesh.sharedMesh.bounds, ref combined, ref any);
            }

            SkinnedMeshRenderer[] skinned = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinned.Length; i++)
            {
                SkinnedMeshRenderer renderer = skinned[i];
                if (renderer == null)
                    continue;
                Encapsulate(root, renderer.transform, renderer.localBounds, ref combined, ref any);
            }

            Collider[] colliders = prefab.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider collider = colliders[i];
                if (collider == null || collider.isTrigger)
                    continue;
                if (!TryColliderBounds(collider, out Bounds local))
                    continue;
                Encapsulate(root, collider.transform, local, ref combined, ref any);
            }

            LocalFootprint footprint = any
                ? new LocalFootprint
                {
                    Center = combined.center,
                    Extents = combined.extents
                }
                : new LocalFootprint
                {
                    Center = new Vector3(0f, 0.1f, 0f),
                    Extents = new Vector3(0.1f, 0.1f, 0.1f)
                };

            footprintCache.Add(id, footprint);
            return footprint;
        }

        static bool TryColliderBounds(Collider collider, out Bounds local)
        {
            switch (collider)
            {
                case BoxCollider box:
                    local = new Bounds(box.center, box.size);
                    return true;
                case SphereCollider sphere:
                    float diameter = sphere.radius * 2f;
                    local = new Bounds(sphere.center, new Vector3(diameter, diameter, diameter));
                    return true;
                case CapsuleCollider capsule:
                    float radius = capsule.radius * 2f;
                    float height = Mathf.Max(capsule.height, radius);
                    Vector3 size = capsule.direction == 0
                        ? new Vector3(height, radius, radius)
                        : capsule.direction == 2
                            ? new Vector3(radius, radius, height)
                            : new Vector3(radius, height, radius);
                    local = new Bounds(capsule.center, size);
                    return true;
                case MeshCollider mesh when mesh.sharedMesh != null:
                    local = mesh.sharedMesh.bounds;
                    return true;
                default:
                    local = default;
                    return false;
            }
        }

        static void Encapsulate(Transform root, Transform space, Bounds local, ref Bounds combined, ref bool any)
        {
            Vector3 center = local.center;
            Vector3 extents = local.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = center + new Vector3(
                    (i & 1) == 0 ? -extents.x : extents.x,
                    (i & 2) == 0 ? -extents.y : extents.y,
                    (i & 4) == 0 ? -extents.z : extents.z);
                Vector3 rooted = root.InverseTransformPoint(space.TransformPoint(corner));
                if (!any)
                {
                    combined = new Bounds(rooted, Vector3.zero);
                    any = true;
                }
                else
                {
                    combined.Encapsulate(rooted);
                }
            }
        }

        static Bounds RotateAroundY(Bounds source, float yaw)
        {
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 center = source.center;
            Vector3 extents = source.extents;
            Bounds spun = new Bounds(rotation * center, Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = center + new Vector3(
                    (i & 1) == 0 ? -extents.x : extents.x,
                    (i & 2) == 0 ? -extents.y : extents.y,
                    (i & 4) == 0 ? -extents.z : extents.z);
                spun.Encapsulate(rotation * corner);
            }

            return spun;
        }

        static Vector3 ExpectedScale(Transform parent, GameObject prefab)
        {
            Vector3 scale = prefab.transform.localScale;
            if (parent == null)
                return scale;
            return Vector3.Scale(parent.lossyScale, scale);
        }

        static Vector3 Abs(Vector3 value)
        {
            return new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        }

        static bool WallPresent(WallData wall)
        {
            return wall != null && wall.Exists;
        }

        static bool IsActor(Transform target)
        {
            while (target != null)
            {
                if (target.CompareTag("Player"))
                    return true;
                target = target.parent;
            }

            return false;
        }

        static bool IsUnder(Transform target, List<Transform> roots)
        {
            for (int i = 0; i < roots.Count; i++)
            {
                Transform root = roots[i];
                if (root == null)
                    continue;
                if (target == root || target.IsChildOf(root))
                    return true;
            }

            return false;
        }

        static void SortHits(int count)
        {
            for (int i = 1; i < count; i++)
            {
                RaycastHit key = RayHits[i];
                int j = i - 1;
                while (j >= 0 && RayHits[j].distance > key.distance)
                {
                    RayHits[j + 1] = RayHits[j];
                    j--;
                }

                RayHits[j + 1] = key;
            }
        }

        static void Shuffle(List<SpawnCell> cells)
        {
            for (int i = 0; i < cells.Count; i++)
            {
                SpawnCell temp = cells[i];
                int randomIndex = Random.Range(i, cells.Count);
                cells[i] = cells[randomIndex];
                cells[randomIndex] = temp;
            }
        }
    }
}
