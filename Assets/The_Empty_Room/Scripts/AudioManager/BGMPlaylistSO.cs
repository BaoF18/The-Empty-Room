using System;
using System.Collections.Generic;
using UnityEngine;

public enum BGMPlaybackMode
{
    ShuffleBag,
    Sequential
}

[Serializable]
public class BGMTrackEntry
{
    public AudioClip clip;
    [Tooltip("Optional display name for UI. Falls back to the AudioClip name when empty.")]
    public string displayName;
    [Range(0f, 1f)]
    [Tooltip("Per-track volume multiplier to balance loudness across tracks.")]
    public float volumeScale = 1f;

    public string DisplayName => !string.IsNullOrWhiteSpace(displayName)
        ? displayName
        : (clip != null ? clip.name : string.Empty);

    public bool IsValid => clip != null;
}

[CreateAssetMenu(fileName = "NewBGMPlaylist", menuName = "Audio/BGM Playlist")]
public class BGMPlaylistSO : ScriptableObject
{
    [Header("Tracks")]
    [SerializeField] private List<BGMTrackEntry> tracks = new List<BGMTrackEntry>();

    [Header("Playback Behavior")]
    [SerializeField] private BGMPlaybackMode playbackMode = BGMPlaybackMode.ShuffleBag;
    [SerializeField] private bool loopPlaylist = true;

    [Header("Transitions & Mix")]
    [Range(0f, 1f)]
    [SerializeField] private float playlistVolume = 1.0f;
    [Min(0f)]
    [Tooltip("Crossfade duration in seconds when switching playlists or overlapping tracks.")]
    [SerializeField] private float crossfadeDuration = 1.5f;
    [Min(0f)]
    [Tooltip("Silence gap in seconds between consecutive tracks in the same playlist. Set to 0 to crossfade directly between tracks.")]
    [SerializeField] private float delayBetweenTracks = 1.0f;

    public IReadOnlyList<BGMTrackEntry> Tracks => tracks;
    public BGMPlaybackMode PlaybackMode => playbackMode;
    public bool LoopPlaylist => loopPlaylist;
    public float PlaylistVolume => Mathf.Clamp01(playlistVolume);
    public float CrossfadeDuration => Mathf.Max(0f, crossfadeDuration);
    public float DelayBetweenTracks => Mathf.Max(0f, delayBetweenTracks);

    /// <summary>
    /// Returns true if the playlist contains at least one entry with a valid AudioClip.
    /// </summary>
    public bool HasValidTracks()
    {
        if (tracks == null || tracks.Count == 0)
            return false;

        for (int i = 0; i < tracks.Count; i++)
        {
            if (tracks[i] != null && tracks[i].IsValid)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Populates the target list with all valid tracks without allocating a new list.
    /// </summary>
    public void GetValidTracks(List<BGMTrackEntry> destination)
    {
        if (destination == null)
            return;

        destination.Clear();
        if (tracks == null)
            return;

        for (int i = 0; i < tracks.Count; i++)
        {
            if (tracks[i] != null && tracks[i].IsValid)
                destination.Add(tracks[i]);
        }
    }

    private void OnValidate()
    {
        playlistVolume = Mathf.Clamp01(playlistVolume);
        crossfadeDuration = Mathf.Max(0f, crossfadeDuration);
        delayBetweenTracks = Mathf.Max(0f, delayBetweenTracks);
    }
}
