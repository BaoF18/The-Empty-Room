using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class MissionProgress
{
    public string MissionId;
    public MissionState State;
    public string FailReason;

    public float UnlockedAt;
    public float CompletedAt;
    public string UnlockedBySignal;
    public List<ObjectiveProgress> Objectives = new();

    public MissionProgress(string missionId)
    {
        MissionId = missionId;
        State = MissionState.Locked;
    }

    public bool IsTerminal =>
        State == MissionState.Completed || State == MissionState.Failed;
}
