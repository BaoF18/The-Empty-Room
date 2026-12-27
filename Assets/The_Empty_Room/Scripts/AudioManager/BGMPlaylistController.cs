using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Manages persistent background music playback across scenes using dual A/B AudioSources
/// for crossfading and a Fisher-Yates shuffle bag to prevent consecutive track repeats.
/// Integrates with AudioManager's managed volume system under AudioType.BGM.
/// </summary>
public class BGMPlaylistController : MonoBehaviour
{
    public event Action<BGMTrackEntry> OnTrackChanged;
    public event Action<BGMPlaylistSO> OnPlaylistChanged;

    private AudioSource deckA;
    private AudioSource deckB;
    private AudioSource activeDeck;
    private AudioSource fadingOutDeck;

    private BGMPlaylistSO currentPlaylist;
    private BGMTrackEntry currentTrack;
    private AudioClip lastPlayedClip;

    private readonly List<BGMTrackEntry> playbackQueue = new List<BGMTrackEntry>();
    private readonly List<BGMTrackEntry> playHistory = new List<BGMTrackEntry>();
    private const int MaxHistoryEntries = 32;
    private int queueIndex;
    private int historyIndex = -1;

    private bool isPaused;
    private bool isWaitingForDelay;
    private float delayRemaining;
    private float currentTrackElapsed;

    // Crossfade / fade-out state
    private bool isFading;
    private float fadeElapsed;
    private float fadeDuration;
    private float activeDeckStartVolume;
    private float activeDeckTargetVolume;
    private float fadingOutDeckStartVolume;
    private float activeDeckCurrentRawVolume;
    private float fadingOutDeckCurrentRawVolume;

    public BGMPlaylistSO CurrentPlaylist => currentPlaylist;
    public BGMTrackEntry CurrentTrack => currentTrack;
    public string CurrentTrackName => currentTrack != null ? currentTrack.DisplayName : string.Empty;
    public bool IsPaused => isPaused;
    public bool IsPlaying => activeDeck != null && activeDeck.isPlaying && !isPaused;

    /// <summary>
    /// Ensures a persistent BGMPlaylistController exists on the AudioManager singleton GameObject.
    /// </summary>
    public static BGMPlaylistController EnsureInstance()
    {
        AudioManager manager = AudioManager.EnsureInstance();
        return manager.BGM;
    }

    private void Awake()
    {
        EnsureDecksInitialized();
    }

    private void OnDestroy()
    {
        OnTrackChanged = null;
        OnPlaylistChanged = null;
    }

    private void Update()
    {
        if (isPaused)
            return;

        float dt = Time.unscaledDeltaTime;

        if (isFading)
        {
            UpdateFade(dt);
        }

        if (currentPlaylist == null)
            return;

        if (isWaitingForDelay)
        {
            delayRemaining -= dt;
            if (delayRemaining <= 0f)
            {
                isWaitingForDelay = false;
                AdvanceToNextTrack(currentPlaylist.CrossfadeDuration);
            }
            return;
        }

        if (activeDeck == null || activeDeck.clip == null)
            return;

        currentTrackElapsed += dt;

        // Trigger early crossfade when delayBetweenTracks is 0 and crossfadeDuration > 0.
        if (!isFading && currentPlaylist.DelayBetweenTracks <= 0f && currentPlaylist.CrossfadeDuration > 0f && activeDeck.isPlaying)
        {
            float clipLength = activeDeck.clip.length;
            float triggerWindow = Mathf.Min(currentPlaylist.CrossfadeDuration, clipLength * 0.45f);
            float remaining = clipLength - activeDeck.time;

            if (triggerWindow > 0.05f && remaining <= triggerWindow)
            {
                AdvanceToNextTrack(triggerWindow);
                return;
            }
        }

        // Detect natural track completion after the clip has started playing.
        if (currentTrackElapsed > 0.1f && !activeDeck.isPlaying)
        {
            HandleTrackEnded();
        }
    }

    /// <summary>
    /// Starts playing the specified playlist. If the same playlist is already active and
    /// restartIfSame is false, playback continues uninterrupted.
    /// </summary>
    public void PlayPlaylist(BGMPlaylistSO playlist, float fadeDurationOverride = -1f, bool restartIfSame = false)
    {
        EnsureDecksInitialized();

        if (playlist == null || !playlist.HasValidTracks())
        {
            StopPlaylist(fadeDurationOverride);
            return;
        }

        if (!restartIfSame && currentPlaylist == playlist && (IsPlaying || isWaitingForDelay || isFading))
            return;

        currentPlaylist = playlist;
        isPaused = false;
        isWaitingForDelay = false;
        delayRemaining = 0f;
        playHistory.Clear();
        historyIndex = -1;

        RebuildQueue(playlist, avoidImmediateRepeat: true);
        OnPlaylistChanged?.Invoke(currentPlaylist);

        float transitionDuration = fadeDurationOverride >= 0f
            ? fadeDurationOverride
            : playlist.CrossfadeDuration;

        AdvanceToNextTrack(transitionDuration);
    }

    /// <summary>
    /// Fades out and stops all background music playback.
    /// </summary>
    public void StopPlaylist(float fadeOutDuration = -1f)
    {
        EnsureDecksInitialized();

        bool hadPlaylist = currentPlaylist != null;
        float resolvedFade = fadeOutDuration >= 0f
            ? fadeOutDuration
            : (currentPlaylist != null ? currentPlaylist.CrossfadeDuration : 0.5f);

        currentPlaylist = null;
        currentTrack = default;
        playbackQueue.Clear();
        playHistory.Clear();
        queueIndex = 0;
        historyIndex = -1;
        isPaused = false;
        isWaitingForDelay = false;
        delayRemaining = 0f;

        if (hadPlaylist)
            OnPlaylistChanged?.Invoke(null);

        if (resolvedFade <= 0.01f)
        {
            StopDeckImmediate(deckA);
            StopDeckImmediate(deckB);
            activeDeck = null;
            fadingOutDeck = null;
            isFading = false;
            return;
        }

        // Stop any already fading-out deck so we can cleanly fade out the active deck.
        if (fadingOutDeck != null && fadingOutDeck != activeDeck)
        {
            StopDeckImmediate(fadingOutDeck);
        }

        if (activeDeck != null && activeDeck.isPlaying)
        {
            fadingOutDeck = activeDeck;
            fadingOutDeckStartVolume = activeDeckCurrentRawVolume;
            fadingOutDeckCurrentRawVolume = activeDeckCurrentRawVolume;
            activeDeck = null;
            activeDeckStartVolume = 0f;
            activeDeckTargetVolume = 0f;
            activeDeckCurrentRawVolume = 0f;

            fadeElapsed = 0f;
            fadeDuration = resolvedFade;
            isFading = true;
        }
        else
        {
            StopDeckImmediate(deckA);
            StopDeckImmediate(deckB);
            activeDeck = null;
            fadingOutDeck = null;
            isFading = false;
        }
    }

    /// <summary>
    /// Skips immediately to the next track in the active playlist.
    /// </summary>
    public void NextTrack(float fadeDurationOverride = -1f)
    {
        if (currentPlaylist == null)
            return;

        isPaused = false;
        isWaitingForDelay = false;
        delayRemaining = 0f;

        float transitionDuration = fadeDurationOverride >= 0f
            ? fadeDurationOverride
            : currentPlaylist.CrossfadeDuration;

        AdvanceToNextTrack(transitionDuration);
    }

    /// <summary>
    /// Navigates back to the previously played track in history, or wraps to another track in the playlist.
    /// </summary>
    public void PreviousTrack(float fadeDurationOverride = -1f)
    {
        if (currentPlaylist == null)
            return;

        isPaused = false;
        isWaitingForDelay = false;
        delayRemaining = 0f;

        float transitionDuration = fadeDurationOverride >= 0f
            ? fadeDurationOverride
            : currentPlaylist.CrossfadeDuration;

        if (historyIndex > 0)
        {
            historyIndex--;
            BGMTrackEntry previous = playHistory[historyIndex];
            if (previous != null && previous.IsValid)
            {
                StartTrackOnNextDeck(previous, transitionDuration);
                return;
            }
        }

        // No earlier history yet: wrap to the previous valid track in the current queue if available.
        if (playbackQueue.Count > 1)
        {
            int targetIndex = playbackQueue.Count - 1;
            if (currentTrack != null && playbackQueue[targetIndex].clip == currentTrack.clip)
                targetIndex = playbackQueue.Count - 2;

            BGMTrackEntry wrapped = playbackQueue[targetIndex];
            if (wrapped != null && wrapped.IsValid)
            {
                RecordHistoryEntry(wrapped);
                StartTrackOnNextDeck(wrapped, transitionDuration);
                return;
            }
        }

        if (currentTrack != null && currentTrack.IsValid)
        {
            StartTrackOnNextDeck(currentTrack, transitionDuration);
        }
    }

    public void Pause()
    {
        if (isPaused)
            return;

        isPaused = true;
        if (activeDeck != null && activeDeck.isPlaying)
            activeDeck.Pause();
        if (fadingOutDeck != null && fadingOutDeck.isPlaying)
            fadingOutDeck.Pause();
    }

    public void Resume()
    {
        if (!isPaused)
            return;

        isPaused = false;
        if (activeDeck != null && activeDeck.clip != null)
            activeDeck.UnPause();
        if (fadingOutDeck != null && fadingOutDeck.clip != null)
            fadingOutDeck.UnPause();
    }

    private void EnsureDecksInitialized()
    {
        if (deckA == null)
            deckA = CreateDeck("BGM_DeckA");
        if (deckB == null)
            deckB = CreateDeck("BGM_DeckB");
    }

    private AudioSource CreateDeck(string deckName)
    {
        GameObject child = new GameObject(deckName);
        child.transform.SetParent(transform, false);

        AudioSource source = child.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.dopplerLevel = 0f;
        source.priority = 0;

        AudioManager.SetManagedSourceVolume(source, 0f, AudioType.BGM);
        return source;
    }

    private void HandleTrackEnded()
    {
        if (currentPlaylist == null)
            return;

        StopDeckImmediate(activeDeck);

        if (queueIndex >= playbackQueue.Count && !currentPlaylist.LoopPlaylist)
        {
            currentPlaylist = null;
            currentTrack = default;
            OnPlaylistChanged?.Invoke(null);
            return;
        }

        if (currentPlaylist.DelayBetweenTracks > 0f)
        {
            isWaitingForDelay = true;
            delayRemaining = currentPlaylist.DelayBetweenTracks;
        }
        else
        {
            AdvanceToNextTrack(0f);
        }
    }

    private void AdvanceToNextTrack(float transitionDuration)
    {
        if (currentPlaylist == null)
            return;

        // If user stepped backward via PreviousTrack, replay forward through history first.
        if (historyIndex >= 0 && historyIndex < playHistory.Count - 1)
        {
            historyIndex++;
            BGMTrackEntry forwardTrack = playHistory[historyIndex];
            if (forwardTrack != null && forwardTrack.IsValid)
            {
                StartTrackOnNextDeck(forwardTrack, transitionDuration);
                return;
            }
        }

        if (!TryDequeueNextTrack(out BGMTrackEntry nextTrack))
        {
            StopPlaylist(0f);
            return;
        }

        RecordHistoryEntry(nextTrack);
        StartTrackOnNextDeck(nextTrack, transitionDuration);
    }

    private void RecordHistoryEntry(BGMTrackEntry track)
    {
        if (track == null || !track.IsValid)
            return;

        if (historyIndex >= 0 && historyIndex < playHistory.Count - 1)
        {
            playHistory.RemoveRange(historyIndex + 1, playHistory.Count - historyIndex - 1);
        }

        playHistory.Add(track);
        if (playHistory.Count > MaxHistoryEntries)
        {
            playHistory.RemoveAt(0);
        }

        historyIndex = playHistory.Count - 1;
    }

    private bool TryDequeueNextTrack(out BGMTrackEntry track)
    {
        track = default;

        if (currentPlaylist == null)
            return false;

        if (queueIndex >= playbackQueue.Count)
        {
            if (!currentPlaylist.LoopPlaylist)
                return false;

            RebuildQueue(currentPlaylist, avoidImmediateRepeat: true);
        }

        if (playbackQueue.Count == 0)
            return false;

        track = playbackQueue[queueIndex];
        queueIndex++;
        return track != null && track.IsValid;
    }

    private void RebuildQueue(BGMPlaylistSO playlist, bool avoidImmediateRepeat)
    {
        playlist.GetValidTracks(playbackQueue);
        queueIndex = 0;

        if (playbackQueue.Count <= 1 || playlist.PlaybackMode != BGMPlaybackMode.ShuffleBag)
            return;

        // Fisher-Yates shuffle
        for (int i = playbackQueue.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            BGMTrackEntry temp = playbackQueue[i];
            playbackQueue[i] = playbackQueue[j];
            playbackQueue[j] = temp;
        }

        // Prevent repeating the exact same track across shuffle bag boundaries
        if (avoidImmediateRepeat && lastPlayedClip != null && playbackQueue[0].clip == lastPlayedClip)
        {
            int swapIndex = UnityEngine.Random.Range(1, playbackQueue.Count);
            BGMTrackEntry temp = playbackQueue[0];
            playbackQueue[0] = playbackQueue[swapIndex];
            playbackQueue[swapIndex] = temp;
        }
    }

    private void StartTrackOnNextDeck(BGMTrackEntry track, float transitionDuration)
    {
        EnsureDecksInitialized();

        // Free any previously fading-out deck so it can be reused immediately.
        if (fadingOutDeck != null && fadingOutDeck != activeDeck)
        {
            StopDeckImmediate(fadingOutDeck);
        }

        AudioSource previousDeck = activeDeck;
        AudioSource nextDeck = (previousDeck == deckA) ? deckB : deckA;

        float previousRawVolume = activeDeckCurrentRawVolume;
        float targetRawVolume = Mathf.Clamp01(currentPlaylist.PlaylistVolume * Mathf.Clamp01(track.volumeScale));

        currentTrack = track;
        lastPlayedClip = track.clip;
        currentTrackElapsed = 0f;

        nextDeck.clip = track.clip;
        nextDeck.time = 0f;

        if (transitionDuration <= 0.01f)
        {
            StopDeckImmediate(previousDeck);

            activeDeck = nextDeck;
            fadingOutDeck = null;
            isFading = false;

            activeDeckCurrentRawVolume = targetRawVolume;
            fadingOutDeckCurrentRawVolume = 0f;
            AudioManager.SetManagedSourceVolume(activeDeck, targetRawVolume, AudioType.BGM);
            activeDeck.Play();
        }
        else
        {
            activeDeck = nextDeck;
            fadingOutDeck = (previousDeck != null && previousDeck.isPlaying) ? previousDeck : null;

            activeDeckStartVolume = 0f;
            activeDeckTargetVolume = targetRawVolume;
            activeDeckCurrentRawVolume = 0f;

            fadingOutDeckStartVolume = fadingOutDeck != null ? previousRawVolume : 0f;
            fadingOutDeckCurrentRawVolume = fadingOutDeckStartVolume;

            AudioManager.SetManagedSourceVolume(activeDeck, 0f, AudioType.BGM);
            activeDeck.Play();

            fadeElapsed = 0f;
            fadeDuration = transitionDuration;
            isFading = true;
        }

        OnTrackChanged?.Invoke(currentTrack);
    }

    private void UpdateFade(float dt)
    {
        fadeElapsed += dt;
        float t = fadeDuration > 0f ? Mathf.Clamp01(fadeElapsed / fadeDuration) : 1f;

        if (activeDeck != null)
        {
            activeDeckCurrentRawVolume = Mathf.Lerp(activeDeckStartVolume, activeDeckTargetVolume, t);
            AudioManager.SetManagedSourceVolume(activeDeck, activeDeckCurrentRawVolume, AudioType.BGM);
        }

        if (fadingOutDeck != null)
        {
            fadingOutDeckCurrentRawVolume = Mathf.Lerp(fadingOutDeckStartVolume, 0f, t);
            AudioManager.SetManagedSourceVolume(fadingOutDeck, fadingOutDeckCurrentRawVolume, AudioType.BGM);
        }

        if (t >= 1f)
        {
            isFading = false;
            if (fadingOutDeck != null)
            {
                StopDeckImmediate(fadingOutDeck);
                fadingOutDeck = null;
                fadingOutDeckCurrentRawVolume = 0f;
            }
        }
    }

    private void StopDeckImmediate(AudioSource deck)
    {
        if (deck == null)
            return;

        deck.Stop();
        deck.clip = null;
        AudioManager.SetManagedSourceVolume(deck, 0f, AudioType.BGM);
    }
}
