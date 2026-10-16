using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class ObjectiveProgress
{
    public string ObjectiveId;
    public ObjectiveState State = ObjectiveState.Locked;
    public string FailReason;
    public List<string> ReceivedSignals = new();

    public bool IsTerminal =>
        State == ObjectiveState.Completed || State == ObjectiveState.Failed;
}
