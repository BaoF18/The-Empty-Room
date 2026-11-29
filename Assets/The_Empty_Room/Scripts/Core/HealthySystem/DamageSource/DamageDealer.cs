using UnityEngine;
using UnityEngine.Events;
using TER.Items; // Required to access WeaponItemDefinition
using TER.EnemyAI.Base; // Required to access EnemyBase and Stun mechanics

public class DamageDealer : MonoBehaviour
{
    [Header("Damage Settings")]
    [Tooltip("The default damage inflicted. Used if weaponData is null (e.g., for generic traps).")]
    public float damageAmount = 20f;

    [Tooltip("Optional: Assign a WeaponItemDefinition to override the default damage and apply weapon-specific effects (like Stun).")]
    public WeaponItemDefinition weaponData;

    [Header("Events")]
    [Tooltip("Triggered when this object successfully deals damage or applies stun to a valid target.")]
    public UnityEvent onDamageDealt;
    [Header("Trigger Settings")]
    [Tooltip("Tắt đi nếu script trên quái đã tự gọi DealDamageTo() bằng code (VD: StaticDistance, SensoryBorrow).")]
    public bool damageOnTriggerEnter = true;

    /// <summary>
    /// Triggered upon physical collision (ideal for traps, projectiles, or environmental hazards).
    /// </summary>
    private void OnTriggerEnter(Collider other)
    {
        if (!damageOnTriggerEnter || other == null || other.isTrigger) return;
        ProcessHit(other.gameObject);
    }

    /// <summary>
    /// Actively deals damage to a specific target (e.g., called via Animation Events for melee attacks).
    /// </summary>
    public void DealDamageTo(GameObject target)
    {
        ProcessHit(target);
    }

    /// <summary>
    /// Centralized logic to evaluate the target and apply corresponding Damage and/or Stun.
    /// </summary>
    private void ProcessHit(GameObject target)
    {
        // In multiplayer, only the authoritative Server evaluates damage and stun to prevent client double-damage.
        if (Unity.Netcode.NetworkManager.Singleton != null &&
            Unity.Netcode.NetworkManager.Singleton.IsListening &&
            !Unity.Netcode.NetworkManager.Singleton.IsServer)
            return;

        EnemyBase owner = GetComponentInParent<EnemyBase>();
        if (owner != null)
        {
            HealthComponent ownerHealth = owner.GetComponent<HealthComponent>();
            if (ownerHealth != null && ownerHealth.IsDead)
                return;

            // Chặn friendly fire: quái không tự gây sát thương hoặc làm choáng quái khác
            if (target.GetComponentInParent<EnemyBase>() != null)
                return;
        }

        // 1. Determine active stats (Fallback to default damage if no weapon data is assigned)
        float finalDamage = weaponData != null ? weaponData.damageAmount : damageAmount;
        float finalStun = weaponData != null ? weaponData.stunDuration : 0f;

        bool hitSuccess = false;

        // 2. Apply Health Reduction (Supports both Player and Enemies via IDamageable)
        IDamageable damageableTarget = target.GetComponent<IDamageable>();
        if (damageableTarget == null)
            damageableTarget = target.GetComponentInParent<IDamageable>();

        if (damageableTarget != null && finalDamage > 0f)
        {
            damageableTarget.TakeDamage(finalDamage, this.gameObject);
            hitSuccess = true;
        }

        // 3. Apply Stun Effect (Specifically targeting AI systems inheriting from EnemyBase)
        if (finalStun > 0f)
        {
            EnemyBase enemy = target.GetComponent<EnemyBase>();
            if (enemy == null)
                enemy = target.GetComponentInParent<EnemyBase>();

            if (enemy != null)
            {
                enemy.ApplyStun(finalStun);
                hitSuccess = true;
            }
        }

        // 4. Trigger Callbacks and Audio on successful impact
        if (hitSuccess)
        {
            onDamageDealt?.Invoke();

            if (weaponData != null && weaponData.impactSound != null)
            {
                // Optionally play the assigned impact sound at the target's location
                // AudioSource.PlayClipAtPoint(weaponData.impactSound, target.transform.position);
                Debug.Log($"[DamageDealer] Played impact sound: {weaponData.impactSound.name}");
            }
        }
    }
}