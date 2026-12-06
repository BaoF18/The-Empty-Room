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

    [Header("Condition")]
    [SerializeField] private ObjectiveConditionType conditionType = ObjectiveConditionType.Signal;

    [Tooltip("Exact ItemDefinition.Id required when Condition Type is Inventory Contains.")]
    [SerializeField] private string requiredItemId;

    [Header("Completion")]
    [SerializeField] private List<string> completionSignals = new();
    [SerializeField] private SignalMatchMode completionMatchMode = SignalMatchMode.Any;

    public string Id => id;
    public string Title => title;
    public ObjectiveConditionType ConditionType => conditionType;
    public string RequiredItemId => requiredItemId;
    public IReadOnlyList<string> CompletionSignals => completionSignals;
    public SignalMatchMode CompletionMatchMode => completionMatchMode;
}
