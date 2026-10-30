using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TER.Player.Core;

[DisallowMultipleComponent]
public sealed class TargetWaypoint : MonoBehaviour
{
    [Header("Mission gate")]
    [Tooltip("Để trống nếu waypoint luôn được phép hiện.")]
    [SerializeField] private string missionId;
    [SerializeField] private MissionManager missionManager;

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

    private void Awake()
    {
        ResolveReferences();
        SetMarkerVisible(false);
    }

    private void LateUpdate()
    {
        if (Time.unscaledTime >= nextReferenceResolveTime)
        {
            ResolveReferences();
            nextReferenceResolveTime = Time.unscaledTime + 1f;
        }

        bool shouldShow = HasRequiredMissionState() &&
            target != null && player != null && playerCamera != null && marker != null;
        SetMarkerVisible(shouldShow);
        if (!shouldShow)
            return;

        Vector3 targetPosition = target.position + targetOffset;
        Vector3 screenPosition = playerCamera.WorldToScreenPoint(targetPosition);
        Vector2 screenPoint = new Vector2(screenPosition.x, screenPosition.y);

        // Flip the screen point when the target is behind the camera so the
        // clamped marker stays on the side of the screen facing the target.
        if (screenPosition.z < 0f)
        {
            screenPoint.x = Screen.width - screenPoint.x;
            screenPoint.y = Screen.height - screenPoint.y;
        }

        Canvas canvas = marker.GetComponentInParent<Canvas>();
        float canvasScale = canvas != null ? canvas.scaleFactor : 1f;
        float halfWidth = marker.rect.width * canvasScale * 0.5f + screenEdgePadding;
        float halfHeight = marker.rect.height * canvasScale * 0.5f + screenEdgePadding;
        float minX = Mathf.Min(halfWidth, Screen.width * 0.5f);
        float minY = Mathf.Min(halfHeight, Screen.height * 0.5f);
        float maxX = Mathf.Max(minX, Screen.width - halfWidth);
        float maxY = Mathf.Max(minY, Screen.height - halfHeight);

        screenPoint.x = Mathf.Clamp(screenPoint.x, minX, maxX);
        screenPoint.y = Mathf.Clamp(screenPoint.y, minY, maxY);
        marker.position = screenPoint;

        if (distanceText != null)
        {
            float distance = Vector3.Distance(player.position, target.position);
            distanceText.text = $"{Mathf.CeilToInt(distance)} m";
        }
    }

    private bool HasRequiredMissionState()
    {
        if (string.IsNullOrWhiteSpace(missionId))
            return true;

        if (missionManager == null)
            return false;

        MissionProgress progress = missionManager.GetProgress(missionId);
        return progress != null && progress.State == MissionState.Active;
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
