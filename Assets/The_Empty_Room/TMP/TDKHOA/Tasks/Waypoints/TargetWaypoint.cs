using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TER.Player.Core;

[DisallowMultipleComponent]
public sealed class TargetWaypoint : MonoBehaviour
{
    [Header("Mission gate")]
    [Tooltip("Waypoint chỉ hiện khi mission có ID này đang Active. Để trống thì waypoint luôn ẩn.")]
    [SerializeField] private string missionId;
    [SerializeField] private MissionManager missionManager;
    [Tooltip("Waypoint sẽ ẩn sau khi Mission Manager nhận signal này. Để trống nếu không cần tự ẩn.")]
    [SerializeField] private string hideOnSignalId;

    [Header("Auto Hide Settings")]
    [Tooltip("ID của item trong Inventory. Nếu người chơi đã nhặt item này thì Waypoint tự ẩn.")]
    [SerializeField] private string hideIfItemInInventory;
    [Tooltip("ID của Objective. Nếu Objective này đã Completed thì Waypoint tự ẩn.")]
    [SerializeField] private string hideIfObjectiveCompleted;
    [Tooltip("ID của item trong Inventory. Nếu người chơi CHƯA có item này thì Waypoint sẽ ẩn.")]
    [SerializeField] private string requireItemInInventory;

    [Header("Target and player")]
    [SerializeField] private Transform target;
    [SerializeField] private Vector3 targetOffset = new Vector3(0f, 0.5f, 0f);
    [SerializeField] private Transform player;
    [SerializeField] private Camera playerCamera;

    [Header("HUD")]
    [Tooltip("RectTransform của marker trên Canvas Screen Space - Overlay.")]
    [SerializeField] private RectTransform marker;
    [SerializeField] private TMP_Text distanceText;
    [SerializeField] private float screenEdgePadding = 12f;

    private float nextReferenceResolveTime;
    private static readonly System.Collections.Generic.HashSet<RectTransform> claimedMarkers =
        new System.Collections.Generic.HashSet<RectTransform>();
    private bool isMarkerClone;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        claimedMarkers.Clear();
    }

    /// <summary>
    /// Sets or replaces the world transform tracked by this waypoint.
    /// Useful when the target belongs to a prefab spawned at runtime.
    /// </summary>
    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
    }

    private void Awake()
    {
        EnsureUniqueMarker();
        ResolveReferences();
        SetMarkerVisible(false);
    }

    private void EnsureUniqueMarker()
    {
        if (marker == null) return;

        if (claimedMarkers.Contains(marker))
        {
            GameObject cloneObj = Instantiate(marker.gameObject, marker.parent);
            cloneObj.name = $"{gameObject.name}_Marker";
            marker = cloneObj.GetComponent<RectTransform>();
            distanceText = cloneObj.GetComponentInChildren<TMP_Text>();
            isMarkerClone = true;
        }

        claimedMarkers.Add(marker);
    }

    private void OnDestroy()
    {
        if (marker != null)
        {
            claimedMarkers.Remove(marker);
            if (isMarkerClone && marker.gameObject != null)
            {
                Destroy(marker.gameObject);
            }
        }
    }

    private void LateUpdate()
    {
        if (Time.unscaledTime >= nextReferenceResolveTime)
        {
            ResolveReferences();
            nextReferenceResolveTime = Time.unscaledTime + 1f;
        }

        bool shouldShow = HasRequiredMissionState() &&
            target != null && target.gameObject.activeInHierarchy &&
            player != null && playerCamera != null && marker != null;
        SetMarkerVisible(shouldShow);
        if (!shouldShow)
            return;

        Vector3 targetPosition = target.position + targetOffset;
        Vector3 screenPosition = playerCamera.WorldToScreenPoint(targetPosition);
        Vector2 screenPoint = new Vector2(screenPosition.x, screenPosition.y);
        Canvas canvas = marker.GetComponentInParent<Canvas>();
        float canvasScale = canvas != null ? canvas.scaleFactor : 1f;
        float halfWidth = marker.rect.width * canvasScale * 0.5f + screenEdgePadding;
        float halfHeight = marker.rect.height * canvasScale * 0.5f + screenEdgePadding;
        float minY = Mathf.Min(halfHeight, Screen.height * 0.5f);
        float maxY = Mathf.Max(minY, Screen.height - halfHeight);

        bool targetIsOnScreen = screenPosition.z > 0f &&
            screenPosition.x >= halfWidth &&
            screenPosition.x <= Screen.width - halfWidth &&
            screenPosition.y >= halfHeight &&
            screenPosition.y <= Screen.height - halfHeight;

        if (!targetIsOnScreen)
        {
            // Keep off-screen targets on the left or right edge only. Use the
            // target's horizontal direction relative to the camera so targets
            // behind the player still choose the correct side consistently.
            Vector3 targetDirection = targetPosition - playerCamera.transform.position;
            float horizontalDirection =
                playerCamera.transform.InverseTransformDirection(targetDirection).x;

            if (Mathf.Abs(horizontalDirection) < 0.001f)
                horizontalDirection = screenPosition.x - Screen.width * 0.5f;

            screenPoint.x = horizontalDirection < 0f
                ? halfWidth
                : Screen.width - halfWidth;

            // Reverse the projected vertical direction when the target is
            // behind the camera, then keep the marker within the screen edges.
            if (screenPosition.z < 0f)
                screenPoint.y = Screen.height - screenPoint.y;

            screenPoint.y = Mathf.Clamp(screenPoint.y, minY, maxY);
        }

        marker.position = screenPoint;

        if (distanceText != null)
        {
            float distance = Vector3.Distance(player.position, target.position);
            distanceText.text = $"{Mathf.CeilToInt(distance)} m";
        }
    }

    private bool HasRequiredMissionState()
    {
        if (string.IsNullOrWhiteSpace(missionId) || missionManager == null)
            return false;

        MissionProgress progress = missionManager.GetProgress(missionId);
        if (progress == null || progress.State != MissionState.Active)
            return false;

        if (!string.IsNullOrWhiteSpace(hideOnSignalId))
        {
            if (missionManager.HasReceivedSignal(hideOnSignalId))
                return false;
        }

        if (!string.IsNullOrWhiteSpace(hideIfObjectiveCompleted) && progress.Objectives != null)
        {
            foreach (var obj in progress.Objectives)
            {
                if (obj != null && obj.ObjectiveId == hideIfObjectiveCompleted && obj.State == ObjectiveState.Completed)
                    return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(hideIfItemInInventory))
        {
            var inv = player != null ? player.GetComponent<TER.Items.Inventory>() : null;
            if (inv == null) inv = FindFirstObjectByType<TER.Items.Inventory>();
            if (inv != null && inv.HasId(hideIfItemInInventory))
                return false;
        }

        if (!string.IsNullOrWhiteSpace(requireItemInInventory))
        {
            var inv = player != null ? player.GetComponent<TER.Items.Inventory>() : null;
            if (inv == null) inv = FindFirstObjectByType<TER.Items.Inventory>();
            if (inv == null) return false;

            string[] reqs = requireItemInInventory.Split(',');
            foreach (var req in reqs)
            {
                string trimmed = req.Trim();
                if (!string.IsNullOrEmpty(trimmed) && !inv.HasId(trimmed))
                    return false;
            }
        }

        return true;
    }

    private void ResolveReferences()
    {
        if (missionManager == null)
            missionManager = FindFirstObjectByType<MissionManager>();

        if (player == null)
        {
            PlayerMovementController movement =
                FindFirstObjectByType<PlayerMovementController>();
            if (movement != null)
                player = movement.transform;
        }

        if (playerCamera == null)
            playerCamera = Camera.main;
    }

    private void SetMarkerVisible(bool visible)
    {
        if (marker != null && marker.gameObject.activeSelf != visible)
            marker.gameObject.SetActive(visible);
    }
}
