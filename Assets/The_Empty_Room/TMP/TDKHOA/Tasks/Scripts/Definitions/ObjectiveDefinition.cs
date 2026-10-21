using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "Objective",
    menuName = "TER/Tasks/Objective")]
public class ObjectiveDefinition : ScriptableObject
{
    [Header("Identity")]
    [SerializeField] private string id;
    [SerializeField] private string title;
    [TextArea(2, 4)]
    [SerializeField] private string description;

    [Header("Rules")]
    [SerializeField] private bool isOptional;
    [SerializeField] private ObjectiveConditionType conditionType = ObjectiveConditionType.Signal;


    [Tooltip("Exact ItemDefinition.Id required when Condition Type is Inventory Contains.")]
    [SerializeField] private string requiredItemId;

    [Header("Completion")]
    [SerializeField] private List<string> completionSignals = new();
    [SerializeField] private SignalMatchMode completionMatchMode = SignalMatchMode.Any;

    [Header("Failure (optional)")]
    [SerializeField] private List<string> failSignals = new();
    [SerializeField] private SignalMatchMode failMatchMode = SignalMatchMode.Any;

    public string Id => id;
    public string Title => title;
    public string Description => description;
    public bool IsOptional => isOptional;
    public ObjectiveConditionType ConditionType => conditionType;
    public string RequiredItemId => requiredItemId;
    public IReadOnlyList<string> CompletionSignals => completionSignals;
    public SignalMatchMode CompletionMatchMode => completionMatchMode;
    public IReadOnlyList<string> FailSignals => failSignals;
    public SignalMatchMode FailMatchMode => failMatchMode;
}
