using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Updates a UI Image fill amount to visually represent health.
/// Works identically for both Screen Space (Player) and World Space (Enemy) Canvases.
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class HealthBarUI : MonoBehaviour
{
    [Header("UI References")]
    [Tooltip("The UI Image component representing the health bar. Image Type must be set to 'Filled'.")]
    [SerializeField] private Image healthFillImage;

    [Header("Stealth & Visibility (World Space Only)")]
    [Tooltip("Enable this ONLY for enemies. If false, the health bar is always visible (used for the Player HUD).")]
    [SerializeField] private bool enableStealthVisibility = false;

    [Tooltip("Maximum distance from the camera for the health bar to be visible.")]
    [SerializeField] private float maxVisibilityDistance = 15f;

    [Tooltip("Required alignment (Dot Product) between the camera's forward vector and the direction to the UI. (1 = center, 0.85 = focused)")]
    [Range(0.5f, 1f)]
    [SerializeField] private float lookThreshold = 0.85f;

    [Tooltip("Layers that block the line of sight (e.g., Default, Wall). Do NOT include the Enemy layer.")]
    [SerializeField] private LayerMask obstacleLayers;

    private CanvasGroup canvasGroup;
    private Camera mainCamera;

    private void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
        mainCamera = Camera.main;

        // Hide initially if this is an enemy health bar to prevent pop-in
        if (enableStealthVisibility)
        {
            SetVisibility(false);
        }
    }

    /// <summary>
    /// Updates the visual fill of the health bar. 
    /// This method is designed to be called directly from a HealthComponent's UnityEvent via the Inspector.
    /// </summary>
    /// <param name="percentage">A normalized float value between 0.0 and 1.0.</param>
    public void UpdateHealthFill(float percentage)
    {
        if (healthFillImage != null)
        {
            healthFillImage.fillAmount = Mathf.Clamp01(percentage);
        }
        else
        {
            Debug.LogWarning("HealthBarUI: Missing Image reference on " + gameObject.name);
        }
    }

    private void LateUpdate()
    {
        // Skip visibility calculations entirely if this is the Player's HUD
        if (!enableStealthVisibility || mainCamera == null) return;

        // 1. Billboard Effect: Make the UI face the camera
        transform.forward = mainCamera.transform.forward;

        // 2. Distance Check: Early exit if the player is too far away
        float distanceToPlayer = Vector3.Distance(mainCamera.transform.position, transform.position);
        if (distanceToPlayer > maxVisibilityDistance)
        {
            SetVisibility(false);
            return;
        }

        // 3. Look Direction Check (Dot Product)
        Vector3 directionToUI = (transform.position - mainCamera.transform.position).normalized;
        float lookAlignment = Vector3.Dot(mainCamera.transform.forward, directionToUI);

        if (lookAlignment >= lookThreshold)
        {
            // 4. Line of Sight Check (Raycast): Ensure no environment objects block the view
            if (!Physics.Raycast(mainCamera.transform.position, directionToUI, distanceToPlayer, obstacleLayers))
            {
                SetVisibility(true);
            }
            else
            {
                SetVisibility(false); // Blocked by wall/environment
            }
        }
        else
        {
            SetVisibility(false); // Player is not looking directly at the enemy
        }
    }

    /// <summary>
    /// Toggles the CanvasGroup alpha to show or hide the health bar smoothly.
    /// </summary>
    /// <param name="isVisible">True to show the UI, false to hide.</param>
    private void SetVisibility(bool isVisible)
    {
        if (canvasGroup != null)
        {
            canvasGroup.alpha = isVisible ? 1f : 0f;
        }
    }
}