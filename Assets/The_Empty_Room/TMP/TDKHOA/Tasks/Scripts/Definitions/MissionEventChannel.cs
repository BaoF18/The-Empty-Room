using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "MissionEventChannel",
    menuName = "TER/Tasks/Mission Event Channel")]
public class MissionEventChannel : ScriptableObject
{
    private readonly HashSet<string> raisedSignalsThisFrame = new();
    private int lastRaisedFrame = -1;

    public event Action<string> OnSignalRaised;

    public bool Raise(string signalId)
    {
        if (string.IsNullOrEmpty(signalId)) return false;

        int currentFrame = Time.frameCount;
        if (lastRaisedFrame != currentFrame)
        {
            raisedSignalsThisFrame.Clear();
            lastRaisedFrame = currentFrame;
        }

        if (!raisedSignalsThisFrame.Add(signalId))
            return false;

        OnSignalRaised?.Invoke(signalId);
        return true;
    }
}
