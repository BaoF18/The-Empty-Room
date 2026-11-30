using UnityEngine;

public enum MissionState
{
    Locked,
    Available,
    Active,
    Completed,
    Failed
}

public enum MissionCategory
{
    Main,
    Side,
    Secret
}

public enum MissionActivation
{
    OnStart,        // Mở ngay khi manager Awake, không cần signal
    AutoActive,     // Có signal -> Available -> Active luôn
    RequireAccept   // Có signal -> Available, chờ player bấm nhận
}

public enum SignalMatchMode
{
    Any,
    All
}

public enum MissionStateChangeReason
{
    Unlocked,       // Locked -> Available
    Accepted,       // Available -> Active (player bấm)
    AutoActivated,  // Available -> Active (tự động)
    Completed,
    Failed,
    Skipped
}
public enum MissionCompletionMode
{
    Sequential = 0,
    Parallel = 1
}

