using System;
using UnityEngine;

namespace TER.UI.HealthBars
{
    /// <summary>
    /// Drop-in adapter that connects any entity with a HealthComponent (enemies, bosses, destructibles, NPCs)
    /// to the centralized Screen-Space HealthBarManager. Works identically in Singleplayer and Multiplayer.
    /// </summary>
    [DisallowMultipleComponent]
    public class HealthBarTarget : MonoBehaviour, IHealthBarTarget
    {
        [Header("Health Source")]
        [Tooltip("Auto-resolved on this object or its parents/children when left unassigned.")]
        [SerializeField] private HealthComponent healthComponent;

        [Header("Anchor & Line of Sight")]
        [Tooltip("Optional transform placed above the entity's head. When unassigned, auto-uses the legacy World-Space health bar position (if present) or the visible mesh top.")]
        [SerializeField] private Transform headAnchor;

        [Tooltip("Additional world-space height (meters) added above Head Anchor or auto-detected mesh top.")]
        [SerializeField] private float extraVerticalOffset = 0.22f;

        [Tooltip("When Head Anchor is empty, reuse the position of any legacy World-Space health bar on this prefab as the exact head anchor.")]
        [SerializeField] private bool reuseLegacyWorldBarPosition = true;

        [Tooltip("Safety cap (meters above root feet) for auto-detected anchor height so oversized colliders/meshes cannot push the bar into the ceiling (0 = no cap).")]
        [Min(0f)]
        [SerializeField] private float maxAutoAnchorHeight = 2.6f;

        [Tooltip("Fallback world-space height offset used when no anchor, renderer, or collider is available.")]
        [SerializeField] private Vector3 fallbackAnchorOffset = new Vector3(0f, 2.0f, 0f);

        [Tooltip("Fallback chest height (meters) used for line-of-sight checks when no Collider is present.")]
        [SerializeField] private float fallbackLosHeight = 1.15f;

        [Header("Presentation")]
        [SerializeField] private HealthBarStyle style = HealthBarStyle.Standard;

        [Tooltip("Optional display name shown on Elite or Boss health bars.")]
        [SerializeField] private string displayName = string.Empty;

        [Tooltip("Optional maximum visibility distance in meters (0 = use HealthBarManager default).")]
        [Min(0f)]
        [SerializeField] private float maxVisibilityDistanceOverride = 0f;

        [Header("Legacy Migration Safety")]
        [Tooltip("Automatically disables legacy World-Space HealthBarUI components on this entity to prevent duplicate bars during migration.")]
        [SerializeField] private bool disableLegacyWorldHealthBars = true;

        private Collider cachedBodyCollider;
        private Renderer cachedBodyRenderer;
        private Transform cachedLegacyAnchor;
        private float cachedNormalizedHealth = 1f;
        private float lastDamagedTime = -999f;
        private bool isSuppressed;
        private bool isSubscribed;

        public Transform TargetTransform => healthComponent != null ? healthComponent.transform : transform;
        public float HealthNormalized => cachedNormalizedHealth;
        public bool IsAlive => healthComponent != null ? !healthComponent.IsDead && cachedNormalizedHealth > 0f : cachedNormalizedHealth > 0f;
        public bool IsSuppressed => isSuppressed;
        public float LastDamagedTime => lastDamagedTime;
        public HealthBarStyle Style => style;
        public string DisplayName => displayName;
        public float MaxVisibilityDistanceOverride => maxVisibilityDistanceOverride;

        public event Action<IHealthBarTarget> OnHealthChanged;
        public event Action<IHealthBarTarget> OnDamaged;
        public event Action<IHealthBarTarget> OnTargetDied;

        private void Awake()
        {
            ResolveReferences();

            if (disableLegacyWorldHealthBars)
            {
                DisableLegacyWorldSpaceBars();
            }
        }

        private void OnEnable()
        {
            ResolveReferences();
            SubscribeHealthEvents();
            SyncHealthFromComponent();
            HealthBarManager.Register(this);
        }

        private void Start()
        {
            // Re-sync after HealthComponent.Awake/Start in case script execution order differed
            SyncHealthFromComponent();
        }

        private void OnDisable()
        {
            HealthBarManager.Unregister(this);
            UnsubscribeHealthEvents();
        }

        private void OnDestroy()
        {
            HealthBarManager.Unregister(this);
            UnsubscribeHealthEvents();
        }

        /// <summary>
        /// Temporarily suppresses or restores the health bar (e.g., while an enemy is submerged or invisible).
        /// </summary>
        public void SetSuppressed(bool suppressed)
        {
            isSuppressed = suppressed;
        }

        /// <summary>
        /// Updates the display name at runtime (useful for dynamically named elites or bosses).
        /// </summary>
        public void SetDisplayName(string newName)
        {
            displayName = newName ?? string.Empty;
        }

        public Vector3 GetWorldAnchorPosition()
        {
            if (headAnchor != null)
            {
                Vector3 pos = headAnchor.position;
                pos.y += extraVerticalOffset;
                return pos;
            }

            // Reuse the hand-placed position of the legacy World-Space health bar when available
            if (reuseLegacyWorldBarPosition && cachedLegacyAnchor != null)
            {
                return cachedLegacyAnchor.position;
            }

            Vector3 anchor;
            if (cachedBodyRenderer != null && cachedBodyRenderer.enabled)
            {
                Bounds b = cachedBodyRenderer.bounds;
                anchor = new Vector3(b.center.x, b.max.y + extraVerticalOffset, b.center.z);
            }
            else if (cachedBodyCollider != null && cachedBodyCollider.enabled)
            {
                Bounds b = cachedBodyCollider.bounds;
                anchor = new Vector3(b.center.x, b.max.y + extraVerticalOffset, b.center.z);
            }
            else
            {
                anchor = TargetTransform.position + fallbackAnchorOffset;
            }

            if (maxAutoAnchorHeight > 0f)
            {
                float maxY = TargetTransform.position.y + maxAutoAnchorHeight;
                if (anchor.y > maxY)
                    anchor.y = maxY;
            }

            return anchor;
        }

        public Vector3 GetWorldLineOfSightPoint()
        {
            if (cachedBodyRenderer != null && cachedBodyRenderer.enabled)
            {
                return cachedBodyRenderer.bounds.center;
            }

            if (cachedBodyCollider != null && cachedBodyCollider.enabled)
            {
                return cachedBodyCollider.bounds.center;
            }

            Vector3 pos = TargetTransform.position;
            pos.y += fallbackLosHeight;
            return pos;
        }

        private void ResolveReferences()
        {
            if (healthComponent == null)
            {
                healthComponent = GetComponent<HealthComponent>();
                if (healthComponent == null)
                    healthComponent = GetComponentInParent<HealthComponent>();
                if (healthComponent == null)
                    healthComponent = GetComponentInChildren<HealthComponent>(true);
            }

            Transform root = TargetTransform;

            // Prefer the largest visible SkinnedMeshRenderer / MeshRenderer (accurate to the actual character model)
            if (cachedBodyRenderer == null)
            {
                Renderer bestRenderer = null;
                float bestScore = -1f;
                Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer r = renderers[i];
                    if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
                        continue;

                    // Prefer SkinnedMeshRenderer over small prop meshes
                    float score = r.bounds.size.y + (r is SkinnedMeshRenderer ? 10f : 0f);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestRenderer = r;
                    }
                }
                cachedBodyRenderer = bestRenderer;
            }

            if (cachedBodyCollider == null)
            {
                Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < colliders.Length; i++)
                {
                    Collider col = colliders[i];
                    if (col != null && !col.isTrigger)
                    {
                        cachedBodyCollider = col;
                        break;
                    }
                }
            }
        }

        private void SubscribeHealthEvents()
        {
            if (isSubscribed || healthComponent == null)
                return;

            healthComponent.OnHealthPercentChanged.AddListener(HandleHealthPercentChanged);
            healthComponent.OnTakeDamage.AddListener(HandleTakeDamage);
            healthComponent.OnDie.AddListener(HandleDie);
            isSubscribed = true;
        }

        private void UnsubscribeHealthEvents()
        {
            if (!isSubscribed || healthComponent == null)
                return;

            healthComponent.OnHealthPercentChanged.RemoveListener(HandleHealthPercentChanged);
            healthComponent.OnTakeDamage.RemoveListener(HandleTakeDamage);
            healthComponent.OnDie.RemoveListener(HandleDie);
            isSubscribed = false;
        }

        private void SyncHealthFromComponent()
        {
            if (healthComponent == null)
                return;

            float maxHp = healthComponent.MaxHealth;
            cachedNormalizedHealth = maxHp > 0f
                ? Mathf.Clamp01(healthComponent.CurrentHealth / maxHp)
                : 1f;

            OnHealthChanged?.Invoke(this);
        }

        private void HandleHealthPercentChanged(float normalizedHealth)
        {
            float clamped = Mathf.Clamp01(normalizedHealth);
            if (clamped < cachedNormalizedHealth - 0.0001f)
            {
                lastDamagedTime = Time.time;
            }

            cachedNormalizedHealth = clamped;
            OnHealthChanged?.Invoke(this);
        }

        private void HandleTakeDamage()
        {
            lastDamagedTime = Time.time;
            OnDamaged?.Invoke(this);
        }

        private void HandleDie()
        {
            cachedNormalizedHealth = 0f;
            OnHealthChanged?.Invoke(this);
            OnTargetDied?.Invoke(this);
        }

        private void DisableLegacyWorldSpaceBars()
        {
            Transform root = TargetTransform;
            HealthBarUI[] legacyBars = root.GetComponentsInChildren<HealthBarUI>(true);
            for (int i = 0; i < legacyBars.Length; i++)
            {
                HealthBarUI legacy = legacyBars[i];
                if (legacy == null) continue;

                Canvas parentCanvas = legacy.GetComponentInParent<Canvas>();
                if (parentCanvas != null && parentCanvas.renderMode == RenderMode.WorldSpace)
                {
                    if (cachedLegacyAnchor == null)
                        cachedLegacyAnchor = legacy.transform;

                    parentCanvas.gameObject.SetActive(false);
                }
            }
        }
    }
}
