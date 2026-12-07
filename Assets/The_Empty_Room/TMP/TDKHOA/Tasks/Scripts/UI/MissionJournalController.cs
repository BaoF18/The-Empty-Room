using System.Collections.Generic;
using TER.Interaction;
using TER.Player.Core;
using TER.TDKHOA.NPC;
using TER.TDKHOA.Pangea;
using TER.TDKHOA.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class MissionJournalController : MonoBehaviour
{
    [Header("Data")]
    [SerializeField] private MissionManager missionManager;
    [SerializeField] private ObjectiveManager objectiveManager;
    [SerializeField] private ObjectiveRowView objectiveRowPrefab;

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

    private static readonly List<MissionJournalController> ActiveInstances = new();

    private readonly List<ObjectiveRowView> createdObjectiveRows = new();
    private readonly List<PlayerInteractor> disabledInteractors = new();
    private string displayedMissionId;
    private string temporaryCompletedMissionId;
    private bool taskHudWasActive;
    private bool[] settingRootsWereActive;
    private NPCDialogueUI[] dialogueUis;
    private PangeaChatUI[] pangeaChatUis;
    private bool wasDialogueOrChatOpen;
    private bool taskHudWasActiveBeforeDialogue;

    private void Awake()
    {
        ResolveSceneReferences();

        if (missionManager == null)
            missionManager = FindFirstObjectByType<MissionManager>();

        if (objectiveManager == null)
            objectiveManager = FindFirstObjectByType<ObjectiveManager>();

        if (journalPanel != null)
        {
            DisableRaycastTargets(journalPanel);
            journalPanel.SetActive(false);
        }
    }

    private void OnEnable()
    {
        if (!ActiveInstances.Contains(this))
            ActiveInstances.Add(this);

        if (missionManager != null)
            missionManager.OnMissionStateChanged += HandleMissionStateChanged;

        if (objectiveManager != null)
        {
            objectiveManager.OnObjectiveStateChanged += HandleObjectiveStateChanged;
            objectiveManager.OnCurrentObjectiveChanged += HandleCurrentObjectiveChanged;
        }

        PlayerInteractionLock.OnForceInterrupt += HandleForceInterrupt;
    }

    private void Start()
    {
        dialogueUis = FindObjectsByType<NPCDialogueUI>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        pangeaChatUis = FindObjectsByType<PangeaChatUI>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        RefreshJournal();
    }

    private void Update()
    {
        bool dialogueOrChatOpen = IsDialogueOrChatOpen();
        if (dialogueOrChatOpen)
        {
            if (!wasDialogueOrChatOpen)
            {
                taskHudWasActiveBeforeDialogue = journalPanel != null && journalPanel.activeSelf
                    ? taskHudWasActive
                    : taskHudRoot != null && taskHudRoot.activeSelf;

                if (journalPanel != null && journalPanel.activeSelf)
                    SetJournalOpen(false, restoreSettings: false);

                if (taskHudRoot != null)
                    taskHudRoot.SetActive(false);
            }

            wasDialogueOrChatOpen = true;
            return;
        }

        if (wasDialogueOrChatOpen)
        {
            wasDialogueOrChatOpen = false;
            if (taskHudRoot != null)
                taskHudRoot.SetActive(taskHudWasActiveBeforeDialogue);
        }

        // Block the journal while another modal interaction, camera lock, or text input is active.
        if (IsGameplayInteractionBlocked())
        {
            if (journalPanel != null && journalPanel.activeSelf)
                SetJournalOpen(false, restoreSettings: false);
            return;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (journalPanel != null && journalPanel.activeSelf)
        {
            bool closeByJ = keyboard.jKey.wasPressedThisFrame;
            bool closeByEscape = keyboard.escapeKey.wasPressedThisFrame &&
                !PlayerInteractionLock.EscapeHandledThisFrame;

            if (closeByJ || closeByEscape)
            {
                if (closeByEscape)
                    PlayerInteractionLock.ConsumeEscape();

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
        ActiveInstances.Remove(this);

        if (missionManager != null)
            missionManager.OnMissionStateChanged -= HandleMissionStateChanged;

        if (objectiveManager != null)
        {
            objectiveManager.OnObjectiveStateChanged -= HandleObjectiveStateChanged;
            objectiveManager.OnCurrentObjectiveChanged -= HandleCurrentObjectiveChanged;
        }

        PlayerInteractionLock.OnForceInterrupt -= HandleForceInterrupt;

        if (journalPanel != null && journalPanel.activeSelf)
            SetJournalOpen(false);
        else
            RestorePlayerInteractors();
    }

    private void ResolveSceneReferences()
    {
        if (journalPanel == null)
            journalPanel = transform.Find("MissionJournal")?.gameObject;

        if (taskHudRoot == null)
            taskHudRoot = transform.Find("TaskHUD")?.gameObject;

        Transform journal = journalPanel != null ? journalPanel.transform : null;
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
        ClearObjectiveRows();

        MissionProgress progress = ResolveDisplayedMission();
        MissionDefinition definition = progress != null && missionManager != null
            ? missionManager.GetDefinition(progress.MissionId)
            : null;

        if (definition == null)
        {
            displayedMissionId = null;
            if (detailTitle != null) detailTitle.text = emptyJournalTitle;
            if (detailDescription != null) detailDescription.text = emptyJournalDescription;
            return;
        }

        displayedMissionId = definition.Id;
        bool isShowingCompletedMission =
            progress.State == MissionState.Completed &&
            progress.MissionId == temporaryCompletedMissionId;

        if (detailTitle != null)
        {
            detailTitle.text = isShowingCompletedMission
                ? $"<s>{definition.Title}</s>"
                : definition.Title;
        }

        if (detailDescription != null)
            detailDescription.text = definition.Description ?? string.Empty;

        if (objectiveList == null || objectiveRowPrefab == null)
            return;

        bool isSequential = definition.CompletionMode == MissionCompletionMode.Sequential;
        bool hasProgress = progress.Objectives != null && progress.Objectives.Count > 0;
        int visibleSequentialIndex = 0;

        foreach (ObjectiveDefinition objective in definition.Objectives)
        {
            if (objective == null)
                continue;

            ObjectiveProgress objectiveProgress = FindProgress(progress, objective.Id);

            // Hide future sequential objectives until the previous objective activates them.
            if (isSequential && !hasProgress && visibleSequentialIndex > 0)
                continue;
            if (isSequential && objectiveProgress != null &&
                objectiveProgress.State == ObjectiveState.Locked)
                continue;

            ObjectiveRowView row = Instantiate(objectiveRowPrefab, objectiveList, false);
            DisableRaycastTargets(row.gameObject);
            row.gameObject.SetActive(true);
            row.Bind(objective, objectiveProgress);
            createdObjectiveRows.Add(row);

            if (isSequential)
                visibleSequentialIndex++;
        }
    }

    private MissionProgress ResolveDisplayedMission()
    {
        if (missionManager == null)
            return null;

        if (!string.IsNullOrEmpty(temporaryCompletedMissionId))
        {
            MissionProgress completedProgress =
                missionManager.GetProgress(temporaryCompletedMissionId);
            if (completedProgress != null &&
                completedProgress.State == MissionState.Completed)
            {
                return completedProgress;
            }
        }

        return missionManager.GetDefaultFocusMission();
    }

    private bool IsDialogueOrChatOpen()
    {
        if (dialogueUis != null)
        {
            foreach (NPCDialogueUI dialogueUi in dialogueUis)
                if (dialogueUi != null && dialogueUi.IsOpen)
                    return true;
        }

        if (pangeaChatUis != null)
        {
            foreach (PangeaChatUI chatUi in pangeaChatUis)
                if (chatUi != null && chatUi.IsOpen)
                    return true;
        }

        return false;
    }

    private static bool IsGameplayInteractionBlocked()
    {
        if (PlayerInteractionLock.IsBusy ||
            PlayerCameraController.LookLocked ||
            Cursor.visible ||
            Cursor.lockState != CursorLockMode.Locked ||
            Time.timeScale <= 0f)
        {
            return true;
        }

        return IsTypingInInputField();
    }

    public static bool TryCloseOpenJournal()
    {
        for (int i = ActiveInstances.Count - 1; i >= 0; i--)
        {
            MissionJournalController instance = ActiveInstances[i];
            if (instance != null && instance.journalPanel != null && instance.journalPanel.activeSelf)
            {
                instance.SetJournalOpen(false);
                return true;
            }
        }

        return false;
    }

    private static bool IsTypingInInputField()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null || eventSystem.currentSelectedGameObject == null)
            return false;

        GameObject selected = eventSystem.currentSelectedGameObject;
        if (selected.TryGetComponent(out TMP_InputField tmpInput) && tmpInput.isFocused)
            return true;

        if (selected.TryGetComponent(out InputField legacyInput) && legacyInput.isFocused)
            return true;

        return false;
    }

    private void HandleForceInterrupt()
    {
        if (journalPanel != null && journalPanel.activeSelf)
            SetJournalOpen(false, restoreSettings: false);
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

            DisablePlayerInteractors();
            journalPanel.SetActive(true);
        }
        else
        {
            journalPanel.SetActive(false);
            RestorePlayerInteractors();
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
        RefreshJournal();
    }

    public void ClearCompletedMission()
    {
        temporaryCompletedMissionId = null;
        RefreshJournal();
    }

    private void HandleObjectiveStateChanged(MissionProgress progress, ObjectiveProgress objective)
    {
        if (progress != null && progress.MissionId == displayedMissionId)
            RefreshJournal();
    }

    private void HandleCurrentObjectiveChanged(MissionProgress progress, ObjectiveProgress objective)
    {
        if (progress != null && progress.MissionId == displayedMissionId)
            RefreshJournal();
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

    private void DisablePlayerInteractors()
    {
        disabledInteractors.Clear();
        PlayerInteractor[] interactors = FindObjectsByType<PlayerInteractor>(
            FindObjectsInactive.Exclude,
            FindObjectsSortMode.None);

        foreach (PlayerInteractor interactor in interactors)
        {
            if (interactor == null || !interactor.enabled)
                continue;

            interactor.enabled = false;
            interactor.GetComponent<InteractionPromptUI>()?.Hide();
            interactor.GetComponent<LootGlanceUI>()?.Hide();
            disabledInteractors.Add(interactor);
        }
    }

    private void RestorePlayerInteractors()
    {
        for (int i = 0; i < disabledInteractors.Count; i++)
        {
            PlayerInteractor interactor = disabledInteractors[i];
            if (interactor != null)
                interactor.enabled = true;
        }

        disabledInteractors.Clear();
    }

    private static void DisableRaycastTargets(GameObject root)
    {
        if (root == null)
            return;

        foreach (Graphic graphic in root.GetComponentsInChildren<Graphic>(true))
            graphic.raycastTarget = false;
    }
}
