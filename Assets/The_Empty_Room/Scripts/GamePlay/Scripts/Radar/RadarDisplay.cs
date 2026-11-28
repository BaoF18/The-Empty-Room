using System.Collections.Generic;
using TER.Generator;
using TER.Player.Core;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Radar
{
    public class RadarDisplay : MonoBehaviour
    {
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

        [Header("Auto map (chỉ khi Map Root trống)")]
        [SerializeField] private bool createMapIfMissing = true;
        [SerializeField] private Vector2 autoMapAnchor = new Vector2(0.5f, 0.52f);
        [SerializeField] private Vector2 autoMapSize = new Vector2(280f, 280f);
        [SerializeField] private Vector2 autoMapPosition = Vector2.zero;
        [SerializeField] private Color mapBackground = new Color(0.04f, 0.14f, 0.08f, 0.9f);

        [Header("Generated map")]
        [SerializeField] private Color floorColor = new Color(0.12f, 0.35f, 0.18f, 0.95f);
        [SerializeField] private Color wallColor = new Color(0.75f, 0.95f, 0.8f, 1f);
        [SerializeField] private float wallThickness = 0.35f;

        [Header("Hold requirement")]
        [SerializeField] private string requiredItemId = RadarHoldGate.DefaultItemId;
        [SerializeField] private bool requireHeldItem = true;

        private readonly List<Image> dots = new List<Image>();
        private readonly List<Image> floorTiles = new List<Image>();
        private readonly List<Image> wallTiles = new List<Image>();
        private readonly RadarMapSnapshot mapSnapshot = new RadarMapSnapshot();
        private Image playerDot;
        private Sprite circleSprite;
        private Sprite squareSprite;
        private RectTransform geometryRoot;
        private WorldGenerator worldSource;
        private int builtCellX = int.MinValue;
        private int builtCellZ = int.MinValue;
        private int builtFloor = int.MinValue;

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

        private void HandleWorldGenerated(WorldGenerator generator)
        {
            worldSource = generator;
            builtCellX = int.MinValue;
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
                if (mapRoot != null)
                    mapRoot.gameObject.SetActive(false);
                return;
            }

            if (mapRoot != null)
                mapRoot.gameObject.SetActive(true);

            if (player == null || mapRoot == null)
                return;

            float mapRadius = GetMapRadius();
            float scale = mapRadius / Mathf.Max(0.01f, range);
            Vector3 playerPos = player.position;
            Quaternion inverseYaw = Quaternion.Euler(0f, -player.eulerAngles.y, 0f);

            RefreshMapSnapshot(playerPos);
            DrawMap(playerPos, inverseYaw, scale);

            IReadOnlyList<RadarPing> pings = RadarRegistry.Pings;
            EnsureDotCount(pings.Count);

            int used = 0;
            for (int i = 0; i < pings.Count; i++)
            {
                RadarPing ping = pings[i];
                if (ping == null)
                    continue;

                Vector3 local = inverseYaw * (ping.WorldPosition - playerPos);
                Vector2 radar = new Vector2(local.x, local.z);
                bool outside = radar.magnitude > range;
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
                dot.gameObject.SetActive(true);
                dot.rectTransform.anchoredPosition = anchored;
                dot.rectTransform.sizeDelta = new Vector2(size, size);
                dot.rectTransform.localEulerAngles = new Vector3(0f, 0f, spin);
                ApplyMarker(dot, SpriteFor(ping), ColorFor(ping));
                used++;
            }

            for (int i = used; i < dots.Count; i++)
                dots[i].gameObject.SetActive(false);

            if (playerDot != null)
            {
                playerDot.rectTransform.anchoredPosition = Vector2.zero;
                playerDot.rectTransform.localEulerAngles = Vector3.zero;
                playerDot.rectTransform.sizeDelta = new Vector2(playerDotSize, playerDotSize);
                ApplyMarker(playerDot, playerIcon != null ? playerIcon : GetCircleSprite(), playerColor);
                playerDot.transform.SetAsLastSibling();
            }
        }

        private void RefreshMapSnapshot(Vector3 playerPos)
        {
            if (worldSource == null || !worldSource.IsReady || worldSource.World == null)
                return;

            float cellSize = Mathf.Max(0.01f, worldSource.CellSize);
            float floorHeight = Mathf.Max(0.01f, worldSource.FloorHeight);
            int cellX = Mathf.FloorToInt(playerPos.x / cellSize);
            int cellZ = Mathf.FloorToInt(playerPos.z / cellSize);
            int floor = Mathf.RoundToInt(playerPos.y / floorHeight);
            if (cellX == builtCellX && cellZ == builtCellZ && floor == builtFloor)
                return;

            builtCellX = cellX;
            builtCellZ = cellZ;
            builtFloor = floor;
            RadarMapBuilder.Collect(
                worldSource.World,
                cellSize,
                floorHeight,
                playerPos,
                range,
                mapSnapshot);
        }

        private void DrawMap(Vector3 playerPos, Quaternion inverseYaw, float scale)
        {
            EnsureGeometryRoot();
            if (geometryRoot == null)
                return;

            float cellSize = mapSnapshot.CellSize > 0.01f ? mapSnapshot.CellSize : 1f;
            Vector3 worldX = inverseYaw * new Vector3(cellSize, 0f, 0f);
            float floorSpin = Mathf.Atan2(worldX.z, worldX.x) * Mathf.Rad2Deg;
            float tileSize = cellSize * scale;

            EnsureTileCount(floorTiles, mapSnapshot.FloorCenters.Count, "FloorTile");
            for (int i = 0; i < floorTiles.Count; i++)
            {
                Image tile = floorTiles[i];
                bool visible = i < mapSnapshot.FloorCenters.Count;
                tile.gameObject.SetActive(visible);
                if (!visible)
                    continue;

                Vector2 anchored = Project(mapSnapshot.FloorCenters[i], playerPos, inverseYaw, scale);
                tile.rectTransform.anchoredPosition = anchored;
                tile.rectTransform.sizeDelta = new Vector2(tileSize, tileSize);
                tile.rectTransform.localEulerAngles = new Vector3(0f, 0f, floorSpin);
                ApplyMarker(tile, GetSquareSprite(), floorColor);
            }

            float thickness = Mathf.Max(2f, wallThickness * scale);
            EnsureTileCount(wallTiles, mapSnapshot.WallStarts.Count, "WallTile");
            for (int i = 0; i < wallTiles.Count; i++)
            {
                Image tile = wallTiles[i];
                bool visible = i < mapSnapshot.WallStarts.Count;
                tile.gameObject.SetActive(visible);
                if (!visible)
                    continue;

                Vector2 start = Project(mapSnapshot.WallStarts[i], playerPos, inverseYaw, scale);
                Vector2 end = Project(mapSnapshot.WallEnds[i], playerPos, inverseYaw, scale);
                Vector2 delta = end - start;
                tile.rectTransform.anchoredPosition = (start + end) * 0.5f;
                tile.rectTransform.sizeDelta = new Vector2(Mathf.Max(2f, delta.magnitude), thickness);
                tile.rectTransform.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                ApplyMarker(tile, GetSquareSprite(), wallColor);
            }
        }

        private static Vector2 Project(Vector2 world, Vector3 playerPos, Quaternion inverseYaw, float scale)
        {
            Vector3 local = inverseYaw * (new Vector3(world.x, playerPos.y, world.y) - playerPos);
            return new Vector2(local.x, local.z) * scale;
        }

        private void EnsureGeometryRoot()
        {
            if (mapRoot == null || geometryRoot != null)
                return;

            GameObject root = new GameObject("RadarGeometry", typeof(RectTransform));
            root.transform.SetParent(mapRoot, false);
            geometryRoot = root.GetComponent<RectTransform>();
            geometryRoot.anchorMin = new Vector2(0.5f, 0.5f);
            geometryRoot.anchorMax = new Vector2(0.5f, 0.5f);
            geometryRoot.pivot = new Vector2(0.5f, 0.5f);
            geometryRoot.anchoredPosition = Vector2.zero;
            geometryRoot.sizeDelta = Vector2.zero;
            geometryRoot.SetAsFirstSibling();
        }

        private void EnsureTileCount(List<Image> tiles, int count, string name)
        {
            EnsureGeometryRoot();
            while (tiles.Count < count)
                tiles.Add(CreateTile(name));
        }

        private Image CreateTile(string name)
        {
            GameObject go = new GameObject(
                name,
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            go.transform.SetParent(geometryRoot, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);

            Image image = go.GetComponent<Image>();
            image.sprite = GetSquareSprite();
            image.type = Image.Type.Simple;
            image.raycastTarget = false;
            return image;
        }

        private float GetMapRadius()
        {
            if (mapRoot == null)
                return 140f;

            Rect rect = mapRoot.rect;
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

        private Sprite SpriteFor(RadarPing ping)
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

            return GetCircleSprite();
        }

        private static void ApplyMarker(Image image, Sprite sprite, Color color)
        {
            if (image.sprite != sprite)
                image.sprite = sprite;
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

            if (map.GetComponent<Mask>() == null)
                map.AddComponent<Mask>().showMaskGraphic = true;

            return rect;
        }

        private void EnsureDotCount(int count)
        {
            while (dots.Count < count)
                dots.Add(CreateDot("PingDot", itemColor, dotSize));

            if (playerDot != null)
                playerDot.transform.SetAsLastSibling();
        }

        private Image CreateDot(string name, Color color, float size)
        {
            GameObject go = new GameObject(
                name,
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            go.transform.SetParent(mapRoot, false);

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

        private Sprite GetCircleSprite()
        {
            if (circleSprite != null)
                return circleSprite;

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
            circleSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            circleSprite.hideFlags = HideFlags.HideAndDontSave;
            return circleSprite;
        }

        private Sprite GetSquareSprite()
        {
            if (squareSprite != null)
                return squareSprite;

            Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Point;
            Color[] pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = Color.white;
            texture.SetPixels(pixels);
            texture.Apply();
            texture.hideFlags = HideFlags.HideAndDontSave;
            squareSprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 4f);
            squareSprite.hideFlags = HideFlags.HideAndDontSave;
            return squareSprite;
        }
    }
}
