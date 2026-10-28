using System;
using TMPro;
using UnityEngine;

public class ComputerMissionSignalOnWin : MonoBehaviour
{
    [SerializeField] private TerminalHackingManager hackingManager;
    [SerializeField] private MissionEventChannel eventChannel;
    [SerializeField] private string signalId = "lv4_computer_hacked";

    private TextMeshProUGUI passwordText;
    private bool signalSent;

    private void Awake()
    {
        if (hackingManager == null)
            hackingManager = GetComponentInChildren<TerminalHackingManager>(true);

        if (hackingManager != null)
            passwordText = hackingManager.passwordText;
    }

    private void Update()
    {
        if (signalSent || passwordText == null || eventChannel == null)
            return;

        if (passwordText.text.StartsWith("ACCESS GRANTED", StringComparison.Ordinal))
        {
            if (eventChannel != null)
                eventChannel.Raise(signalId);

            TER.Flags.GameFlagStore.FindActiveStore()?.Set(signalId);
            signalSent = true;
        }
    }
}