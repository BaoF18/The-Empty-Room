using System.Collections.Generic;
using TER.Generator;
using UnityEngine;

namespace TER.Culling
{
    /// <summary>
    /// Spatial sub-chunk camera culling (distance + frustum) for runtime-generated maps.
    /// Toggles only Renderer.enabled and Light.enabled so Colliders, NavMesh, AI, and Netcode stay intact.
    /// </summary>
    public class ProceduralCameraCulling : MonoBehaviour
    {
        private sealed class CullingBucket
        {
            public Bounds RenderBounds;
            public Bounds PaddedRenderBounds;
            public Bounds LightBounds;
            public Bounds PaddedLightBounds;
            public Renderer[] Renderers;
            public Light[] Lights;
            public bool IsRenderVisible;
            public bool IsLightVisible;
        }

        private sealed class BucketBuilder
        {
            public readonly List<Renderer> Renderers = new List<Renderer>();
            public readonly List<Light> Lights = new List<Light>();
            public Bounds RenderBounds;
            public bool HasRenderBounds;
            public Bounds LightBounds;
            public bool HasLightBounds;

            public void AddRenderer(Renderer renderer)
            {
                Renderers.Add(renderer);

                if (!HasRenderBounds)
                {
                    RenderBounds = renderer.bounds;
                    HasRenderBounds = true;
                }
                else
                {
                    RenderBounds.Encapsulate(renderer.bounds);
                }
            }

            public void AddLight(Light lightComponent)
            {
                Lights.Add(lightComponent);

                float diameter = Mathf.Max(1f, lightComponent.range * 2f);
                Bounds influence = new Bounds(
                    lightComponent.transform.position,
                    new Vector3(diameter, diameter, diameter));

                if (!HasLightBounds)
                {
                    LightBounds = influence;
                    HasLightBounds = true;
                }
                else
                {
                    LightBounds.Encapsulate(influence);
                }
            }
        }

        [Header("References")]
        [Tooltip("Optional. Automatically resolved from this GameObject or the scene if left empty.")]
        [SerializeField] private WorldGenerator worldGenerator;

        [Tooltip("Optional. Automatically tracks Camera.main (including late-spawned multiplayer cameras) if left empty.")]
        [SerializeField] private Camera targetCamera;

        [Header("Scope")]
        [SerializeField] private bool cullFloors = true;
        [SerializeField] private bool cullWalls = true;
        [SerializeField] private bool cullCeilings = true;
        [SerializeField] private bool cullStoryRooms = true;
        [SerializeField] private bool cullLights = true;

        [Tooltip("Objects on these layers will never be culled.")]
        [SerializeField] private LayerMask excludedLayers;

        [Header("Spatial Buckets")]
        [Tooltip("World-space XZ size of each culling bucket in meters (e.g. 20m = 4x4 cells of 5m).")]
        [Min(5f)]
        [SerializeField] private float bucketSize = 20f;

        [Header("Culling Distances")]
        [Tooltip("Maximum distance from the camera to render map and story room meshes.")]
        [Min(5f)]
        [SerializeField] private float renderDistance = 50f;

        [Tooltip("Maximum distance from the camera to keep realtime lights enabled.")]
        [Min(5f)]
        [SerializeField] private float lightDistance = 35f;

        [Tooltip("Buckets within this radius around the camera always stay visible to prevent pop-in during fast turns.")]
        [Min(0f)]
        [SerializeField] private float alwaysVisibleRadius = 15f;

        [Tooltip("Extra bounds padding (meters) for frustum checks to prevent edge pop-in and shadow cutoffs.")]
        [Min(0f)]
        [SerializeField] private float frustumPadding = 2.5f;

        [Header("Update Thresholds")]
        [Tooltip("Minimum camera movement (meters) before re-evaluating buckets.")]
        [Min(0f)]
        [SerializeField] private float cameraMoveThreshold = 0.15f;

        [Tooltip("Minimum camera rotation (degrees) before re-evaluating buckets.")]
        [Min(0f)]
        [SerializeField] private float cameraRotateThreshold = 1f;

        [Header("Debug")]
        [SerializeField] private bool drawDebugGizmos = true;

        private readonly Plane[] frustumPlanes = new Plane[6];
        private CullingBucket[] buckets = System.Array.Empty<CullingBucket>();
        private Camera resolvedCamera;
        private Camera lastEvaluatedCamera;
        private Vector3 lastCameraPosition;
        private Quaternion lastCameraRotation;
        private float lastCameraFov;
        private float nextCameraSearchTime;
        private bool isIndexed;
        private bool hasEvaluatedOnce;

        public int TotalBucketCount => buckets.Length;
        public int VisibleBucketCount { get; private set; }
        public int VisibleRendererCount { get; private set; }
        public int VisibleLightCount { get; private set; }

        private void OnEnable()
        {
            WorldGenerator.Generated += HandleWorldGenerated;

            if (isIndexed)
            {
                hasEvaluatedOnce = false;
            }
        }

        private void Start()
        {
            if (worldGenerator == null)
            {
                worldGenerator = GetComponent<WorldGenerator>();
                if (worldGenerator == null)
                {
                    worldGenerator = FindFirstObjectByType<WorldGenerator>();
                }
            }

            if (worldGenerator != null && worldGenerator.IsReady && !isIndexed)
            {
                RebuildIndex();
            }
        }

        private void OnDisable()
        {
            WorldGenerator.Generated -= HandleWorldGenerated;
            RestoreAllVisibility();
        }

        private void OnDestroy()
        {
            WorldGenerator.Generated -= HandleWorldGenerated;
        }

        private void LateUpdate()
        {
            if (!isIndexed || buckets.Length == 0)
            {
                return;
            }

            Camera cam = ResolveActiveCamera();
            if (cam == null)
            {
                return;
            }

            if (!ShouldEvaluate(cam))
            {
                return;
            }

            EvaluateBuckets(cam);
        }

        private void HandleWorldGenerated(WorldGenerator generator)
        {
            if (generator == null)
            {
                return;
            }

            if (worldGenerator != null && worldGenerator != generator)
            {
                return;
            }

            worldGenerator = generator;
            RebuildIndex();
        }

        /// <summary>
        /// Scans generated map roots and groups active Renderers and Lights into spatial buckets.
        /// Call again if map geometry is regenerated at runtime.
        /// </summary>
        [ContextMenu("Rebuild Culling Index")]
        public void RebuildIndex()
        {
            RestoreAllVisibility();

            if (worldGenerator == null)
            {
                worldGenerator = GetComponent<WorldGenerator>();
                if (worldGenerator == null)
                {
                    worldGenerator = FindFirstObjectByType<WorldGenerator>();
                }
            }

            if (worldGenerator == null)
            {
                isIndexed = false;
                buckets = System.Array.Empty<CullingBucket>();
                return;
            }

            float safeBucketSize = Mathf.Max(5f, bucketSize);
            Dictionary<Vector2Int, BucketBuilder> builderMap = new Dictionary<Vector2Int, BucketBuilder>();
            HashSet<int> visitedRenderers = new HashSet<int>();
            HashSet<int> visitedLights = new HashSet<int>();

            if (cullFloors)
            {
                CollectFromRoot(worldGenerator.FloorRoot, safeBucketSize, builderMap, visitedRenderers, visitedLights);
            }

            if (cullWalls)
            {
                CollectFromRoot(worldGenerator.WallRoot, safeBucketSize, builderMap, visitedRenderers, visitedLights);
            }

            if (cullCeilings)
            {
                CollectFromRoot(worldGenerator.CeilingRoot, safeBucketSize, builderMap, visitedRenderers, visitedLights);
            }

            if (cullStoryRooms)
            {
                CollectFromRoot(worldGenerator.StoryRoomRoot, safeBucketSize, builderMap, visitedRenderers, visitedLights);
            }

            Vector3 paddingExtents = new Vector3(frustumPadding, frustumPadding, frustumPadding);
            buckets = new CullingBucket[builderMap.Count];
            int index = 0;

            foreach (BucketBuilder builder in builderMap.Values)
            {
                Bounds paddedRender = builder.RenderBounds;
                paddedRender.Expand(paddingExtents * 2f);

                Bounds paddedLight = builder.LightBounds;
                paddedLight.Expand(paddingExtents * 2f);

                buckets[index++] = new CullingBucket
                {
                    RenderBounds = builder.RenderBounds,
                    PaddedRenderBounds = paddedRender,
                    LightBounds = builder.LightBounds,
                    PaddedLightBounds = paddedLight,
                    Renderers = builder.Renderers.ToArray(),
                    Lights = builder.Lights.ToArray(),
                    IsRenderVisible = true,
                    IsLightVisible = true
                };
            }

            isIndexed = true;
            hasEvaluatedOnce = false;

            Camera cam = ResolveActiveCamera();
            if (cam != null)
            {
                EvaluateBuckets(cam);
            }
        }

        /// <summary>
        /// Re-enables all indexed Renderers and Lights. Useful when disabling culling for Profiler comparison.
        /// </summary>
        public void RestoreAllVisibility()
        {
            if (buckets == null || buckets.Length == 0)
            {
                return;
            }

            int totalRenderers = 0;
            int totalLights = 0;

            for (int i = 0; i < buckets.Length; i++)
            {
                CullingBucket bucket = buckets[i];

                if (bucket.Renderers != null)
                {
                    SetRenderersEnabled(bucket.Renderers, true);
                    totalRenderers += bucket.Renderers.Length;
                }

                if (bucket.Lights != null)
                {
                    SetLightsEnabled(bucket.Lights, true);
                    totalLights += bucket.Lights.Length;
                }

                bucket.IsRenderVisible = true;
                bucket.IsLightVisible = true;
            }

            VisibleBucketCount = buckets.Length;
            VisibleRendererCount = totalRenderers;
            VisibleLightCount = totalLights;
            hasEvaluatedOnce = false;
        }

        private void CollectFromRoot(
            Transform root,
            float safeBucketSize,
            Dictionary<Vector2Int, BucketBuilder> builderMap,
            HashSet<int> visitedRenderers,
            HashSet<int> visitedLights)
        {
            if (root == null)
            {
                return;
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.enabled)
                {
                    continue;
                }

                if (r is ParticleSystemRenderer || r is TrailRenderer)
                {
                    continue;
                }

                if (IsLayerExcluded(r.gameObject.layer))
                {
                    continue;
                }

                if (!visitedRenderers.Add(r.GetInstanceID()))
                {
                    continue;
                }

                Vector2Int key = GetBucketKey(r.bounds.center, safeBucketSize);
                BucketBuilder builder = GetOrCreateBuilder(builderMap, key);
                builder.AddRenderer(r);
            }

            if (!cullLights)
            {
                return;
            }

            Light[] lights = root.GetComponentsInChildren<Light>(false);
            for (int i = 0; i < lights.Length; i++)
            {
                Light l = lights[i];
                if (l == null || !l.enabled || l.type == LightType.Directional)
                {
                    continue;
                }

                if (IsLayerExcluded(l.gameObject.layer))
                {
                    continue;
                }

                if (!visitedLights.Add(l.GetInstanceID()))
                {
                    continue;
                }

                Vector2Int key = GetBucketKey(l.transform.position, safeBucketSize);
                BucketBuilder builder = GetOrCreateBuilder(builderMap, key);
                builder.AddLight(l);
            }
        }

        private bool IsLayerExcluded(int layer)
        {
            return (excludedLayers.value & (1 << layer)) != 0;
        }

        private static Vector2Int GetBucketKey(Vector3 worldPosition, float safeBucketSize)
        {
            return new Vector2Int(
                Mathf.FloorToInt(worldPosition.x / safeBucketSize),
                Mathf.FloorToInt(worldPosition.z / safeBucketSize));
        }

        private static BucketBuilder GetOrCreateBuilder(
            Dictionary<Vector2Int, BucketBuilder> builderMap,
            Vector2Int key)
        {
            if (!builderMap.TryGetValue(key, out BucketBuilder builder))
            {
                builder = new BucketBuilder();
                builderMap.Add(key, builder);
            }

            return builder;
        }

        private Camera ResolveActiveCamera()
        {
            if (targetCamera != null && targetCamera.isActiveAndEnabled)
            {
                return targetCamera;
            }

            if (resolvedCamera != null && resolvedCamera.isActiveAndEnabled)
            {
                return resolvedCamera;
            }

            Camera mainCam = Camera.main;
            if (mainCam != null && mainCam.isActiveAndEnabled)
            {
                resolvedCamera = mainCam;
                return resolvedCamera;
            }

            if (Time.unscaledTime < nextCameraSearchTime)
            {
                return null;
            }

            nextCameraSearchTime = Time.unscaledTime + 0.5f;
            Camera[] allCameras = Camera.allCameras;
            for (int i = 0; i < allCameras.Length; i++)
            {
                Camera candidate = allCameras[i];
                if (candidate != null && candidate.isActiveAndEnabled && candidate.targetTexture == null)
                {
                    resolvedCamera = candidate;
                    return resolvedCamera;
                }
            }

            return null;
        }

        private bool ShouldEvaluate(Camera cam)
        {
            if (!hasEvaluatedOnce || cam != lastEvaluatedCamera)
            {
                return true;
            }

            Transform camTransform = cam.transform;
            Vector3 currentPos = camTransform.position;
            Quaternion currentRot = camTransform.rotation;

            float moveThresholdSq = cameraMoveThreshold * cameraMoveThreshold;
            if ((currentPos - lastCameraPosition).sqrMagnitude >= moveThresholdSq)
            {
                return true;
            }

            if (Quaternion.Angle(currentRot, lastCameraRotation) >= cameraRotateThreshold)
            {
                return true;
            }

            if (!Mathf.Approximately(cam.fieldOfView, lastCameraFov))
            {
                return true;
            }

            return false;
        }

        private void EvaluateBuckets(Camera cam)
        {
            Transform camTransform = cam.transform;
            Vector3 camPos = camTransform.position;

            lastEvaluatedCamera = cam;
            lastCameraPosition = camPos;
            lastCameraRotation = camTransform.rotation;
            lastCameraFov = cam.fieldOfView;
            hasEvaluatedOnce = true;

            GeometryUtility.CalculateFrustumPlanes(cam, frustumPlanes);

            float renderDistSq = renderDistance * renderDistance;
            float lightDistSq = lightDistance * lightDistance;
            float alwaysVisibleSq = alwaysVisibleRadius * alwaysVisibleRadius;

            int visibleBuckets = 0;
            int visibleRenderers = 0;
            int visibleLights = 0;

            for (int i = 0; i < buckets.Length; i++)
            {
                CullingBucket bucket = buckets[i];
                bool anyVisible = false;

                if (bucket.Renderers.Length > 0)
                {
                    float distSq = bucket.RenderBounds.SqrDistance(camPos);
                    bool shouldRender =
                        distSq <= alwaysVisibleSq ||
                        (distSq <= renderDistSq && GeometryUtility.TestPlanesAABB(frustumPlanes, bucket.PaddedRenderBounds));

                    if (shouldRender != bucket.IsRenderVisible)
                    {
                        SetRenderersEnabled(bucket.Renderers, shouldRender);
                        bucket.IsRenderVisible = shouldRender;
                    }

                    if (shouldRender)
                    {
                        anyVisible = true;
                        visibleRenderers += bucket.Renderers.Length;
                    }
                }

                if (bucket.Lights.Length > 0)
                {
                    float distSq = bucket.LightBounds.SqrDistance(camPos);
                    bool shouldEnableLights =
                        distSq <= alwaysVisibleSq ||
                        (distSq <= lightDistSq && GeometryUtility.TestPlanesAABB(frustumPlanes, bucket.PaddedLightBounds));

                    if (shouldEnableLights != bucket.IsLightVisible)
                    {
                        SetLightsEnabled(bucket.Lights, shouldEnableLights);
                        bucket.IsLightVisible = shouldEnableLights;
                    }

                    if (shouldEnableLights)
                    {
                        anyVisible = true;
                        visibleLights += bucket.Lights.Length;
                    }
                }

                if (anyVisible)
                {
                    visibleBuckets++;
                }
            }

            VisibleBucketCount = visibleBuckets;
            VisibleRendererCount = visibleRenderers;
            VisibleLightCount = visibleLights;
        }

        private static void SetRenderersEnabled(Renderer[] renderers, bool enabled)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r != null)
                {
                    r.enabled = enabled;
                }
            }
        }

        private static void SetLightsEnabled(Light[] lights, bool enabled)
        {
            for (int i = 0; i < lights.Length; i++)
            {
                Light l = lights[i];
                if (l != null)
                {
                    l.enabled = enabled;
                }
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (!drawDebugGizmos || buckets == null || buckets.Length == 0)
            {
                return;
            }

            for (int i = 0; i < buckets.Length; i++)
            {
                CullingBucket bucket = buckets[i];
                if (bucket.Renderers.Length == 0)
                {
                    continue;
                }

                Gizmos.color = bucket.IsRenderVisible
                    ? new Color(0.2f, 0.9f, 0.3f, 0.45f)
                    : new Color(0.95f, 0.25f, 0.2f, 0.25f);

                Gizmos.DrawWireCube(bucket.RenderBounds.center, bucket.RenderBounds.size);
            }
        }
#endif
    }
}
