using UnityEngine;

public enum MissionState
{
    Locked,
    Active,
    Completed,
    Failed
}

public enum MissionActivation
{
    OnStart = 0,     // Activates immediately when MissionManager starts
    AutoActive = 1   // Activates automatically when required signals are satisfied
}

public enum SignalMatchMode
{
    Any,
    All
}

public enum MissionStateChangeReason
{
    AutoActivated,
    Completed,
    Failed,
    Skipped
}

public enum MissionCompletionMode
{
    Sequential = 0,
    Parallel = 1
}

