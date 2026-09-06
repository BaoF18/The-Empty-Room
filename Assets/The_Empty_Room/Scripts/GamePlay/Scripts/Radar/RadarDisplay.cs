using System.Collections.Generic;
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

        [Header("Auto map (chỉ khi Map Root trống)")]
        [SerializeField] private bool createMapIfMissing = true;
        [SerializeField] private Vector2 autoMapAnchor = new Vector2(0.5f, 0.52f);
        [SerializeField] private Vector2 autoMapSize = new Vector2(280f, 280f);
        [SerializeField] private Vector2 autoMapPosition = Vector2.zero;
        [SerializeField] private Color mapBackground = new Color(0.04f, 0.14f, 0.08f, 0.9f);

        [Header("Hold requirement")]
        [SerializeField] private string requiredItemId = RadarHoldGate.DefaultItemId;
        [SerializeField] private bool requireHeldItem = true;

        private readonly List<Image> dots = new List<Image>();
        private Image playerDot;

        public RectTransform MapRoot => mapRoot;

        private void Awake()
        {
            ResolvePlayer();
            EnsureMap();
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

            if (requireHeldItem && !RadarHoldGate.IsHoldingRadar(requiredItemId))
            {
                if (mapRoot != null)
                    mapRoot.gameObject.SetActive(false);
                return;
            }

            if (mapRoot != null)
                mapRoot.gameObject.SetActive(true);

            if (player == null || mapRoot == null)
                return;

            IReadOnlyList<RadarPing> pings = RadarRegistry.Pings;
            EnsureDotCount(pings.Count);

            float mapRadius = GetMapRadius();
            float scale = mapRadius / Mathf.Max(0.01f, range);

            Vector3 playerPos = player.position;
            Quaternion inverseYaw = Quaternion.Euler(0f, -player.eulerAngles.y, 0f);

            int used = 0;
            for (int i = 0; i < pings.Count; i++)
            {
                RadarPing ping = pings[i];
                if (ping == null)
                    continue;

                Vector3 local = inverseYaw * (ping.WorldPosition - playerPos);
                Vector2 radar = new Vector2(local.x, local.z);
                if (radar.magnitude > range)
                    radar = radar.normalized * range;

                Vector2 anchored = radar * scale;
                if (anchored.sqrMagnitude > mapRadius * mapRadius)
                    anchored = anchored.normalized * mapRadius;

                Image dot = dots[used];
                dot.gameObject.SetActive(true);
                dot.rectTransform.anchoredPosition = anchored;
                dot.rectTransform.sizeDelta = new Vector2(dotSize, dotSize);
                dot.color = ColorFor(ping.Category);
                used++;
            }

            for (int i = used; i < dots.Count; i++)
                dots[i].gameObject.SetActive(false);

            if (playerDot != null)
            {
                playerDot.rectTransform.anchoredPosition = Vector2.zero;
                playerDot.rectTransform.sizeDelta = new Vector2(playerDotSize, playerDotSize);
                playerDot.color = playerColor;
            }
        }

        private float GetMapRadius()
        {
            if (mapRoot == null)
                return 140f;

            Rect rect = mapRoot.rect;
            return Mathf.Min(rect.width, rect.height) * 0.5f;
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

        private void ResolvePlayer()
        {
            if (player != null)
                return;

            PlayerMovementController movement =
                FindFirstObjectByType<PlayerMovementController>();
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
            image.color = color;
            image.raycastTarget = false;
            return image;
        }
    }
}
