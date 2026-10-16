using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class TaskHudController : MonoBehaviour
{
    [Header("Managers")]
    [SerializeField] private MissionManager missionManager;
    [SerializeField] private ObjectiveManager objectiveManager;

    [Header("HUD")]
    [SerializeField] private GameObject taskPanel;
    [SerializeField] private float expandedPanelWidth = 500f;
    [SerializeField] private float collapsedPanelWidth = 68f;
    [SerializeField] private TMP_Text missionTitle;
    [SerializeField] private GameObject objectiveList;
    [SerializeField] private TMP_Text objectiveRowTemplate;
    [SerializeField] private RectTransform arrow;

    [Header("Arrow rotation")]
    [SerializeField] private float collapsedAngle;
    [SerializeField] private float expandedAngle = -90f;

    [Header("Behavior")]
    [SerializeField] private float autoCollapseSeconds = 10f;

    private readonly List<TMP_Text> objectiveRows = new();
    private bool isExpanded;
    private Coroutine collapseRoutine;

    private void Awake()
    {
        // ObjectiveText được dùng làm mẫu, không hiện như một dòng thật.
        objectiveRowTemplate.gameObject.SetActive(false);
        SetExpanded(false);
    }

    private void OnEnable()
    {
        if (missionManager != null)
        {
            missionManager.OnMissionStateChanged += HandleMissionStateChanged;
            missionManager.OnPinnedChanged += Refresh;
        }

        if (objectiveManager != null)
        {
            objectiveManager.OnObjectiveStateChanged += HandleObjectiveChanged;
            objectiveManager.OnCurrentObjectiveChanged += HandleCurrentObjectiveChanged;
        }

        Refresh();
    }

    private void Start()
    {
        // MissionManager initializes OnStart rules in Awake, so refresh once
        // more after all scene objects have completed their Awake calls.
        Refresh();

        if (taskPanel != null && taskPanel.activeSelf)
            ShowNewMissionTemporarily();
    }

    private void OnDisable()
    {
        if (missionManager != null)
        {
            missionManager.OnMissionStateChanged -= HandleMissionStateChanged;
            missionManager.OnPinnedChanged -= Refresh;
        }

        if (objectiveManager != null)
        {
            objectiveManager.OnObjectiveStateChanged -= HandleObjectiveChanged;
            objectiveManager.OnCurrentObjectiveChanged -= HandleCurrentObjectiveChanged;
        }

        StopCollapseTimer();
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame)
            ToggleExpanded();
    }

    private void HandleMissionStateChanged(
        MissionProgress progress,
        MissionStateChangeReason reason)
    {
        Refresh();

        if (progress != null &&
            (progress.State == MissionState.Active || progress.State == MissionState.Available))
            ShowNewMissionTemporarily();
    }

    private void HandleObjectiveChanged(
        MissionProgress progress,
        ObjectiveProgress objective)
    {
        Refresh();
    }

    private void HandleCurrentObjectiveChanged(
        MissionProgress progress,
        ObjectiveProgress objective)
    {
        Refresh();
    }

    private void Refresh()
    {
        if (missionManager == null || taskPanel == null)
            return;

        MissionProgress progress = missionManager.GetDefaultFocusMission();

        // Allow Available missions to appear too. This supports OnStart rules
        // and missions that are waiting for player acceptance.
        if (progress == null)
        {
            List<MissionProgress> availableMissions =
                missionManager.GetMissionsByState(MissionState.Available);

            if (availableMissions.Count > 0)
                progress = availableMissions[0];
        }

        if (progress == null)
        {
            taskPanel.SetActive(false);
            return;
        }

        MissionDefinition definition =
            missionManager.GetDefinition(progress.MissionId);

        if (definition == null)
        {
            taskPanel.SetActive(false);
            return;
        }

        taskPanel.SetActive(true);
        missionTitle.text = definition.Title;

        BuildObjectiveRows(progress, definition);
    }

    private void BuildObjectiveRows(
        MissionProgress progress,
        MissionDefinition definition)
    {
        int index = 0;
        bool isSequential =
            definition.CompletionMode == MissionCompletionMode.Sequential;
        bool hasObjectiveProgress =
            progress.Objectives != null && progress.Objectives.Count > 0;

        foreach (ObjectiveDefinition objective in definition.Objectives)
        {
            if (objective == null)
                continue;

            TMP_Text row = GetOrCreateRow(index);
            ObjectiveProgress objectiveProgress =
                FindProgress(progress, objective.Id);

            // Sequential missions reveal objectives as they become available.
            // Keep completed/failed rows visible, but hide objectives that are
            // still waiting for their turn. Parallel missions show every row.
            // Available missions have not been initialized by ObjectiveManager
            // yet, so their progress list is empty. In that case reveal only
            // the first sequential objective until the mission is accepted.
            if (isSequential && !hasObjectiveProgress && index > 0)
                continue;

            if (isSequential &&
                objectiveProgress != null &&
                objectiveProgress.State == ObjectiveState.Locked)
            {
                continue;
            }

            row.text = FormatObjective(objective, objectiveProgress);
            row.gameObject.SetActive(true);
            index++;
        }

        for (int i = index; i < objectiveRows.Count; i++)
            objectiveRows[i].gameObject.SetActive(false);
    }

    private TMP_Text GetOrCreateRow(int index)
    {
        while (objectiveRows.Count <= index)
        {
            TMP_Text row = Instantiate(objectiveRowTemplate, objectiveList.transform);
            row.gameObject.SetActive(false);
            row.name = $"ObjectiveRow_{objectiveRows.Count + 1}";
            objectiveRows.Add(row);
        }

        return objectiveRows[index];
    }

    private static ObjectiveProgress FindProgress(
        MissionProgress mission,
        string objectiveId)
    {
        if (mission.Objectives == null)
            return null;

        foreach (ObjectiveProgress objective in mission.Objectives)
        {
            if (objective.ObjectiveId == objectiveId)
                return objective;
        }

        return null;
    }

    private static string FormatObjective(
        ObjectiveDefinition definition,
        ObjectiveProgress progress)
    {
        string title = definition.Title;

        if (progress == null)
            return $"[ ] {title}";

        return progress.State switch
        {
            ObjectiveState.Completed => $"[x] <s>{title}</s>",
            ObjectiveState.Failed => $"[X] <s>{title}</s>",
            ObjectiveState.Locked => $"<color=#A0A0A0>[ ] {title}</color>",
            ObjectiveState.Available => $"[ ] {title}",
            ObjectiveState.Active => $"[ ] {title}",
            _ => $"[ ] {title}"
        };
    }

    private void ToggleExpanded()
    {
        if (taskPanel == null || !taskPanel.activeSelf)
            return;

        StopCollapseTimer();
        SetExpanded(!isExpanded);
    }

    private void ShowNewMissionTemporarily()
    {
        StopCollapseTimer();
        SetExpanded(true);
        collapseRoutine = StartCoroutine(CollapseAfterDelay());
    }

    private IEnumerator CollapseAfterDelay()
    {
        yield return new WaitForSeconds(autoCollapseSeconds);
        SetExpanded(false);
        collapseRoutine = null;
    }

    private void StopCollapseTimer()
    {
        if (collapseRoutine == null)
            return;

        StopCoroutine(collapseRoutine);
        collapseRoutine = null;
    }

    private void SetExpanded(bool expanded)
    {
        isExpanded = expanded;

        if (taskPanel != null && taskPanel.transform is RectTransform panelRect)
        {
            Vector2 size = panelRect.sizeDelta;
            size.x = expanded ? expandedPanelWidth : collapsedPanelWidth;
            panelRect.sizeDelta = size;
        }

        if (missionTitle != null)
            missionTitle.gameObject.SetActive(expanded);

        if (objectiveList != null)
            objectiveList.SetActive(expanded);

        if (arrow != null)
            arrow.localRotation = Quaternion.Euler(
                0f, 0f, expanded ? expandedAngle : collapsedAngle);
    }
}
