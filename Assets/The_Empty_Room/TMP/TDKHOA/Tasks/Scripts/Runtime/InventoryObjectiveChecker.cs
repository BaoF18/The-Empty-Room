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
                if (definition == null || !DoesItemSatisfyRequirement(definition.RequiredItemId, item))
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
        if (definition != null && DoesInventorySatisfyRequirement(definition.RequiredItemId))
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

                if (DoesInventorySatisfyRequirement(definition.RequiredItemId))
                    objectiveManager.TryCompleteInventoryObjective(
                        mission.MissionId, objective.ObjectiveId);
            }
        }
    }

    private bool DoesItemSatisfyRequirement(string requiredItemId, ItemDefinition item)
    {
        if (string.IsNullOrWhiteSpace(requiredItemId) || item == null) return false;
        if (string.Equals(requiredItemId, item.Id, System.StringComparison.OrdinalIgnoreCase)) return true;

        return CheckPartAliasMatch(requiredItemId, item.Id, item.name, item.DisplayName);
    }

    private bool DoesInventorySatisfyRequirement(string requiredItemId)
    {
        if (inventory == null || string.IsNullOrWhiteSpace(requiredItemId)) return false;
        if (inventory.HasId(requiredItemId)) return true;

        if (inventory.Items != null)
        {
            for (int i = 0; i < inventory.Items.Count; i++)
            {
                var it = inventory.Items[i];
                if (it != null && CheckPartAliasMatch(requiredItemId, it.Id, it.name, it.DisplayName))
                    return true;
            }
        }

        return false;
    }

    private static bool CheckPartAliasMatch(string req, string id, string name, string display)
    {
        int reqPart = GetPartNumber(req);
        if (reqPart <= 0) return false;

        if (GetPartNumber(id) == reqPart) return true;
        if (GetPartNumber(name) == reqPart) return true;
        if (GetPartNumber(display) == reqPart) return true;

        return false;
    }

    private static int GetPartNumber(string text)
    {
        if (string.IsNullOrEmpty(text)) return -1;
        string lower = text.ToLowerInvariant();
        if (lower.Contains("key_1") || lower.Contains("part_1") || lower.Contains("part1") || lower.Contains("button_1") || lower.Contains("button1")) return 1;
        if (lower.Contains("key_2") || lower.Contains("part_2") || lower.Contains("part2") || lower.Contains("button_2") || lower.Contains("button2")) return 2;
        if (lower.Contains("key_3") || lower.Contains("part_3") || lower.Contains("part3") || lower.Contains("button_3") || lower.Contains("button3")) return 3;
        return -1;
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
