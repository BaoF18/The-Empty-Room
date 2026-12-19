using UnityEngine;

public enum SceneBGMAction
{
    PlayPlaylist,
    StopBGM,
    KeepCurrent
}

/// <summary>
/// Place this component on a GameObject in a scene (e.g., Main Menu, Lobby, Gameplay)
/// to declaratively control background music when the scene loads.
/// </summary>
public class SceneBGMTrigger : MonoBehaviour
{
    [Header("Scene Music Policy")]
    [SerializeField] private SceneBGMAction actionOnStart = SceneBGMAction.PlayPlaylist;
    [SerializeField] private BGMPlaylistSO playlist;

    [Header("Transition Overrides")]
    [SerializeField] private bool overrideFadeDuration = false;
    [SerializeField, Min(0f)] private float customFadeDuration = 1.5f;
    [Tooltip("When false, entering a scene that uses the same playlist keeps the current track playing smoothly.")]
    [SerializeField] private bool restartIfSamePlaylist = false;

    private void Start()
    {
        Trigger();
    }

    public void Trigger()
    {
        if (actionOnStart == SceneBGMAction.KeepCurrent)
            return;

        BGMPlaylistController controller = BGMPlaylistController.EnsureInstance();
        float fadeOverride = overrideFadeDuration ? customFadeDuration : -1f;

        switch (actionOnStart)
        {
            case SceneBGMAction.PlayPlaylist:
                controller.PlayPlaylist(playlist, fadeOverride, restartIfSamePlaylist);
                break;

            case SceneBGMAction.StopBGM:
                controller.StopPlaylist(fadeOverride);
                break;
        }
    }
}
