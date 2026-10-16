using System;
using UnityEngine;

[CreateAssetMenu(
    fileName = "MissionEventChannel",
    menuName = "TER/Tasks/Mission Event Channel")]
public class MissionEventChannel : ScriptableObject
{
    public event Action<string> OnSignalRaised;

    public void Raise(string signalId)
    {
        if (string.IsNullOrEmpty(signalId)) return;
        OnSignalRaised?.Invoke(signalId);
    }
}
