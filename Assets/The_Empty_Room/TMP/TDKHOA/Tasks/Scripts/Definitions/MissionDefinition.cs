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

    [Header("Display")]
    [SerializeField] private string title;
    [TextArea(3, 8)]
    [SerializeField] private string description;
    [SerializeField] private Sprite icon;
    [SerializeField] private MissionCategory category = MissionCategory.Main;
    [SerializeField] private int sortOrder = 0;

    [Header("Journal & Notification")]
    [SerializeField] private bool showInJournal = true;
    [SerializeField] private bool notifyWhenAvailable = true;

    [Header("Objectives")]
    [SerializeField] private MissionCompletionMode completionMode = MissionCompletionMode.Sequential;
    [SerializeField] private List<ObjectiveDefinition> objectives = new();

    public string Id => id;
    public string Title => title;
    public string Description => description;
    public Sprite Icon => icon;
    public MissionCategory Category => category;
    public int SortOrder => sortOrder;
    public bool ShowInJournal => showInJournal;
    public bool NotifyWhenAvailable => notifyWhenAvailable;
    public MissionCompletionMode CompletionMode => completionMode;
    public IReadOnlyList<ObjectiveDefinition> Objectives => objectives;
}
