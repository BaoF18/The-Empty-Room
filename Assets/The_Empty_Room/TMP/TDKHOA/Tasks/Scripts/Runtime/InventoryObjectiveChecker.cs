using TER.TDKHOA.Items;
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

    private void Update()
    {
        if (!ReferencesAreReady())
            return;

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

                ObjectiveDefinition definition =
                    objectiveManager.GetObjectiveDefinition(
                        mission.MissionId, objective.ObjectiveId);
                if (definition == null ||
                    definition.ConditionType !=
                        ObjectiveConditionType.InventoryContains ||
                    string.IsNullOrWhiteSpace(definition.RequiredItemId))
                    continue;

                if (inventory.HasId(definition.RequiredItemId))
                    objectiveManager.TryCompleteInventoryObjective(
                        mission.MissionId, objective.ObjectiveId);
            }
        }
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
