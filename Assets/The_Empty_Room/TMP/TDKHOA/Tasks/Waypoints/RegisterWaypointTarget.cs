using UnityEngine;

/// <summary>
/// Registers this transform as the target of the scene's TargetWaypoint.
/// Put this component on a target inside a prefab that is spawned at runtime.
/// </summary>
[DisallowMultipleComponent]
public sealed class RegisterWaypointTarget : MonoBehaviour
{
    private void Start()
    {
        TargetWaypoint waypoint = FindFirstObjectByType<TargetWaypoint>();

        if (waypoint == null)
        {
            Debug.LogWarning(
                $"[{nameof(RegisterWaypointTarget)}] No " +
                $"{nameof(TargetWaypoint)} was found in the scene.",
                this
            );
            return;
        }

        waypoint.SetTarget(transform);
    }
}
