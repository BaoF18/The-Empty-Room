using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Updates a UI Image fill amount to visually represent health.
/// Works identically for both Screen Space (Player) and World Space (Enemy) Canvases.
/// </summary>
public class HealthBarUI : MonoBehaviour
{
    [Header("UI References")]
    [Tooltip("The UI Image component representing the health bar. Image Type must be set to 'Filled'.")]
    [SerializeField] private Image healthFillImage;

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
}