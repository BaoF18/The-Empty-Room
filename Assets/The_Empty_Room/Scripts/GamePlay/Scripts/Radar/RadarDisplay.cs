using System.Collections.Generic;
using TER.Generator;
using TER.Player.Core;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Radar
{
    public class RadarDisplay : MonoBehaviour
    {
        private const string RadarShaderResourcePath = "Radar/RadarMapUI";
        private const string RadarShaderName = "TER/UI/RadarMap";

        private static readonly int FloorColorId = Shader.PropertyToID("_FloorColor");
        private static readonly int StoryFloorColorId = Shader.PropertyToID("_StoryFloorColor");
        private static readonly int WallColorId = Shader.PropertyToID("_WallColor");
        private static readonly int WallGlowColorId = Shader.PropertyToID("_WallGlowColor");
        private static readonly int SweepColorId = Shader.PropertyToID("_SweepColor");
        private static readonly int FovColorId = Shader.PropertyToID("_FovColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int PlayerParamsId = Shader.PropertyToID("_PlayerParams");
        private static readonly int MapBoundsId = Shader.PropertyToID("_MapBounds");
        private static readonly int VisualParamsId = Shader.PropertyToID("_VisualParams");
        private static readonly int OverlayParamsId = Shader.PropertyToID("_OverlayParams");

        [Header("References")]
        [SerializeField] private Transform player;
        [Tooltip("Kéo Image/RectTransform vòng radar. Để trống thì Play sẽ tự tạo.")]
        [SerializeField] private RectTransform mapRoot;

        [Header("World")]
        [SerializeField] private float range = 40f;

        [Header("Dots")]
        [SerializeField] private float dotSize = 14f;
        [SerializeField] private float playerDotSize = 10f;
        [SerializeField] private Color itemColor = new Color(0.35f, 0.9f, 0.45f);
        [SerializeField] private Color storyColor = new Color(0.95f, 0.85f, 0.3f);
        [SerializeField] private Color keyColor = new Color(0.95f, 0.55f, 0.2f);
        [SerializeField] private Color playerColor = new Color(0.95f, 0.95f, 1f);

        [Header("Icons (trống = chấm tròn)")]
        [SerializeField] private Sprite itemIcon;
        [SerializeField] private Sprite storyIcon;
        [SerializeField] private Sprite keyIcon;
        [SerializeField] private Sprite playerIcon;
        [SerializeField] private Sprite offscreenArrowIcon;

        [Header("Auto map (chỉ khi Map Root trống)")]
        [SerializeField] private bool createMapIfMissing = true;
        [SerializeField] private Vector2 autoMapAnchor = new Vector2(0.5f, 0.52f);
        [SerializeField] private Vector2 autoMapSize = new Vector2(280f, 280f);
        [SerializeField] private Vector2 autoMapPosition = Vector2.zero;
        [SerializeField] private Color mapBackground = new Color(0.03f, 0.09f, 0.14f, 0.92f);

        [Header("Generated map")]
        [SerializeField] private Color floorColor = new Color(0.07f, 0.34f, 0.48f, 0.24f);
        [SerializeField] private Color storyFloorColor = new Color(0.14f, 0.56f, 0.68f, 0.34f);
        [SerializeField] private Color wallColor = new Color(0.48f, 0.92f, 1f, 0.95f);
        [SerializeField] private Color wallGlowColor = new Color(0.15f, 0.72f, 1f, 0.45f);
        [SerializeField] private float wallThickness = 0.35f;

        [Header("Radar visuals")]
        [SerializeField] private Color sweepColor = new Color(0.35f, 0.88f, 1f, 0.30f);
        [SerializeField] private Color fovColor = new Color(0.45f, 0.92f, 1f, 0.16f);
        [SerializeField] private Color rimColor = new Color(0.35f, 0.85f, 1f, 0.45f);
        [SerializeField, Range(0.2f, 0.95f)] private float edgeFadeStart = 0.72f;
        [SerializeField, Min(0f)] private float sweepSpeed = 0.28f;
        [SerializeField, Range(0f, 2f)] private float wallSweepBoost = 0.65f;
        [SerializeField, Range(0f, 0.4f)] private float scanlineStrength = 0.07f;
        [SerializeField, Range(0f, 120f)] private float fovAngle = 60f;
        [SerializeField, Range(0.05f, 0.8f)] private float fovRadiusRatio = 0.34f;

        [Header("Floor filtering")]
        [SerializeField] private bool filterPingsByFloor = true;
        [SerializeField] private float maxVerticalDistance = 3f;

        [Header("Hold requirement")]
        [SerializeField] private string requiredItemId = RadarHoldGate.DefaultItemId;
        [SerializeField] private bool requireHeldItem = true;

        private static Sprite sharedCircleSprite;
        private static Sprite sharedArrowSprite;
        private static Texture2D sharedEmptyTexture;
        private static Shader cachedRadarShader;

        private readonly List<Image> dots = new List<Image>();
        private Image playerDot;
        private RectTransform contentRoot;
        private RawImage mapSurface;
        private Material mapMaterial;
        private WorldGenerator worldSource;
        private RadarBakedFloorMap activeBakedFloor;
        private int activeFloorIndex = int.MinValue;
        private float bakedWallThickness = -1f;
        private float lastSurfaceRadius = -1f;
        private bool shaderMissingLogged;

        public RectTransform MapRoot => mapRoot;

        private void Awake()
        {
            ResolvePlayer();
            EnsureMap();
        }

        private void OnEnable()
        {
            WorldGenerator.Generated -= HandleWorldGenerated;
            WorldGenerator.Generated += HandleWorldGenerated;
            if (worldSource == null)
            {
                WorldGenerator existing = FindFirstObjectByType<WorldGenerator>();
                if (existing != null && existing.IsReady)
                    HandleWorldGenerated(existing);
            }
        }

        private void OnDisable()
        {
            WorldGenerator.Generated -= HandleWorldGenerated;
        }

        private void OnDestroy()
        {
            if (mapMaterial != null)
            {
                Destroy(mapMaterial);
                mapMaterial = null;
            }
        }

        private void HandleWorldGenerated(WorldGenerator generator)
        {
            worldSource = generator;
            activeFloorIndex = int.MinValue;
            activeBakedFloor = null;
        }

        [ContextMenu("Create Radar Map")]
        public void CreateRadarMapInEditor()
        {
            if (mapRoot != null)
            {
                Debug.Log("RadarDisplay: Map Root đã có, không tạo mới.");
                return;
            }

            mapRoot = BuildMap();
        }

        private void LateUpdate()
        {
            if (!isActiveAndEnabled)
                return;

            ResolvePlayer();

            if (requireHeldItem && !RadarHoldGate.IsHoldingRadar(this, requiredItemId))
            {
                if (mapRoot != null && mapRoot.gameObject.activeSelf)
                    mapRoot.gameObject.SetActive(false);
                return;
            }

            if (mapRoot != null && !mapRoot.gameObject.activeSelf)
                mapRoot.gameObject.SetActive(true);

            if (player == null || mapRoot == null)
                return;

            EnsureContentRoot();
            UpdateContentScale();

            float mapRadius = GetMapRadius();
            float clampedRange = Mathf.Max(0.01f, range);
            float scale = mapRadius / clampedRange;
            Vector3 playerPos = player.position;
            float playerYaw = player.eulerAngles.y;
            Quaternion inverseYaw = Quaternion.Euler(0f, -playerYaw, 0f);

            RefreshBakedFloor(playerPos);
            UpdateMapSurface(playerPos, playerYaw, mapRadius, clampedRange);

            IReadOnlyList<RadarPing> pings = RadarRegistry.Pings;
            EnsureDotCount(pings.Count);

            int used = 0;
            for (int i = 0; i < pings.Count; i++)
            {
                RadarPing ping = pings[i];
                if (ping == null)
                    continue;

                Vector3 pingPos = ping.WorldPosition;
                if (!IsOnPlayerFloor(pingPos, playerPos))
                    continue;

                Vector3 local = inverseYaw * (pingPos - playerPos);
                Vector2 radar = new Vector2(local.x, local.z);
                bool outside = radar.magnitude > clampedRange;
                if (outside && !ping.PinWhenOffscreen)
                    continue;

                float size = ping.IconSize > 0.01f ? ping.IconSize : dotSize;
                Vector2 anchored;
                float spin = 0f;
                if (outside)
                {
                    Vector2 direction = radar.sqrMagnitude > 0.0001f ? radar.normalized : Vector2.up;
                    float rim = Mathf.Max(0f, mapRadius - size * 0.5f);
                    anchored = direction * rim;
                    spin = -Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg;
                }
                else
                {
                    anchored = radar * scale;
                }

                Image dot = dots[used];
                if (!dot.gameObject.activeSelf)
                    dot.gameObject.SetActive(true);
                dot.rectTransform.anchoredPosition = anchored;
                dot.rectTransform.sizeDelta = new Vector2(size, size);
                dot.rectTransform.localEulerAngles = new Vector3(0f, 0f, spin);
                ApplyMarker(dot, SpriteFor(ping, outside), ColorFor(ping));
                used++;
            }

            for (int i = used; i < dots.Count; i++)
            {
                if (dots[i].gameObject.activeSelf)
                    dots[i].gameObject.SetActive(false);
            }

            if (playerDot != null)
            {
                playerDot.rectTransform.anchoredPosition = Vector2.zero;
                playerDot.rectTransform.localEulerAngles = Vector3.zero;
                playerDot.rectTransform.sizeDelta = new Vector2(playerDotSize, playerDotSize);
                ApplyMarker(playerDot, playerIcon != null ? playerIcon : GetCircleSprite(), playerColor);
            }
        }

        private Vector3 GetWorldOrigin()
        {
            if (worldSource != null && worldSource.FloorSpace != null)
                return worldSource.FloorSpace.position;

            return Vector3.zero;
        }

        private bool IsOnPlayerFloor(Vector3 pingPos, Vector3 playerPos)
        {
            if (!filterPingsByFloor)
                return true;

            float limit = worldSource != null && worldSource.FloorHeight > 0.01f
                ? worldSource.FloorHeight * 0.6f
                : Mathf.Max(0.5f, maxVerticalDistance);

            return Mathf.Abs(pingPos.y - playerPos.y) <= limit;
        }

        private void RefreshBakedFloor(Vector3 playerPos)
        {
            if (worldSource == null || !worldSource.IsReady || worldSource.World == null)
            {
                activeBakedFloor = null;
                activeFloorIndex = int.MinValue;
                return;
            }

            Vector3 worldOrigin = GetWorldOrigin();
            float floorHeight = Mathf.Max(0.01f, worldSource.FloorHeight);
            int floorIndex = Mathf.RoundToInt((playerPos.y - worldOrigin.y) / floorHeight);
            if (floorIndex == activeFloorIndex &&
                Mathf.Approximately(bakedWallThickness, wallThickness) &&
                activeBakedFloor != null &&
                activeBakedFloor.IsValid)
                return;

            activeFloorIndex = floorIndex;
            bakedWallThickness = wallThickness;
            activeBakedFloor = RadarMapBaker.GetOrBakeFloor(
                worldSource.World,
                floorIndex,
                Mathf.Max(0.01f, worldSource.CellSize),
                worldOrigin,
                wallThickness);
        }

        private void UpdateMapSurface(Vector3 playerPos, float playerYaw, float mapRadius, float clampedRange)
        {
            EnsureMapSurface();
            if (mapSurface == null || mapMaterial == null)
                return;

            if (Mathf.Abs(mapRadius - lastSurfaceRadius) > 0.01f)
            {
                float diameter = mapRadius * 2f;
                mapSurface.rectTransform.sizeDelta = new Vector2(diameter, diameter);
                lastSurfaceRadius = mapRadius;
            }

            bool hasMap = activeBakedFloor != null && activeBakedFloor.IsValid;
            Texture desiredTex = hasMap ? activeBakedFloor.Texture : GetEmptyMapTexture();
            if (mapSurface.texture != desiredTex)
                mapSurface.texture = desiredTex;

            float yawRad = playerYaw * Mathf.Deg2Rad;
            Vector4 playerParams = new Vector4(playerPos.x, playerPos.z, Mathf.Sin(yawRad), Mathf.Cos(yawRad));
            Vector4 mapBounds = hasMap
                ? new Vector4(
                    activeBakedFloor.WorldMinXZ.x,
                    activeBakedFloor.WorldMinXZ.y,
                    activeBakedFloor.InvWorldSpanXZ.x,
                    activeBakedFloor.InvWorldSpanXZ.y)
                : new Vector4(0f, 0f, 1f, 1f);
            Vector4 visualParams = new Vector4(clampedRange, edgeFadeStart, sweepSpeed, scanlineStrength);

            float fovCos = fovAngle > 1f ? Mathf.Cos(fovAngle * 0.5f * Mathf.Deg2Rad) : 2f;
            Vector4 overlayParams = new Vector4(hasMap ? 1f : 0f, fovCos, fovRadiusRatio, wallSweepBoost);

            ApplyShaderUniforms(mapMaterial, playerParams, mapBounds, visualParams, overlayParams);
            Material renderingMat = mapSurface.materialForRendering;
            if (renderingMat != null && renderingMat != mapMaterial)
                ApplyShaderUniforms(renderingMat, playerParams, mapBounds, visualParams, overlayParams);
        }

        private void ApplyShaderUniforms(
            Material mat,
            Vector4 playerParams,
            Vector4 mapBounds,
            Vector4 visualParams,
            Vector4 overlayParams)
        {
            mat.SetColor(FloorColorId, floorColor);
            mat.SetColor(StoryFloorColorId, storyFloorColor);
            mat.SetColor(WallColorId, wallColor);
            mat.SetColor(WallGlowColorId, wallGlowColor);
            mat.SetColor(SweepColorId, sweepColor);
            mat.SetColor(FovColorId, fovColor);
            mat.SetColor(RimColorId, rimColor);
            mat.SetVector(PlayerParamsId, playerParams);
            mat.SetVector(MapBoundsId, mapBounds);
            mat.SetVector(VisualParamsId, visualParams);
            mat.SetVector(OverlayParamsId, overlayParams);
        }

        private void EnsureMapSurface()
        {
            if (mapRoot == null || mapSurface != null)
                return;

            Shader shader = ResolveRadarShader();
            if (shader == null)
            {
                if (!shaderMissingLogged)
                {
                    shaderMissingLogged = true;
                    Debug.LogWarning("[RadarDisplay] Missing shader 'Resources/Radar/RadarMapUI.shader' (TER/UI/RadarMap).", this);
                }
                return;
            }

            EnsureContentRoot();
            GameObject go = new GameObject(
                "RadarMapSurface",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(RawImage));
            go.transform.SetParent(contentRoot, false);
            go.transform.SetAsFirstSibling();

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            float diameter = GetMapRadius() * 2f;
            rect.sizeDelta = new Vector2(diameter, diameter);
            lastSurfaceRadius = diameter * 0.5f;

            mapMaterial = new Material(shader);
            mapMaterial.hideFlags = HideFlags.HideAndDontSave;

            mapSurface = go.GetComponent<RawImage>();
            mapSurface.texture = GetEmptyMapTexture();
            mapSurface.uvRect = new Rect(0f, 0f, 1f, 1f);
            mapSurface.color = Color.white;
            mapSurface.material = mapMaterial;
            mapSurface.raycastTarget = false;
        }

        private static Shader ResolveRadarShader()
        {
            if (cachedRadarShader != null)
                return cachedRadarShader;

            cachedRadarShader = Resources.Load<Shader>(RadarShaderResourcePath);
            if (cachedRadarShader == null)
                cachedRadarShader = Shader.Find(RadarShaderName);

            return cachedRadarShader;
        }

        private void EnsureContentRoot()
        {
            if (mapRoot == null || contentRoot != null)
                return;

            GameObject root = new GameObject("RadarContent", typeof(RectTransform));
            root.transform.SetParent(mapRoot, false);
            contentRoot = root.GetComponent<RectTransform>();
            contentRoot.anchorMin = new Vector2(0.5f, 0.5f);
            contentRoot.anchorMax = new Vector2(0.5f, 0.5f);
            contentRoot.pivot = new Vector2(0.5f, 0.5f);
            contentRoot.anchoredPosition = Vector2.zero;
            contentRoot.sizeDelta = Vector2.zero;
            UpdateContentScale();
        }

        private void UpdateContentScale()
        {
            if (mapRoot == null || contentRoot == null)
                return;

            Vector3 parentScale = mapRoot.localScale;
            float sx = Mathf.Abs(parentScale.x);
            float sy = Mathf.Abs(parentScale.y);
            Vector3 desired = Vector3.one;
            if (sx > 0.0001f && sy > 0.0001f)
            {
                float minScale = Mathf.Min(sx, sy);
                desired = new Vector3(minScale / sx, minScale / sy, 1f);
            }

            if ((contentRoot.localScale - desired).sqrMagnitude > 0.000001f)
                contentRoot.localScale = desired;
        }

        private float GetMapRadius()
        {
            if (mapRoot == null)
                return 140f;

            Rect rect = mapRoot.rect;
            Vector3 parentScale = mapRoot.localScale;
            float sx = Mathf.Abs(parentScale.x);
            float sy = Mathf.Abs(parentScale.y);
            if (sx > 0.0001f && sy > 0.0001f)
            {
                float minScale = Mathf.Min(sx, sy);
                float physicalRadius = Mathf.Min(rect.width * sx, rect.height * sy) * 0.5f;
                return physicalRadius / minScale;
            }

            return Mathf.Min(rect.width, rect.height) * 0.5f;
        }

        private Color ColorFor(RadarPing ping)
        {
            if (ping != null && ping.Icon != null)
                return Color.white;

            return ColorFor(ping != null ? ping.Category : RadarCategory.Item);
        }

        private Color ColorFor(RadarCategory category)
        {
            switch (category)
            {
                case RadarCategory.Story:
                    return storyColor;
                case RadarCategory.Key:
                    return keyColor;
                default:
                    return itemColor;
            }
        }

        private Sprite SpriteFor(RadarPing ping, bool outside)
        {
            if (ping != null && ping.Icon != null)
                return ping.Icon;

            switch (ping != null ? ping.Category : RadarCategory.Item)
            {
                case RadarCategory.Story:
                    if (storyIcon != null)
                        return storyIcon;
                    break;
                case RadarCategory.Key:
                    if (keyIcon != null)
                        return keyIcon;
                    break;
                default:
                    if (itemIcon != null)
                        return itemIcon;
                    break;
            }

            if (outside)
                return offscreenArrowIcon != null ? offscreenArrowIcon : GetOffscreenArrowSprite();

            return GetCircleSprite();
        }

        private static void ApplyMarker(Image image, Sprite sprite, Color color)
        {
            if (image.sprite != sprite)
                image.sprite = sprite;
            if (!image.preserveAspect)
                image.preserveAspect = true;
            if (image.color != color)
                image.color = color;
        }

        private void ResolvePlayer()
        {
            if (player != null)
                return;

            PlayerMovementController movement =
                GetComponentInParent<PlayerMovementController>();
            if (movement != null)
                player = movement.transform;
        }

        private void EnsureMap()
        {
            if (mapRoot == null && createMapIfMissing)
                mapRoot = BuildMap();

            if (mapRoot == null)
                return;

            if (mapRoot.GetComponent<Mask>() == null && mapRoot.GetComponent<RectMask2D>() == null)
                mapRoot.gameObject.AddComponent<RectMask2D>();

            EnsureContentRoot();
            EnsureMapSurface();

            if (playerDot == null)
            {
                playerDot = CreateDot("PlayerDot", playerColor, playerDotSize);
                playerDot.rectTransform.anchoredPosition = Vector2.zero;
                playerDot.transform.SetAsLastSibling();
            }
        }

        private RectTransform BuildMap()
        {
            GameObject map = new GameObject(
                "RadarMap",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            map.transform.SetParent(transform, false);

            RectTransform rect = map.GetComponent<RectTransform>();
            rect.anchorMin = autoMapAnchor;
            rect.anchorMax = autoMapAnchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = autoMapSize;
            rect.anchoredPosition = autoMapPosition;

            Image background = map.GetComponent<Image>();
            background.color = mapBackground;
            background.raycastTarget = false;

            if (map.GetComponent<Mask>() == null && map.GetComponent<RectMask2D>() == null)
                map.AddComponent<RectMask2D>();

            return rect;
        }

        private void EnsureDotCount(int count)
        {
            if (dots.Count >= count)
                return;

            EnsureContentRoot();
            while (dots.Count < count)
                dots.Add(CreateDot("PingDot", itemColor, dotSize));

            if (playerDot != null)
                playerDot.transform.SetAsLastSibling();
        }

        private Image CreateDot(string name, Color color, float size)
        {
            EnsureContentRoot();
            GameObject go = new GameObject(
                name,
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            go.transform.SetParent(contentRoot, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(size, size);

            Image image = go.GetComponent<Image>();
            image.sprite = GetCircleSprite();
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Texture2D GetEmptyMapTexture()
        {
            if (sharedEmptyTexture != null)
                return sharedEmptyTexture;

            Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            tex.SetPixel(0, 0, Color.clear);
            tex.Apply(false, true);
            tex.hideFlags = HideFlags.HideAndDontSave;
            sharedEmptyTexture = tex;
            return sharedEmptyTexture;
        }

        private static Sprite GetCircleSprite()
        {
            if (sharedCircleSprite != null)
                return sharedCircleSprite;

            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;

            float radius = (size - 1) * 0.5f;
            Vector2 center = new Vector2(radius, radius);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), center);
                    float alpha = Mathf.Clamp01((radius - 0.5f - distance) / 1.25f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            texture.Apply();
            texture.hideFlags = HideFlags.HideAndDontSave;
            sharedCircleSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            sharedCircleSprite.hideFlags = HideFlags.HideAndDontSave;
            return sharedCircleSprite;
        }

        private static Sprite GetOffscreenArrowSprite()
        {
            if (sharedArrowSprite != null)
                return sharedArrowSprite;

            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;

            Vector2 tip = new Vector2(0f, 0.85f);
            Vector2 left = new Vector2(-0.7f, -0.7f);
            Vector2 right = new Vector2(0.7f, -0.7f);
            Vector2 notch = new Vector2(0f, -0.25f);
            float aa = 3f / size;

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    Vector2 p = new Vector2(nx, ny);
                    float dOuter = SignedDistanceToTriangle(p, tip, left, right);
                    float dNotch = SignedDistanceToTriangle(p, notch, right, left);
                    float dist = Mathf.Max(dOuter, -dNotch);
                    float alpha = Mathf.Clamp01((-dist + aa * 0.5f) / aa);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            texture.Apply();
            texture.hideFlags = HideFlags.HideAndDontSave;
            sharedArrowSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            sharedArrowSprite.hideFlags = HideFlags.HideAndDontSave;
            return sharedArrowSprite;
        }

        private static float SignedDistanceToTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 e0 = b - a;
            Vector2 e1 = c - b;
            Vector2 e2 = a - c;
            Vector2 v0 = p - a;
            Vector2 v1 = p - b;
            Vector2 v2 = p - c;

            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));

            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d0 = new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x));
            Vector2 d1 = new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x));
            Vector2 d2 = new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x));

            float minDistSqr = Mathf.Min(d0.x, Mathf.Min(d1.x, d2.x));
            float minCross = Mathf.Min(d0.y, Mathf.Min(d1.y, d2.y));
            return -Mathf.Sqrt(minDistSqr) * Mathf.Sign(minCross);
        }
    }
}
