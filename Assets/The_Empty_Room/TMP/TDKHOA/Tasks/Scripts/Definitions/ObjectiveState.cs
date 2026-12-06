public enum ObjectiveState
{
    Locked = 0,
    Active = 2,
    Completed = 3,
    Failed = 4
}

// Keep explicit integer values to preserve serialized ObjectiveDefinition assets.
public enum ObjectiveConditionType
{
    Signal = 0,
    FlagSet = 4,
    InventoryContains = 5
}
