using TER.TDKHOA.Items;
using ItemDefinition = TER.Items.ItemDefinition;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Inventory))]
public sealed class InventoryObjectiveChecker : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Inventory inventory;
    [SerializeField] private MissionManager missionManager;
    [SerializeField] private ObjectiveManager objectiveManager;

    private bool configurationWarningLogged;

    private void Awake()
    {
        if (inventory == null)
            inventory = GetComponent<Inventory>();
    }

    private void OnEnable()
    {
        if (!ReferencesAreReady())
            return;

        inventory.OnItemAdded += HandleItemAdded;
        objectiveManager.OnObjectiveStateChanged += HandleObjectiveStateChanged;

        // Covers missions/objectives that became active before this checker enabled.
        CheckAllActiveInventoryObjectives();
    }

    private void OnDisable()
    {
        if (inventory != null)
            inventory.OnItemAdded -= HandleItemAdded;

        if (objectiveManager != null)
            objectiveManager.OnObjectiveStateChanged -= HandleObjectiveStateChanged;
    }

    private void HandleItemAdded(ItemDefinition item)
    {
        if (item == null || !ReferencesAreReady())
            return;

        // A pickup only checks active inventory objectives that require this item.
        foreach (MissionProgress mission in missionManager.Progress.Values)
        {
            if (mission == null || mission.State != MissionState.Active ||
                mission.Objectives == null)
                continue;

            foreach (ObjectiveProgress objective in mission.Objectives)
            {
                if (objective == null || objective.State != ObjectiveState.Active)
                    continue;

                ObjectiveDefinition definition = GetInventoryObjectiveDefinition(
                    mission.MissionId, objective.ObjectiveId);
                if (definition == null || definition.RequiredItemId != item.Id)
                    continue;

                objectiveManager.TryCompleteInventoryObjective(
                    mission.MissionId, objective.ObjectiveId);
            }
        }
    }

    private void HandleObjectiveStateChanged(
        MissionProgress mission, ObjectiveProgress objective)
    {
        if (mission == null || objective == null ||
            mission.State != MissionState.Active ||
            objective.State != ObjectiveState.Active ||
            !ReferencesAreReady())
            return;

        ObjectiveDefinition definition = GetInventoryObjectiveDefinition(
            mission.MissionId, objective.ObjectiveId);
        if (definition != null && inventory.HasId(definition.RequiredItemId))
        {
            objectiveManager.TryCompleteInventoryObjective(
                mission.MissionId, objective.ObjectiveId);
        }
    }

    private void CheckAllActiveInventoryObjectives()
    {
        foreach (MissionProgress mission in missionManager.Progress.Values)
        {
            if (mission == null || mission.State != MissionState.Active ||
                mission.Objectives == null)
                continue;

            foreach (ObjectiveProgress objective in mission.Objectives)
            {
                if (objective == null ||
                    objective.State != ObjectiveState.Active)
                    continue;

                ObjectiveDefinition definition = GetInventoryObjectiveDefinition(
                    mission.MissionId, objective.ObjectiveId);
                if (definition == null)
                    continue;

                if (inventory.HasId(definition.RequiredItemId))
                    objectiveManager.TryCompleteInventoryObjective(
                        mission.MissionId, objective.ObjectiveId);
            }
        }
    }

    private ObjectiveDefinition GetInventoryObjectiveDefinition(
        string missionId, string objectiveId)
    {
        ObjectiveDefinition definition =
            objectiveManager.GetObjectiveDefinition(missionId, objectiveId);

        if (definition == null ||
            definition.ConditionType != ObjectiveConditionType.InventoryContains ||
            string.IsNullOrWhiteSpace(definition.RequiredItemId))
            return null;

        return definition;
    }

    private bool ReferencesAreReady()
    {
        if (inventory != null && missionManager != null &&
            objectiveManager != null)
            return true;

        if (!configurationWarningLogged)
        {
            Debug.LogWarning(
                "InventoryObjectiveChecker needs Inventory, MissionManager, and ObjectiveManager references.",
                this);
            configurationWarningLogged = true;
        }

        return false;
    }
}
