using UnityEngine;

public sealed class MissionTriggerGroupActivator : MonoBehaviour
{
    [SerializeField] private MissionManager missionManager;
    [SerializeField] private string missionId;

    private SignalOnTrigger[] triggers;
    private bool subscribed;

    private void Awake()
    {
        if (missionManager == null)
            missionManager = FindFirstObjectByType<MissionManager>();

        triggers = GetComponentsInChildren<SignalOnTrigger>(true);
        SetTriggersActive(false);
    }

    private void OnEnable()
    {
        Subscribe();
        Refresh();
    }

    private void Start()
    {
        // MissionManager builds and evaluates progress during its own lifecycle.
        Subscribe();
        Refresh();
    }

    private void OnDisable()
    {
        if (missionManager != null && subscribed)
            missionManager.OnMissionStateChanged -= HandleMissionStateChanged;

        subscribed = false;
    }

    private void Subscribe()
    {
        if (missionManager == null)
            missionManager = FindFirstObjectByType<MissionManager>();

        if (missionManager == null || subscribed)
            return;

        missionManager.OnMissionStateChanged += HandleMissionStateChanged;
        subscribed = true;
    }

    private void HandleMissionStateChanged(
        MissionProgress progress,
        MissionStateChangeReason reason)
    {
        if (progress == null || progress.MissionId != missionId)
            return;

        SetTriggersActive(progress.State == MissionState.Active);
    }

    private void Refresh()
    {
        MissionProgress progress = missionManager != null
            ? missionManager.GetProgress(missionId)
            : null;

        SetTriggersActive(progress != null && progress.State == MissionState.Active);
    }

    private void SetTriggersActive(bool isActive)
    {
        if (triggers == null)
            triggers = GetComponentsInChildren<SignalOnTrigger>(true);

        foreach (SignalOnTrigger trigger in triggers)
            if (trigger != null && trigger.gameObject != gameObject)
                trigger.gameObject.SetActive(isActive);
    }
}
