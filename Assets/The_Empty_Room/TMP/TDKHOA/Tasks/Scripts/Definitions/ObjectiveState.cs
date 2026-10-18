using UnityEngine;

public enum ObjectiveState
{
    Locked = 0,
    Available = 1,
    Active = 2,
    Completed = 3,
    Failed = 4
}

public enum ObjectiveConditionType
{
    Signal = 0,
    Interact = 1,
    EnterZone = 2,
    MinigameWin = 3,
    FlagSet = 4,
    InventoryContains = 5
}
