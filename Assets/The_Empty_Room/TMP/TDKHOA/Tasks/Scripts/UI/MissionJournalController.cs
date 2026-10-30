using System.Collections.Generic;
using TER.TDKHOA.NPC;
using TER.TDKHOA.UI;
using TMPro;
using TER.Player.Core;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class MissionJournalController : MonoBehaviour
{
    [Header("Data")]
    [SerializeField] private MissionManager missionManager;
    [SerializeField] private ObjectiveManager objectiveManager;
    [SerializeField] private MissionEntryView missionEntryPrefab;
    [SerializeField] private ObjectiveRowView objectiveRowPrefab;

    [Header("Mission entry containers")]
    [SerializeField] private Transform mainEntries;
    [SerializeField] private Transform sideEntries;
    [SerializeField] private Transform secretEntries;

    [Header("Journal detail panel")]
    [SerializeField] private GameObject journalPanel;
    [SerializeField] private TMP_Text detailTitle;
    [SerializeField] private TMP_Text detailDescription;
    [SerializeField] private Transform objectiveList;

    [Header("Empty journal placeholder")]
    [SerializeField] private string emptyJournalTitle = "Chưa có nhiệm vụ";
    [SerializeField, TextArea(2, 4)] private string emptyJournalDescription =
        "Nhiệm vụ mới sẽ xuất hiện tại đây khi được mở khóa.";

    [Header("Gameplay UI hidden while journal is open")]
    [SerializeField] private GameObject taskHudRoot;
    [SerializeField] private GameObject[] settingRootsToHide;

    private readonly List<MissionEntryView> createdEntries = new();
    private readonly List<ObjectiveRowView> createdObjectiveRows = new();
    private string selectedMissionId;
    private string temporaryCompletedMissionId;
    private bool taskHudWasActive;
    private bool[] settingRootsWereActive;
    private bool previousLookLocked;
    private CursorLockMode previousCursorLockState;
    private bool previousCursorVisibility;
    private NPCDialogueUI[] dialogueUis;
    private bool wasNpcDialogueOpen;
    private bool taskHudWasActiveBeforeDialogue;

    private void Awake()
    {
        ResolveSceneReferences();

        if (missionManager == null)
            missionManager = FindFirstObjectByType<MissionManager>();

        if (objectiveManager == null)
            objectiveManager = FindFirstObjectByType<ObjectiveManager>();

        if (journalPanel != null)
            journalPanel.SetActive(false);
    }

    private void OnEnable()
    {
        if (missionManager != null)
        {
            missionManager.OnMissionStateChanged += HandleMissionStateChanged;
            missionManager.OnPinnedChanged += HandlePinnedChanged;
        }

        if (objectiveManager != null)
        {
            objectiveManager.OnObjectiveStateChanged += HandleObjectiveStateChanged;
            objectiveManager.OnCurrentObjectiveChanged += HandleCurrentObjectiveChanged;
        }
    }

    private void Start()
    {
        dialogueUis = FindObjectsByType<NPCDialogueUI>(FindObjectsSortMode.None);
        RefreshJournal();
    }

    private void Update()
    {
        bool npcDialogueOpen = IsNpcDialogueOpen();
        if (npcDialogueOpen)
        {
            if (!wasNpcDialogueOpen)
            {
                taskHudWasActiveBeforeDialogue = journalPanel != null && journalPanel.activeSelf
                    ? taskHudWasActive
                    : taskHudRoot != null && taskHudRoot.activeSelf;

                if (journalPanel != null && journalPanel.activeSelf)
                    SetJournalOpen(false, restoreSettings: false);

                if (taskHudRoot != null)
                    taskHudRoot.SetActive(false);
            }

            wasNpcDialogueOpen = true;
            return;
        }

        if (wasNpcDialogueOpen)
        {
            wasNpcDialogueOpen = false;
            if (taskHudRoot != null)
                taskHudRoot.SetActive(taskHudWasActiveBeforeDialogue);

            // NPCInteraction restores the cursor state it captured at conversation start.
            // That may have been the journal's visible cursor, so restore gameplay input here.
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            PlayerCameraController.LookLocked = false;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (journalPanel != null && journalPanel.activeSelf)
        {
            // Keep the journal's cursor/look state authoritative while it is open.
            PlayerCameraController.LookLocked = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // J toggles the journal closed; Esc closes only the journal.
            if (keyboard.jKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame)
            {
                SetJournalOpen(false);
                return;
            }

            return;
        }

        if (keyboard.jKey.wasPressedThisFrame)
        {
            RefreshJournal();
            SetJournalOpen(true);
        }
    }

    private void OnDisable()
    {
        if (missionManager != null)
        {
            missionManager.OnMissionStateChanged -= HandleMissionStateChanged;
            missionManager.OnPinnedChanged -= HandlePinnedChanged;
        }

        if (objectiveManager != null)
        {
            objectiveManager.OnObjectiveStateChanged -= HandleObjectiveStateChanged;
            objectiveManager.OnCurrentObjectiveChanged -= HandleCurrentObjectiveChanged;
        }

        if (journalPanel != null && journalPanel.activeSelf)
            SetJournalOpen(false);
    }

    private void ResolveSceneReferences()
    {
        if (journalPanel == null)
            journalPanel = transform.Find("MissionJournal")?.gameObject;

        if (taskHudRoot == null)
            taskHudRoot = transform.Find("TaskHUD")?.gameObject;

        Transform journal = journalPanel != null ? journalPanel.transform : null;
        Transform background = journal != null ? journal.Find("Background") : null;
        Transform listContainer = background != null
            ? background.Find("MissionListContainer")
            : null;

        mainEntries ??= listContainer != null
            ? listContainer.Find("MainSection/MissionEntries")
            : null;
        sideEntries ??= listContainer != null
            ? listContainer.Find("SideSection/MissionEntries")
            : null;
        secretEntries ??= listContainer != null
            ? listContainer.Find("SecretSection/MissionEntries")
            : null;

        Transform detailContent = journal != null
            ? journal.Find("Background/ObjectiveDetailPanel/CategoryFrame/DetailContent")
            : null;

        detailTitle ??= detailContent != null
            ? detailContent.Find("DetailTitle")?.GetComponent<TMP_Text>()
            : null;
        detailDescription ??= detailContent != null
            ? detailContent.Find("DetailDescription")?.GetComponent<TMP_Text>()
            : null;
        objectiveList ??= detailContent != null
            ? detailContent.Find("ObjectiveList")
            : null;
    }

    private void RefreshJournal()
    {
        if (missionManager == null || missionEntryPrefab == null)
            return;

        ClearEntries(mainEntries);
        ClearEntries(sideEntries);
        ClearEntries(secretEntries);
        createdEntries.Clear();

        List<MissionProgress> missions = missionManager.GetJournalMissions();

        MissionProgress completedProgress = string.IsNullOrEmpty(temporaryCompletedMissionId)
            ? null
            : missionManager.GetProgress(temporaryCompletedMissionId);
        MissionDefinition completedDefinition = string.IsNullOrEmpty(temporaryCompletedMissionId)
            ? null
            : missionManager.GetDefinition(temporaryCompletedMissionId);
        if (completedProgress != null &&
            completedProgress.State == MissionState.Completed &&
            completedDefinition != null &&
            completedDefinition.ShowInJournal &&
            !ContainsMission(missions, temporaryCompletedMissionId))
        {
            missions.Add(completedProgress);
            missions.Sort(CompareMissions);
        }

        SetSectionVisibility(mainEntries, HasMissionInCategory(missions, MissionCategory.Main));
        SetSectionVisibility(sideEntries, HasMissionInCategory(missions, MissionCategory.Side));
        SetSectionVisibility(secretEntries, HasMissionInCategory(missions, MissionCategory.Secret));

        if (!ContainsMission(missions, selectedMissionId))
            selectedMissionId = missions.Count > 0 ? missions[0].MissionId : null;

        foreach (MissionProgress progress in missions)
        {
            MissionDefinition definition = missionManager.GetDefinition(progress.MissionId);
            if (definition == null)
                continue;

            Transform parent = GetEntriesContainer(definition.Category);
            if (parent == null)
                continue;

            MissionEntryView entry = Instantiate(missionEntryPrefab, parent, false);
            entry.gameObject.SetActive(true);
            entry.Bind(
                missionManager,
                definition,
                progress.MissionId == selectedMissionId,
                SelectMission,
                ToggleMissionPin,
                progress.State == MissionState.Completed &&
                    progress.MissionId == temporaryCompletedMissionId);
            createdEntries.Add(entry);
        }

        RefreshSelectedMissionDetails();
    }

    private Transform GetEntriesContainer(MissionCategory category)
    {
        return category switch
        {
            MissionCategory.Main => mainEntries,
            MissionCategory.Side => sideEntries,
            MissionCategory.Secret => secretEntries,
            _ => null
        };
    }

    private void SetSectionVisibility(Transform entries, bool visible)
    {
        if (entries != null && entries.parent != null)
            entries.parent.gameObject.SetActive(visible);
    }

    private bool HasMissionInCategory(List<MissionProgress> missions, MissionCategory category)
    {
        foreach (MissionProgress progress in missions)
        {
            MissionDefinition definition = missionManager.GetDefinition(progress.MissionId);
            if (definition != null && definition.Category == category)
                return true;
        }

        return false;
    }

    private void SelectMission(string missionId)
    {
        selectedMissionId = missionId;

        foreach (MissionEntryView entry in createdEntries)
            entry.SetSelected(entry.MissionId == selectedMissionId);

        RefreshSelectedMissionDetails();
    }

    private void ToggleMissionPin(string missionId)
    {
        if (missionManager == null || string.IsNullOrEmpty(missionId))
            return;

        if (missionManager.GetPinnedMissionId() == missionId)
            missionManager.UnpinMission();
        else
            missionManager.PinMission(missionId);

        HandlePinnedChanged();
    }

    private void RefreshSelectedMissionDetails()
    {
        ClearObjectiveRows();

        MissionDefinition definition = missionManager != null
            ? missionManager.GetDefinition(selectedMissionId)
            : null;

        if (definition == null)
        {
            if (detailTitle != null) detailTitle.text = emptyJournalTitle;
            if (detailDescription != null) detailDescription.text = emptyJournalDescription;
            return;
        }

        if (detailTitle != null)
            detailTitle.text = definition.Title;
        if (detailDescription != null)
            detailDescription.text = definition.Description ?? "";

        if (objectiveList == null || objectiveRowPrefab == null)
            return;

        MissionProgress progress = missionManager.GetProgress(definition.Id);
        bool isShowingCompletedMission =
            progress != null &&
            progress.State == MissionState.Completed &&
            progress.MissionId == temporaryCompletedMissionId;
        if (detailTitle != null && isShowingCompletedMission)
            detailTitle.text = $"<s>{definition.Title}</s>";

        bool isSequential = definition.CompletionMode == MissionCompletionMode.Sequential;
        bool hasProgress = progress != null && progress.Objectives != null && progress.Objectives.Count > 0;
        int visibleSequentialIndex = 0;

        foreach (ObjectiveDefinition objective in definition.Objectives)
        {
            if (objective == null)
                continue;

            ObjectiveProgress objectiveProgress = FindProgress(progress, objective.Id);

            // Hide future sequential objectives until the previous objective opens them.
            if (isSequential && !hasProgress && visibleSequentialIndex > 0)
                continue;
            if (isSequential && objectiveProgress != null &&
                objectiveProgress.State == ObjectiveState.Locked)
                continue;

            ObjectiveRowView row = Instantiate(objectiveRowPrefab, objectiveList, false);
            row.gameObject.SetActive(true);
            row.Bind(
                objective,
                objectiveProgress,
                dimIfOptional: isShowingCompletedMission && objective.IsOptional);
            createdObjectiveRows.Add(row);

            if (isSequential)
                visibleSequentialIndex++;
        }
    }

    private bool IsNpcDialogueOpen()
    {
        if (dialogueUis == null)
            return false;

        foreach (NPCDialogueUI dialogueUi in dialogueUis)
            if (dialogueUi != null && dialogueUi.IsOpen)
                return true;

        return false;
    }

    private void SetJournalOpen(bool isOpen, bool restoreSettings = true)
    {
        if (journalPanel == null)
            return;

        if (isOpen == journalPanel.activeSelf)
            return;

        if (isOpen)
        {
            taskHudWasActive = taskHudRoot != null && taskHudRoot.activeSelf;
            if (taskHudWasActive)
                taskHudRoot.SetActive(false);

            if (settingRootsToHide != null)
            {
                settingRootsWereActive = new bool[settingRootsToHide.Length];
                for (int i = 0; i < settingRootsToHide.Length; i++)
                {
                    GameObject settingRoot = settingRootsToHide[i];
                    if (settingRoot == null)
                        continue;

                    settingRootsWereActive[i] = settingRoot.activeSelf;
                    if (!settingRoot.activeSelf)
                        continue;

                    SettingMenuController settingController =
                        settingRoot.GetComponentInChildren<SettingMenuController>(true);
                    settingController?.CloseSettingPanel();
                    settingRoot.SetActive(false);
                }
            }

            // SettingMenuController.CloseSettingPanel/OnDisable resets both values,
            // so take control only after all setting roots have been closed.
            previousLookLocked = PlayerCameraController.LookLocked;
            previousCursorLockState = Cursor.lockState;
            previousCursorVisibility = Cursor.visible;
            PlayerCameraController.LookLocked = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            journalPanel.SetActive(true);
        }
        else
        {
            journalPanel.SetActive(false);
            PlayerCameraController.LookLocked = previousLookLocked;
            Cursor.lockState = previousCursorLockState;
            Cursor.visible = previousCursorVisibility;
            if (taskHudRoot != null && taskHudWasActive)
                taskHudRoot.SetActive(true);

            if (restoreSettings && settingRootsToHide != null && settingRootsWereActive != null)
            {
                for (int i = 0; i < settingRootsToHide.Length; i++)
                {
                    if (settingRootsToHide[i] != null &&
                        i < settingRootsWereActive.Length && settingRootsWereActive[i])
                        settingRootsToHide[i].SetActive(true);
                }
            }
        }
    }

    private void HandleMissionStateChanged(
        MissionProgress progress,
        MissionStateChangeReason reason)
    {
        RefreshJournal();
    }

    public void ShowCompletedMission(MissionProgress progress)
    {
        if (progress == null)
            return;

        temporaryCompletedMissionId = progress.MissionId;
        selectedMissionId = progress.MissionId;
        RefreshJournal();
    }

    public void ClearCompletedMission()
    {
        temporaryCompletedMissionId = null;
        RefreshJournal();
    }

    private void HandlePinnedChanged()
    {
        foreach (MissionEntryView entry in createdEntries)
            entry.RefreshPinIcon();
    }

    private void HandleObjectiveStateChanged(MissionProgress progress, ObjectiveProgress objective)
    {
        if (progress != null && progress.MissionId == selectedMissionId)
            RefreshSelectedMissionDetails();
    }

    private void HandleCurrentObjectiveChanged(MissionProgress progress, ObjectiveProgress objective)
    {
        if (progress != null && progress.MissionId == selectedMissionId)
            RefreshSelectedMissionDetails();
    }

    private static ObjectiveProgress FindProgress(MissionProgress mission, string objectiveId)
    {
        if (mission?.Objectives == null)
            return null;

        foreach (ObjectiveProgress objective in mission.Objectives)
            if (objective.ObjectiveId == objectiveId)
                return objective;

        return null;
    }

    private void ClearObjectiveRows()
    {
        foreach (ObjectiveRowView row in createdObjectiveRows)
            if (row != null)
                Destroy(row.gameObject);
        createdObjectiveRows.Clear();
    }

    private static bool ContainsMission(List<MissionProgress> missions, string missionId)
    {
        if (string.IsNullOrEmpty(missionId))
            return false;

        foreach (MissionProgress mission in missions)
            if (mission.MissionId == missionId)
                return true;

        return false;
    }

    private int CompareMissions(MissionProgress left, MissionProgress right)
    {
        MissionDefinition leftDefinition = missionManager.GetDefinition(left.MissionId);
        MissionDefinition rightDefinition = missionManager.GetDefinition(right.MissionId);
        if (leftDefinition == null || rightDefinition == null)
            return 0;

        int categoryOrder = leftDefinition.Category.CompareTo(rightDefinition.Category);
        return categoryOrder != 0
            ? categoryOrder
            : leftDefinition.SortOrder.CompareTo(rightDefinition.SortOrder);
    }

    private static void ClearEntries(Transform container)
    {
        if (container == null)
            return;

        for (int i = container.childCount - 1; i >= 0; i--)
            Destroy(container.GetChild(i).gameObject);
    }
}
