using UnityEngine;
using UnityEngine.Events; // Bắt buộc phải có dòng này để dùng UnityEvent

public class DamageDealer : MonoBehaviour
{
    [Header("Damage Settings")]
    [Tooltip("The amount of damage to inflict upon the target.")]
    public float damageAmount = 20f;

    [Header("Events")]
    [Tooltip("Triggered when this object successfully deals damage to a valid target.")]
    public UnityEvent onDamageDealt;

    /// <summary>
    /// Triggered upon collision (ideal for traps, projectiles, or environmental hazards).
    /// </summary>
    private void OnTriggerEnter(Collider other)
    {

        // Verify if the collided object implements the IDamageable interface.
        IDamageable damageableTarget = other.GetComponent<IDamageable>();

        if (damageableTarget != null)
        {
            damageableTarget.TakeDamage(damageAmount, this.gameObject);
            onDamageDealt?.Invoke();
        }
    }

    /// <summary>
    /// Actively deals damage to a specific target (e.g., used in FSM for melee attacks).
    /// </summary>
    public void DealDamageTo(GameObject target)
    {
        // Check for IDamageable on the specific target.
        IDamageable damageableTarget = target.GetComponent<IDamageable>();

        if (damageableTarget != null)
        {
            damageableTarget.TakeDamage(damageAmount, this.gameObject);

            // Trigger side-effects (e.g., Audio, VFX) via the Inspector.
            onDamageDealt?.Invoke();
        }
    }
}