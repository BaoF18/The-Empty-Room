using System.Collections;
using UnityEngine;

/// <summary>
/// Coordinates the short completed-mission display across the task HUD and
/// mission journal, and plays the associated UI audio cues.
/// Attach this component to the TaskCanvas root.
/// </summary>
public sealed class MissionCompletionFeedback : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private TaskHudController taskHud;
    [SerializeField] private MissionJournalController missionJournal;

    private MissionManager missionManager;

    [Header("Completion display")]
    [SerializeField, Range(1f, 5f)] private float completedDisplaySeconds = 1f;

    [Header("Audio")]
    [SerializeField] private AudioClip missionCompletedClip;
    [SerializeField] private AudioClip newMissionClip;

    private Coroutine completionRoutine;
    private bool isShowingCompletion;
    private bool isDeferringMissionUnlocks;
    private string lastCueMissionId;
    private AudioClip lastPlayedCueClip;
    private float lastPlayedCueTime = -1f;
    private AudioSource fallbackAudioSource;

    private void Awake()
    {
        if (missionManager == null)
            missionManager = FindFirstObjectByType<MissionManager>();

        if (taskHud == null)
            taskHud = GetComponentInChildren<TaskHudController>(true);

        if (missionJournal == null)
            missionJournal = GetComponent<MissionJournalController>();

        fallbackAudioSource = GetComponent<AudioSource>();
    }

    private void OnEnable()
    {
        ResolveMissionManager();

        if (missionManager != null)
            missionManager.OnMissionStateChanged += HandleMissionStateChanged;
    }

    private void Start()
    {
        // Retry after the scene has finished creating its manager objects.
        if (missionManager == null)
        {
            ResolveMissionManager();
            if (missionManager != null)
                missionManager.OnMissionStateChanged += HandleMissionStateChanged;
        }
    }

    private void OnDisable()
    {
        if (missionManager != null)
            missionManager.OnMissionStateChanged -= HandleMissionStateChanged;

        if (completionRoutine != null)
        {
            StopCoroutine(completionRoutine);
            completionRoutine = null;
        }

        if (isDeferringMissionUnlocks && missionManager != null)
        {
            missionManager.EndMissionCompletionDisplay();
            isDeferringMissionUnlocks = false;
        }

        isShowingCompletion = false;
    }

    private void HandleMissionStateChanged(
        MissionProgress progress,
        MissionStateChangeReason reason)
    {
        if (progress == null)
            return;

        if (progress.State == MissionState.Completed)
        {
            if (reason == MissionStateChangeReason.Skipped)
                return;

            if (completionRoutine != null)
            {
                StopCoroutine(completionRoutine);
                completionRoutine = null;
            }

            missionManager?.BeginMissionCompletionDisplay();
            isDeferringMissionUnlocks = missionManager != null;

            completionRoutine = StartCoroutine(ShowCompletedMission(progress));
            return;
        }

        if (isShowingCompletion ||
            (progress.State != MissionState.Available && progress.State != MissionState.Active))
            return;

        StartCoroutine(PlayCueIfMissionAppears(progress.MissionId));
    }

    private IEnumerator ShowCompletedMission(MissionProgress completedProgress)
    {
        isShowingCompletion = true;
        taskHud?.ShowCompletedMission(completedProgress);
        missionJournal?.ShowCompletedMission(completedProgress);
        PlayCue(missionCompletedClip);

        yield return new WaitForSecondsRealtime(
            Mathf.Clamp(completedDisplaySeconds, 1f, 5f));

        // Signals were recorded during the display interval. Evaluate them now
        // so the next mission unlocks and activates only after the UI is ready.
        if (isDeferringMissionUnlocks)
        {
            missionManager.EndMissionCompletionDisplay();
            isDeferringMissionUnlocks = false;
        }

        isShowingCompletion = false;
        completionRoutine = null;
        taskHud?.ClearCompletedMission();
        missionJournal?.ClearCompletedMission();

        string nextMissionId = taskHud != null ? taskHud.DisplayedMissionId : null;
        if (!string.IsNullOrEmpty(nextMissionId) &&
            nextMissionId != completedProgress.MissionId)
        {
            lastCueMissionId = nextMissionId;
            PlayCue(newMissionClip);
        }
    }

    private IEnumerator PlayCueIfMissionAppears(string missionId)
    {
        // Let the HUD process its own mission-state callback before checking
        // which mission became visible.
        yield return null;

        if (isShowingCompletion ||
            taskHud == null ||
            taskHud.DisplayedMissionId != missionId ||
            lastCueMissionId == missionId)
        {
            yield break;
        }

        lastCueMissionId = missionId;
        PlayCue(newMissionClip);
    }

    private void PlayCue(AudioClip clip)
    {
        if (clip == null)
            return;

        if (lastPlayedCueClip == clip && Time.unscaledTime - lastPlayedCueTime < 0.05f)
            return;

        lastPlayedCueClip = clip;
        lastPlayedCueTime = Time.unscaledTime;

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX_2D(clip, 1f, AudioType.UI);
            return;
        }

        // Test scenes may not contain the global AudioManager prefab.
        if (fallbackAudioSource == null)
            fallbackAudioSource = gameObject.AddComponent<AudioSource>();

        fallbackAudioSource.playOnAwake = false;
        fallbackAudioSource.spatialBlend = 0f;
        fallbackAudioSource.PlayOneShot(clip);
    }

    private void ResolveMissionManager()
    {
        if (missionManager == null)
            missionManager = FindFirstObjectByType<MissionManager>();
    }
}
