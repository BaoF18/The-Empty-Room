using UnityEngine;

public class ComputerMissionSignalOnWin : MonoBehaviour
{
    [SerializeField] private TerminalHackingManager hackingManager;
    [SerializeField] private MissionEventChannel eventChannel;
    [SerializeField] private string signalId = "lv4_computer_hacked";

    private bool signalSent;

    private void Awake()
    {
        if (hackingManager == null)
            hackingManager = GetComponentInChildren<TerminalHackingManager>(true);
    }

    private void OnEnable()
    {
        if (hackingManager == null)
            hackingManager = GetComponentInChildren<TerminalHackingManager>(true);

        if (hackingManager != null)
        {
            hackingManager.OnTerminalCompleted += HandleTerminalCompleted;

            if (hackingManager.IsTerminalCompleted)
                HandleTerminalCompleted();
        }
    }

    private void OnDisable()
    {
        if (hackingManager != null)
            hackingManager.OnTerminalCompleted -= HandleTerminalCompleted;
    }

    private void HandleTerminalCompleted()
    {
        if (signalSent || string.IsNullOrEmpty(signalId))
            return;

        signalSent = true;

        if (eventChannel != null)
            eventChannel.Raise(signalId);

        TER.Flags.GameFlagStore.FindActiveStore()?.Set(signalId);
    }
}