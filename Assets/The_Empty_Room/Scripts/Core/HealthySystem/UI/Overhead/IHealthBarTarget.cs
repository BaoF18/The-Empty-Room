using System;
using UnityEngine;

namespace TER.UI.HealthBars
{
    /// <summary>
    /// Visual tier of a health bar target.
    /// </summary>
    public enum HealthBarStyle
    {
        /// <summary>Compact 2D overhead bar for standard enemies or destructible objects.</summary>
        Standard = 0,

        /// <summary>Slightly wider overhead bar with optional display name for elite enemies.</summary>
        Elite = 1,

        /// <summary>Pinned HUD bar at the top of the screen for bosses (falls back to overhead if no boss view is assigned).</summary>
        Boss = 2
    }

    /// <summary>
    /// Decoupled contract between any damageable entity (enemy, boss, destructible prop, NPC)
    /// and the centralized Screen-Space health bar UI system.
    /// </summary>
    public interface IHealthBarTarget
    {
        /// <summary>Root transform of the entity (used to ignore self-colliders during line-of-sight checks).</summary>
        Transform TargetTransform { get; }

        /// <summary>Current normalized health value in [0, 1].</summary>
        float HealthNormalized { get; }

        /// <summary>True while the entity is alive and eligible to show a health bar.</summary>
        bool IsAlive { get; }

        /// <summary>True when the entity explicitly suppresses its health bar (e.g., submerged, invisible, or cutscene).</summary>
        bool IsSuppressed { get; }

        /// <summary>Time.time when this entity last took damage (negative if never damaged).</summary>
        float LastDamagedTime { get; }

        /// <summary>Visual presentation style for this target.</summary>
        HealthBarStyle Style { get; }

        /// <summary>Optional label shown on Elite or Boss health bars.</summary>
        string DisplayName { get; }

        /// <summary>Optional max distance override in meters (<= 0 uses HealthBarManager default).</summary>
        float MaxVisibilityDistanceOverride { get; }

        /// <summary>Returns the world-space position above the entity where the overhead bar should anchor.</summary>
        Vector3 GetWorldAnchorPosition();

        /// <summary>Returns a chest/center world-space position used for unobstructed line-of-sight checks.</summary>
        Vector3 GetWorldLineOfSightPoint();

        /// <summary>Raised whenever normalized health changes.</summary>
        event Action<IHealthBarTarget> OnHealthChanged;

        /// <summary>Raised whenever the entity takes damage.</summary>
        event Action<IHealthBarTarget> OnDamaged;

        /// <summary>Raised when the entity dies.</summary>
        event Action<IHealthBarTarget> OnTargetDied;
    }
}
