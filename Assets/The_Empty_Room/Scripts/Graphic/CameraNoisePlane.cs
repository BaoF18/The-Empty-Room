using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Self-registers a camera film-grain overlay Plane with <see cref="GraphicManager"/>
/// so it automatically syncs with the Film Grain setting and temporary minigame overrides
/// in both Singleplayer and Multiplayer without scene-wide searches.
/// Handles any spawn/load order (e.g. Netcode Player spawned before GraphicManager exists).
/// </summary>
public class CameraNoisePlane : MonoBehaviour
{
    private static readonly List<CameraNoisePlane> activeInstances = new List<CameraNoisePlane>();

    [Tooltip("Optional: Assign the noise Plane GameObject. Leave empty to use this GameObject.")]
    [SerializeField] private GameObject targetPlane;

    public GameObject PlaneObject => targetPlane != null ? targetPlane : gameObject;

    /// <summary>
    /// Exposes currently alive CameraNoisePlane instances so GraphicManager can sync
    /// with Players that spawned before GraphicManager was initialized (e.g. in Lobby/Netcode).
    /// </summary>
    public static IReadOnlyList<CameraNoisePlane> ActiveInstances => activeInstances;

    private void Awake()
    {
        if (!activeInstances.Contains(this))
        {
            activeInstances.Add(this);
        }

        if (GraphicManager.Instance != null)
        {
            GraphicManager.Instance.RegisterNoisePlane(PlaneObject);
        }
    }

    private void Start()
    {
        // Retry in Start in case GraphicManager initialized in Awake after this object
        if (GraphicManager.Instance != null)
        {
            GraphicManager.Instance.RegisterNoisePlane(PlaneObject);
        }
    }

    private void OnDestroy()
    {
        activeInstances.Remove(this);

        // Unregister only on destroy (not OnDisable) so GraphicManager can re-enable the Plane later.
        if (GraphicManager.Instance != null)
        {
            GraphicManager.Instance.UnregisterNoisePlane(PlaneObject);
        }
    }
}
