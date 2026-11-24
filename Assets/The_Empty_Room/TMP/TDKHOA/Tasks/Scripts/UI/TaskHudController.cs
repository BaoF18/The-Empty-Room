using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class TaskHudController : MonoBehaviour
{
    [Header("Managers")]
    [SerializeField] private MissionManager missionManager;
    [SerializeField] private ObjectiveManager objectiveManager;

    [Header("HUD")]
    [SerializeField] private GameObject taskPanel;
    [SerializeField] private float minExpandedPanelWidth = 380f;
    [SerializeField] private float maxExpandedPanelWidth = 540f;
    [SerializeField] private float expandedPanelPadding = 24f;
    [SerializeField] private float collapsedPanelWidth = 68f;
    [SerializeField] private TMP_Text missionTitle;
    [SerializeField] private RectTransform toggleHint;
    [SerializeField] private GameObject objectiveList;
    [SerializeField] private TMP_Text objectiveRowTemplate;
    [SerializeField] private RectTransform arrow;

    [Header("Text Display Options")]
    [Tooltip("Cho phép tên nhiệm vụ tự động xuống dòng khi quá dài")]
    [SerializeField] private bool wrapMissionTitle = true;
    [Tooltip("Chế độ cắt chữ nếu tên nhiệm vụ vẫn vượt khung (Ellipsis, Truncate)")]
    [SerializeField] private TextOverflowModes missionTitleOverflowMode = TextOverflowModes.Ellipsis;

    [Header("Width Options")]
    [Tooltip("Cố định chiều rộng HUD thay vì tự co giãn (khuyên dùng khi áp dụng sprite 9-slice)")]
    [SerializeField] private bool useFixedWidth = false;
    [SerializeField] private float fixedPanelWidth = 460f;

    [Header("Arrow rotation")]
    [SerializeField] private float collapsedAngle;
    [SerializeField] private float expandedAngle = -90f;

    private readonly List<TMP_Text> objectiveRows = new();
    private bool isExpanded;
    private float longestObjectiveTitleWidth;
    private bool completionDisplayOverride;
    private string displayedMissionId;

    public string DisplayedMissionId => displayedMissionId;

    private void Awake()
    {
        if (missionManager == null)
            missionManager = FindFirstObjectByType<MissionManager>();

        if (objectiveManager == null)
            objectiveManager = FindFirstObjectByType<ObjectiveManager>();

        // ObjectiveText được dùng làm mẫu, không hiện như một dòng thật.
        if (objectiveRowTemplate != null)
        {
            objectiveRowTemplate.gameObject.SetActive(false);
            ConfigureWrappedText(objectiveRowTemplate);
        }

        ConfigureMissionTitle(missionTitle);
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
            ExpandForMission();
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
        if (completionDisplayOverride)
            return;

        Refresh();

        if (progress != null &&
            (progress.State == MissionState.Active || progress.State == MissionState.Available))
            ExpandForMission();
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
        if (completionDisplayOverride)
            return;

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

        DisplayMission(progress, definition, completed: false);
    }

    public void ShowCompletedMission(MissionProgress completedProgress)
    {
        MissionDefinition definition =
            missionManager != null
                ? missionManager.GetDefinition(completedProgress.MissionId)
                : null;

        if (definition == null)
            return;

        completionDisplayOverride = true;
        DisplayMission(completedProgress, definition, completed: true);
        SetExpanded(true);
    }

    public void ClearCompletedMission()
    {
        completionDisplayOverride = false;
        Refresh();

        if (taskPanel != null && taskPanel.activeSelf)
            ExpandForMission();
    }

    private void DisplayMission(
        MissionProgress progress,
        MissionDefinition definition,
        bool completed)
    {
        taskPanel.SetActive(true);
        missionTitle.text = completed ? $"<s>{definition.Title}</s>" : definition.Title;
        displayedMissionId = progress.MissionId;
        ConfigureMissionTitle(missionTitle);
        MeasureObjectiveTitles(definition);
        BuildObjectiveRows(progress, definition, completed);

        if (isExpanded)
            SetExpanded(true);

        if (taskPanel != null && taskPanel.transform is RectTransform panelRect)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRect);
        }
    }

    private void BuildObjectiveRows(
        MissionProgress progress,
        MissionDefinition definition,
        bool missionCompleted)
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
            row.alpha = missionCompleted && objective.IsOptional ? 0.65f : 1f;
            ConfigureWrappedText(row);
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
            return $"• {title}";

        return progress.State switch
        {
            ObjectiveState.Completed => $"• <color=#FFFFFF66><s>{title}</s></color>",
            ObjectiveState.Failed => $"• <color=#FF8888>{title}</color>",
            ObjectiveState.Locked => $"• <color=#A0A0A0>{title}</color>",
            _ => $"• {title}"
        };
    }

    private void ToggleExpanded()
    {
        if (completionDisplayOverride || taskPanel == null || !taskPanel.activeSelf)
            return;

        SetExpanded(!isExpanded);
    }

    private void ExpandForMission()
    {
        SetExpanded(true);
    }

    private void SetExpanded(bool expanded)
    {
        isExpanded = expanded;

        if (missionTitle != null)
            missionTitle.gameObject.SetActive(expanded);

        if (objectiveList != null)
            objectiveList.SetActive(expanded);

        if (taskPanel != null && taskPanel.transform is RectTransform panelRect)
        {
            Vector2 size = panelRect.sizeDelta;
            size.x = expanded ? GetExpandedPanelWidth() : GetCollapsedPanelWidth();
            panelRect.sizeDelta = size;

            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRect);
        }

        if (arrow != null)
            arrow.localRotation = Quaternion.Euler(
                0f, 0f, expanded ? expandedAngle : collapsedAngle);
    }

    private float GetExpandedPanelWidth()
    {
        if (useFixedWidth)
            return fixedPanelWidth;

        if (missionTitle == null || string.IsNullOrEmpty(missionTitle.text))
            return minExpandedPanelWidth;

        // Keep each label on one line and size the panel from the widest one.
        float missionTitleWidth = missionTitle.GetPreferredValues(missionTitle.text).x;
        float contentWidth = Mathf.Max(missionTitleWidth, longestObjectiveTitleWidth);
        float preferredWidth = contentWidth + GetToggleHintPreferredWidth() + expandedPanelPadding;
        return Mathf.Clamp(preferredWidth, minExpandedPanelWidth, maxExpandedPanelWidth);
    }

    private float GetCollapsedPanelWidth()
    {
        // Match the panel background to the Toggle's actual layout width.
        // Use the configured width only as a fallback when no Toggle exists.
        if (toggleHint == null)
            return collapsedPanelWidth;

        float preferredWidth = LayoutUtility.GetPreferredWidth(toggleHint);
        return preferredWidth > 0f ? preferredWidth : toggleHint.rect.width;
    }

    private float GetToggleHintPreferredWidth()
    {
        if (toggleHint == null)
            return collapsedPanelWidth;

        return Mathf.Max(
            collapsedPanelWidth,
            LayoutUtility.GetPreferredWidth(toggleHint));
    }

    private void ConfigureMissionTitle(TMP_Text text)
    {
        if (text == null)
            return;

        text.textWrappingMode = wrapMissionTitle ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        text.overflowMode = wrapMissionTitle ? TextOverflowModes.Truncate : missionTitleOverflowMode;
        text.enableWordWrapping = wrapMissionTitle;
    }

    private static void ConfigureWrappedText(TMP_Text text)
    {
        if (text == null)
            return;

        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Truncate;
        text.enableWordWrapping = true;
    }

    private void MeasureObjectiveTitles(MissionDefinition definition)
    {
        longestObjectiveTitleWidth = 0f;
        if (definition.Objectives == null || objectiveRowTemplate == null)
            return;

        foreach (ObjectiveDefinition objective in definition.Objectives)
        {
            if (objective == null || string.IsNullOrEmpty(objective.Title))
                continue;

            float width = objectiveRowTemplate.GetPreferredValues(
                $"• {objective.Title}").x;
            longestObjectiveTitleWidth = Mathf.Max(longestObjectiveTitleWidth, width);
        }
    }
}
