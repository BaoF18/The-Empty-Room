using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Scrolls a UI RectTransform (e.g., TMP_Text) continuously from bottom to top
/// in parent space as an endless marquee loop, regardless of the element's own rotation.
/// Runs via a single coroutine started on enable and stopped on disable (no Update loop).
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class InfiniteVerticalTextScroll : MonoBehaviour
{
    [Header("Scroll Settings")]
    [Tooltip("Scroll speed in parent UI units (pixels) per second.")]
    [SerializeField] private float scrollSpeed = 120f;

    [Tooltip("Extra vertical gap between consecutive looped copies (in parent UI units).")]
    [SerializeField] private float itemSpacing = 40f;

    [Tooltip("Use unscaled time so the text keeps scrolling when Time.timeScale is 0.")]
    [SerializeField] private bool useUnscaledTime = true;

    [Header("Bounds Settings")]
    [Tooltip("Optional override container whose height defines the vertical scroll area. Defaults to parent RectTransform.")]
    [SerializeField] private RectTransform boundsContainer;

    [Tooltip("Extra vertical padding outside the top and bottom edges before wrapping.")]
    [SerializeField] private float edgePadding = 20f;

    [Tooltip("Number of extra clones added beyond the minimum needed to fill the visible height.")]
    [SerializeField, Min(1)] private int extraBufferCopies = 1;

    private static bool s_isCreatingClone;

    private RectTransform _selfRect;
    private RectTransform _parentRect;
    private RectTransform[] _items;
    private Vector2 _baseAnchoredPos;
    private float _startBottomY;
    private float _itemStep;
    private float _totalLoopHeight;
    private float _scrollOffset;
    private Coroutine _scrollCoroutine;
    private bool _isClone;

    private void Awake()
    {
        if (s_isCreatingClone)
        {
            _isClone = true;
            return;
        }

        _selfRect = GetComponent<RectTransform>();
        _parentRect = _selfRect.parent as RectTransform;
        _baseAnchoredPos = _selfRect.anchoredPosition;
    }

    private void OnEnable()
    {
        if (_isClone)
        {
            return;
        }

        if (_parentRect == null)
        {
            _parentRect = _selfRect.parent as RectTransform;
        }

        if (_parentRect == null)
        {
            Debug.LogWarning($"{nameof(InfiniteVerticalTextScroll)} on '{name}' requires a RectTransform parent.", this);
            return;
        }

        SetupLoop();

        if (_scrollCoroutine == null)
        {
            _scrollCoroutine = StartCoroutine(ScrollRoutine());
        }
    }

    private void OnDisable()
    {
        if (_scrollCoroutine != null)
        {
            StopCoroutine(_scrollCoroutine);
            _scrollCoroutine = null;
        }
    }

    private void OnDestroy()
    {
        if (_isClone || _items == null)
        {
            return;
        }

        // Clean up generated clones when the controller object is destroyed.
        for (int i = 1; i < _items.Length; i++)
        {
            if (_items[i] != null)
            {
                Destroy(_items[i].gameObject);
            }
        }
    }

    /// <summary>
    /// Updates the scrolling marquee text across the original element and all generated clones,
    /// resizing width to prevent clipping while keeping scroll motion continuous.
    /// </summary>
    public void SetScrollingText(string newText, bool autoResizeWidth = true)
    {
        if (_isClone)
        {
            return;
        }

        if (_selfRect == null)
        {
            _selfRect = GetComponent<RectTransform>();
        }

        string resolvedText = string.IsNullOrWhiteSpace(newText) ? string.Empty : newText;
        TMP_Text primaryTmp = GetComponent<TMP_Text>();
        if (primaryTmp != null)
        {
            primaryTmp.textWrappingMode = TextWrappingModes.NoWrap;
            primaryTmp.overflowMode = TextOverflowModes.Overflow;
            primaryTmp.text = resolvedText;
            primaryTmp.ForceMeshUpdate();

            if (autoResizeWidth && _selfRect != null)
            {
                float preferredWidth = Mathf.Max(120f, primaryTmp.preferredWidth + 16f);
                _selfRect.sizeDelta = new Vector2(preferredWidth, _selfRect.sizeDelta.y);
            }
        }

        if (_items != null)
        {
            for (int i = 1; i < _items.Length; i++)
            {
                RectTransform item = _items[i];
                if (item == null)
                {
                    continue;
                }

                if (autoResizeWidth && _selfRect != null)
                {
                    item.sizeDelta = _selfRect.sizeDelta;
                }

                TMP_Text cloneTmp = item.GetComponent<TMP_Text>();
                if (cloneTmp != null)
                {
                    cloneTmp.textWrappingMode = TextWrappingModes.NoWrap;
                    cloneTmp.overflowMode = TextOverflowModes.Overflow;
                    cloneTmp.text = resolvedText;
                }
            }
        }

        if (_parentRect == null && _selfRect != null)
        {
            _parentRect = _selfRect.parent as RectTransform;
        }

        if (isActiveAndEnabled && _parentRect != null)
        {
            SetupLoop();
        }
    }

    /// <summary>
    /// Recalculates vertical bounds from current rotation/scale and rebuilds loop spacing.
    /// Call this if you change text size, rotation, or parent height at runtime.
    /// </summary>
    public void RebuildLoop()
    {
        if (_isClone || _parentRect == null)
        {
            return;
        }

        SetupLoop();
    }

    private void SetupLoop()
    {
        RectTransform activeBounds = boundsContainer != null ? boundsContainer : _parentRect;
        float containerHeight = Mathf.Abs(activeBounds.rect.height);

        // Project the element's local rect onto the parent's vertical (Y) axis
        // so the visual height is accurate for any rotation angle (e.g., Z = 90 degrees).
        float visualHeight = CalculateVerticalExtentInParent(_selfRect);
        _itemStep = Mathf.Max(1f, visualHeight + itemSpacing);

        float halfVisualHeight = visualHeight * 0.5f;
        float spanHeight = containerHeight + visualHeight + edgePadding * 2f;

        // Calculate bottom start coordinate in the parent's anchor space relative to center.
        float boundsCenterY = GetBoundsCenterYInParentSpace(activeBounds, _parentRect);
        _startBottomY = boundsCenterY - (containerHeight * 0.5f) - halfVisualHeight - edgePadding;

        int requiredCopies = Mathf.Max(2, Mathf.CeilToInt(spanHeight / _itemStep) + extraBufferCopies);
        _totalLoopHeight = requiredCopies * _itemStep;
        if (_totalLoopHeight > 0f)
        {
            _scrollOffset = Mathf.Repeat(_scrollOffset, _totalLoopHeight);
        }

        EnsureItemCopies(requiredCopies);
        ApplyPositions();
    }

    private void EnsureItemCopies(int requiredCount)
    {
        int existingCount = _items != null ? _items.Length : 0;
        if (existingCount == requiredCount)
        {
            return;
        }

        RectTransform[] updated = new RectTransform[requiredCount];
        updated[0] = _selfRect;

        int keepCount = Mathf.Min(existingCount, requiredCount);
        for (int i = 1; i < keepCount; i++)
        {
            updated[i] = _items[i];
        }

        // Destroy any surplus clones if the required count decreased.
        for (int i = requiredCount; i < existingCount; i++)
        {
            if (_items[i] != null)
            {
                Destroy(_items[i].gameObject);
            }
        }

        int siblingIndex = _selfRect.GetSiblingIndex();

        for (int i = Mathf.Max(1, existingCount); i < requiredCount; i++)
        {
            GameObject cloneObj;
            s_isCreatingClone = true;
            try
            {
                cloneObj = Instantiate(gameObject, _parentRect);
            }
            finally
            {
                s_isCreatingClone = false;
            }

            cloneObj.name = $"{gameObject.name}_LoopClone_{i}";
            cloneObj.transform.SetSiblingIndex(siblingIndex + i);

            // Remove this script from the clone so only the original drives all copies.
            InfiniteVerticalTextScroll cloneScript = cloneObj.GetComponent<InfiniteVerticalTextScroll>();
            if (cloneScript != null)
            {
                Destroy(cloneScript);
            }

            RectTransform cloneRect = cloneObj.GetComponent<RectTransform>();
            cloneRect.localRotation = _selfRect.localRotation;
            cloneRect.localScale = _selfRect.localScale;
            cloneRect.sizeDelta = _selfRect.sizeDelta;
            updated[i] = cloneRect;
        }

        _items = updated;
    }

    private IEnumerator ScrollRoutine()
    {
        while (true)
        {
            float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            _scrollOffset = Mathf.Repeat(_scrollOffset + scrollSpeed * dt, _totalLoopHeight);
            ApplyPositions();
            yield return null;
        }
    }

    private void ApplyPositions()
    {
        if (_items == null)
        {
            return;
        }

        float posX = _baseAnchoredPos.x;
        for (int i = 0; i < _items.Length; i++)
        {
            RectTransform item = _items[i];
            if (item == null)
            {
                continue;
            }

            float posY = _startBottomY + Mathf.Repeat(_scrollOffset + i * _itemStep, _totalLoopHeight);
            item.anchoredPosition = new Vector2(posX, posY);
        }
    }

    private static float CalculateVerticalExtentInParent(RectTransform target)
    {
        Vector2 size = target.rect.size;
        Vector3 scale = target.localScale;
        Quaternion rot = target.localRotation;

        Vector3 xAxis = rot * new Vector3(size.x * scale.x, 0f, 0f);
        Vector3 yAxis = rot * new Vector3(0f, size.y * scale.y, 0f);
        return Mathf.Abs(xAxis.y) + Mathf.Abs(yAxis.y);
    }

    private static float GetBoundsCenterYInParentSpace(RectTransform bounds, RectTransform parent)
    {
        if (bounds == parent)
        {
            // Parent space is centered at 0 when anchors are centered (0.5, 0.5).
            Vector2 rectCenter = parent.rect.center;
            Vector2 anchorPivotOffset = new Vector2(
                parent.rect.xMin + parent.rect.width * 0.5f,
                parent.rect.yMin + parent.rect.height * 0.5f
            );
            return rectCenter.y - anchorPivotOffset.y;
        }

        Vector3 worldCenter = bounds.TransformPoint(bounds.rect.center);
        Vector3 localInParent = parent.InverseTransformPoint(worldCenter);
        return localInParent.y;
    }
}

