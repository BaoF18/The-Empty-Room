using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "Mission",
    menuName = "TER/Tasks/Mission"
)]
public sealed class MissionDefinition : ScriptableObject
{
    [Header("Identity")]
    [SerializeField] private string id;

    [Header("Availability")]
    [SerializeField] private MissionActivation activation = MissionActivation.RequireAccept;
    [SerializeField] private List<string> requiredSignals = new();
    [SerializeField] private SignalMatchMode matchMode = SignalMatchMode.Any;
    [SerializeField] private bool persistProgressAcrossSceneLoads;

    [Header("Display")]
    [SerializeField] private string title;
    [TextArea(3, 8)]
    [SerializeField] private string description;
    [SerializeField] private MissionCategory category = MissionCategory.Main;
    [SerializeField] private int sortOrder = 0;

    [Header("Journal & Notification")]
    [SerializeField] private bool showInJournal = true;
    [SerializeField] private bool notifyWhenAvailable = true;

    [Header("Objectives")]
    [SerializeField] private MissionCompletionMode completionMode = MissionCompletionMode.Sequential;
    [SerializeField] private List<ObjectiveDefinition> objectives = new();

    [Header("Mission Completion Signal")]
    [Tooltip("Raised when this mission completes. Leave empty to use mission.completed.<Id>.")]
    [SerializeField] private string completionSignalId;

    public string Id => id;
    public MissionActivation Activation => activation;
    public IReadOnlyList<string> RequiredSignals => requiredSignals;
    public SignalMatchMode MatchMode => matchMode;
    public bool PersistProgressAcrossSceneLoads => persistProgressAcrossSceneLoads;
    public string Title => title;
    public string Description => description;
    public MissionCategory Category => category;
    public int SortOrder => sortOrder;
    public bool ShowInJournal => showInJournal;
    public bool NotifyWhenAvailable => notifyWhenAvailable;
    public MissionCompletionMode CompletionMode => completionMode;
    public IReadOnlyList<ObjectiveDefinition> Objectives => objectives;
    public string CompletionSignalId => completionSignalId;
}
