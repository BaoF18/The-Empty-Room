using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Carries damage amount and optional world-space attacker position for local feedback UI.
/// </summary>
public readonly struct DamageFeedbackInfo
{
    public readonly float DamageAmount;
    public readonly bool HasSourcePosition;
    public readonly Vector3 SourcePosition;

    public DamageFeedbackInfo(float damageAmount, bool hasSourcePosition, Vector3 sourcePosition)
    {
        DamageAmount = damageAmount;
        HasSourcePosition = hasSourcePosition;
        SourcePosition = sourcePosition;
    }
}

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

    [Header("Heal Events")]
    [Tooltip("Triggered when the entity successfully restores health.")]
    public UnityEvent OnHeal;

    [Tooltip("Fired when health reaches zero. Useful for triggering death animations or dropping loot.")]
    public UnityEvent OnDie;

    private bool isDead = false;
    private float respawnSafeUntilTime = 0f;
    public bool IsDead => isDead;
    public bool IsRespawnProtected => Time.time < respawnSafeUntilTime;
    public float RemainingRespawnSafety => Mathf.Max(0f, respawnSafeUntilTime - Time.time);
    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;

    // Sự kiện nội bộ hỗ trợ đồng bộ mạng trên Player
    public event Action<float> OnLocalHealRequested;
    public event Action<float> OnLocalDamageRequested;
    public event Action<float> OnServerHealthModified;

    /// <summary>
    /// Fired locally whenever damage is applied (single-player, host, or via owner RPC on clients).
    /// </summary>
    public event Action<DamageFeedbackInfo> OnDamageFeedback;

    /// <summary>
    /// Fired locally on the owning player when a heal item succeeds (single-player or server-confirmed multiplayer).
    /// </summary>
    public event Action<float> OnHealFeedback;

    /// <summary>
    /// Fired on the authoritative server when damage is applied, used to replicate directional feedback to owning clients.
    /// </summary>
    public event Action<DamageFeedbackInfo> OnServerDamageApplied;

    /// <summary>
    /// Cho phép PlayerSurvivalState chặn cái chết trực tiếp để chuyển sang trạng thái Gục ngã (Downed).
    /// Trả về true nếu đã xử lý chuyển sang Downed (không gọi Die ngay).
    /// </summary>
    public event Func<bool> OnBeforeDeath;

    public ulong LastAttackerClientId { get; private set; } = ulong.MaxValue;

    [HideInInspector] public bool isNetworkControlled = false;
    [HideInInspector] public bool isServerAuthority = true;
    [HideInInspector] public bool interceptDeathWithDowned = false;

    /// <summary>
    /// Đang gục hoặc đã chết theo vòng sinh tồn: sát thương thêm không trừ máu và không rút giờ chảy máu.
    /// </summary>
    [HideInInspector] public bool ignoreFurtherDamage = false;

    private void Awake()
    {
        currentHealth = maxHealth;
    }

    private void Start()
    {
        // Broadcast initial health state to update UI upon spawning
        if (maxHealth > 0f)
        {
            OnHealthPercentChanged?.Invoke(currentHealth / maxHealth);
        }
    }

    /// <summary>
    /// Applies damage to the entity and triggers corresponding events.
    /// </summary>
    public void TakeDamage(float amount, GameObject damageSource = null)
    {
        if (isDead || ignoreFurtherDamage || IsRespawnProtected || amount <= 0f) return;

        // Trong chế độ mạng, chỉ Host (Server) mới tính sát thương rồi đồng bộ về Client
        if (isNetworkControlled && !isServerAuthority)
        {
            OnLocalDamageRequested?.Invoke(amount);
            return;
        }

        // Player đứng trong khu vực Base an toàn tuyệt đối hoặc thang máy Exit đã khóa khởi hành -> miễn nhiễm sát thương
        if (CompareTag("Player") &&
            (TER.Combat.BaseSafeZone.IsPositionSafe(transform.position) || ElevatorTransition.IsAnyExitElevatorSealed))
            return;

        if (damageSource != null)
        {
            NetworkObject attackerNet = damageSource.GetComponentInParent<NetworkObject>();
            if (attackerNet != null)
                LastAttackerClientId = attackerNet.OwnerClientId;
        }

        currentHealth = Mathf.Clamp(currentHealth - amount, 0f, maxHealth);

        bool hasSourcePos = damageSource != null
            && damageSource != gameObject
            && (damageSource.transform.position - transform.position).sqrMagnitude > 0.0001f;
        Vector3 sourcePos = hasSourcePos ? damageSource.transform.position : Vector3.zero;
        DamageFeedbackInfo feedbackInfo = new DamageFeedbackInfo(amount, hasSourcePos, sourcePos);

        OnTakeDamage?.Invoke();
        OnHealthPercentChanged?.Invoke(currentHealth / maxHealth);
        OnServerHealthModified?.Invoke(currentHealth);
        OnServerDamageApplied?.Invoke(feedbackInfo);

        // Isolate optional UI feedback listeners so they can never interrupt damage sync or enemy attack coroutines.
        if (OnDamageFeedback != null)
        {
            try
            {
                OnDamageFeedback.Invoke(feedbackInfo);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
            }
        }

        if (currentHealth <= 0f)
        {
            if (OnBeforeDeath != null && OnBeforeDeath.Invoke())
                return;

            Die();
        }
    }

    public void ForceSetDeadState()
    {
        currentHealth = 0f;
        OnHealthPercentChanged?.Invoke(0f);
        OnServerHealthModified?.Invoke(0f);
        Die();
    }

    public void ReviveWithHealth(float restoreAmount)
    {
        isDead = false;
        currentHealth = Mathf.Clamp(restoreAmount, 1f, maxHealth);
        OnHeal?.Invoke();
        if (maxHealth > 0f)
        {
            OnHealthPercentChanged?.Invoke(currentHealth / maxHealth);
        }
        OnServerHealthModified?.Invoke(currentHealth);
    }

    private void Die()
    {
        if (isDead) return;
        isDead = true;
        respawnSafeUntilTime = 0f;
        OnDie?.Invoke();
    }

    /// <summary>
    /// Grants a temporary post-respawn safety window during which damage is ignored
    /// and enemies treat this entity as untargetable/unseen.
    /// </summary>
    public void GrantRespawnSafety(float duration)
    {
        if (duration <= 0f)
        {
            respawnSafeUntilTime = 0f;
            return;
        }

        respawnSafeUntilTime = Mathf.Max(respawnSafeUntilTime, Time.time + duration);
    }

    /// <summary>
    /// Immediately clears any active post-respawn safety window.
    /// </summary>
    public void ClearRespawnSafety()
    {
        respawnSafeUntilTime = 0f;
    }

    /// <summary>
    /// Restores health to the entity, capping at the maximum health value.
    /// </summary>
    public void Heal(float amount)
    {
        if (isDead || ignoreFurtherDamage || amount <= 0f) return;

        // Nếu là Client tự uống máu, cập nhật ngay UI của mình và gửi yêu cầu lên Host
        if (isNetworkControlled && !isServerAuthority)
        {
            currentHealth = Mathf.Clamp(currentHealth + amount, 0f, maxHealth);
            OnHeal?.Invoke();
            OnHealthPercentChanged?.Invoke(currentHealth / maxHealth);
            OnLocalHealRequested?.Invoke(amount);
            return;
        }

        currentHealth = Mathf.Clamp(currentHealth + amount, 0f, maxHealth);
        OnHeal?.Invoke();
        OnHealthPercentChanged?.Invoke(currentHealth / maxHealth);
        OnServerHealthModified?.Invoke(currentHealth);
    }

    /// <summary>
    /// Dispatches server-authoritative directional damage feedback on an owning client.
    /// </summary>
    public void RaiseRemoteDamageFeedback(float damageAmount, bool hasSourcePosition, Vector3 sourcePosition)
    {
        if (damageAmount <= 0f || OnDamageFeedback == null) return;
        try
        {
            OnDamageFeedback.Invoke(new DamageFeedbackInfo(damageAmount, hasSourcePosition, sourcePosition));
        }
        catch (Exception ex)
        {
            Debug.LogException(ex, this);
        }
    }

    /// <summary>
    /// Dispatches local heal VFX feedback (green screen flash) strictly for the owning player.
    /// </summary>
    public void RaiseLocalHealFeedback(float healedAmount)
    {
        if (healedAmount <= 0f || OnHealFeedback == null) return;
        try
        {
            OnHealFeedback.Invoke(healedAmount);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex, this);
        }
    }

    /// <summary>
    /// Đồng bộ máu từ Host (Server) truyền về máy Client
    /// </summary>
    public void ApplyNetworkHealth(float newHealth)
    {
        float clamped = Mathf.Clamp(newHealth, 0f, maxHealth);
        float prev = currentHealth;
        currentHealth = clamped;

        if (clamped < prev - 0.01f)
        {
            OnTakeDamage?.Invoke();
        }
        else if (clamped > prev + 0.01f)
        {
            OnHeal?.Invoke();
        }

        if (maxHealth > 0f)
        {
            OnHealthPercentChanged?.Invoke(currentHealth / maxHealth);
        }

        if (currentHealth <= 0f && !isDead)
        {
            if (!interceptDeathWithDowned)
                Die();
        }
        else if (currentHealth > 0f && isDead)
        {
            isDead = false;
        }
    }

    /// <summary>
    /// Khôi phục lại đầy máu khi qua tầng mới hoặc về sảnh
    /// </summary>
    public void ResetHealth()
    {
        isDead = false;
        currentHealth = maxHealth;
        if (maxHealth > 0f)
        {
            OnHealthPercentChanged?.Invoke(1f);
        }
        OnServerHealthModified?.Invoke(currentHealth);
    }


    /// <summary>
    /// Thiết lập máu gốc theo GDD (5.2) và nhân hệ số Độ khó (5.4: Easy x1.0, Medium x1.2, Hard x1.5)
    /// </summary>
    public void ConfigureGddStats(float baseHp, float multiplier)
    {
        if (baseHp <= 0f) baseHp = maxHealth;
        if (multiplier <= 0f) multiplier = 1f;

        maxHealth = Mathf.RoundToInt(baseHp * multiplier);
        currentHealth = maxHealth;
        isDead = false;

        if (maxHealth > 0f)
        {
            OnHealthPercentChanged?.Invoke(1f);
        }
    }
}