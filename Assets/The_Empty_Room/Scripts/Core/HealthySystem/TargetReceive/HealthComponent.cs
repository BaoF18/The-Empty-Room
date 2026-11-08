using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Manages entity health and broadcasts health changes via UnityEvents.
/// Can be attached to Players, Enemies, or destructible environment objects.
/// </summary>
public class HealthComponent : MonoBehaviour, IDamageable
{
    [Header("Health Configuration")]
    [Tooltip("The maximum health capacity of this entity.")]
    [SerializeField] private float maxHealth = 100f;
    private float currentHealth;

    [Header("UI & Effect Events (Drag & Drop in Inspector)")]
    [Tooltip("Fired whenever health changes. Passes a float (0.0 to 1.0) representing the current health percentage.")]
    public UnityEvent<float> OnHealthPercentChanged;

    [Tooltip("Fired when the entity takes damage. Useful for playing hit sounds or animations.")]
    public UnityEvent OnTakeDamage;

    [Tooltip("Fired when health reaches zero. Useful for triggering death animations or dropping loot.")]
    public UnityEvent OnDie;

    private bool isDead = false;

    private void Start()
    {
        currentHealth = maxHealth;
        // Broadcast initial health state to update UI upon spawning
        OnHealthPercentChanged?.Invoke(currentHealth / maxHealth);
    }

    /// <summary>
    /// Applies damage to the entity and triggers corresponding events.
    /// </summary>
    /// <param name="amount">The amount of damage to deduct.</param>
    /// <param name="damageSource">The GameObject that dealt the damage (optional).</param>
    public void TakeDamage(float amount, GameObject damageSource = null)
    {
        if (isDead) return;

        currentHealth -= amount;

        OnTakeDamage?.Invoke();
        OnHealthPercentChanged?.Invoke(currentHealth / maxHealth);

        if (currentHealth <= 0f)
        {
            currentHealth = 0f;
            Die();
        }
    }

    private void Die()
    {
        isDead = true;
        OnDie?.Invoke();
    }
}