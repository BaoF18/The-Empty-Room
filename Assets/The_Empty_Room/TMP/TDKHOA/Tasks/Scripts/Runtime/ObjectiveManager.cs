using System;
using System.Collections.Generic;
using TER.Flags;
using UnityEngine;

public class ObjectiveManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private MissionManager missionManager;
    [SerializeField] private MissionEventChannel eventChannel;
    [SerializeField] private GameFlagStore flagStore;

    [Header("Debug")]
    [SerializeField] private bool logObjectiveChanges = true;

    // ---------- Events ----------

    public event Action<MissionProgress, ObjectiveProgress> OnObjectiveStateChanged;
    public event Action<MissionProgress, ObjectiveProgress> OnCurrentObjectiveChanged;
    public event Action<MissionProgress, ObjectiveProgress> OnObjectiveCompleted;
    public event Action<MissionProgress, ObjectiveProgress, string> OnObjectiveFailed;

    // ---------- Lifecycle ----------

    void OnEnable()
    {
        if (missionManager != null)
            missionManager.OnMissionStateChanged += HandleMissionStateChanged;

        if (eventChannel != null)
            eventChannel.OnSignalRaised += HandleSignal;

        GameFlagStore.FlagSet += HandleFlagSet;
        TER.Items.Inventory.OnItemAddedGlobal += HandleItemAddedGlobal;
    }

    void OnDisable()
    {
        if (missionManager != null)
            missionManager.OnMissionStateChanged -= HandleMissionStateChanged;

        if (eventChannel != null)
            eventChannel.OnSignalRaised -= HandleSignal;

        GameFlagStore.FlagSet -= HandleFlagSet;
        TER.Items.Inventory.OnItemAddedGlobal -= HandleItemAddedGlobal;
    }

    private GameFlagStore ResolveFlagStore()
    {
        if (flagStore == null)
        {
            flagStore = missionManager != null
                ? missionManager.ResolveFlagStore()
                : GameFlagStore.FindActiveStore();
        }

        return flagStore;
    }

    private void HandleFlagSet(string flag)
    {
        if (string.IsNullOrEmpty(flag))
            return;

        // If MissionManager already forwards FlagSet onto eventChannel, HandleSignal will run via eventChannel.
        // We still call HandleSignal directly if eventChannel is not wired.
        if (eventChannel == null)
            HandleSignal(flag);
    }

    private void HandleItemAddedGlobal(TER.Items.Inventory inv, TER.Items.ItemDefinition item)
    {
        if (item == null || missionManager == null)
            return;

        var missionsSnapshot = new List<MissionProgress>(missionManager.Progress.Values);
        foreach (var mission in missionsSnapshot)
        {
            if (mission == null || mission.State != MissionState.Active || mission.Objectives == null)
                continue;

            var def = missionManager.GetDefinition(mission.MissionId);
            if (def == null)
                continue;

            var snapshot = new List<ObjectiveProgress>(mission.Objectives);
            foreach (var obj in snapshot)
            {
                if (obj.State != ObjectiveState.Active)
                    continue;

                var objDef = FindObjectiveDef(def, obj.ObjectiveId);
                if (objDef != null &&
                    objDef.ConditionType == ObjectiveConditionType.InventoryContains &&
                    !string.IsNullOrEmpty(objDef.RequiredItemId) &&
                    string.Equals(objDef.RequiredItemId, item.Id, StringComparison.OrdinalIgnoreCase))
                {
                    CompleteObjective(mission, obj, objDef, def);
                }
            }
        }

        EvaluateNonActiveMissions(signalId: null, addedItem: item, inventory: inv);
    }

    // ---------- Mission activation ----------

    private void HandleMissionStateChanged(MissionProgress mission, MissionStateChangeReason reason)
    {
        if (mission == null) return;
        if (mission.State != MissionState.Active) return;

        InitializeObjectives(mission);
    }

    private void InitializeObjectives(MissionProgress mission)
    {
        var def = missionManager.GetDefinition(mission.MissionId);
        if (def == null)
        {
            Debug.LogWarning($"[ObjectiveManager] Mission def not found: {mission.MissionId}");
            return;
        }

        mission.Objectives.Clear();

        foreach (var objDef in def.Objectives)
        {
            if (objDef == null) continue;

            mission.Objectives.Add(new ObjectiveProgress
            {
                ObjectiveId = objDef.Id,
                State = ObjectiveState.Locked
            });
        }

        // Không có objective -> complete luôn
        if (mission.Objectives.Count == 0)
        {
            if (logObjectiveChanges)
                Debug.Log($"[ObjectiveManager] Mission '{mission.MissionId}' has no objectives -> auto-complete.");

            missionManager.CompleteMission(mission.MissionId);
            return;
        }

        if (def.CompletionMode == MissionCompletionMode.Sequential)
        {
            var first = mission.Objectives[0];
            SetObjectiveState(mission, first, ObjectiveState.Active);
            OnCurrentObjectiveChanged?.Invoke(mission, first);
            EvaluateExistingStateForObjective(mission, first, def);
        }
        else // Parallel
        {
            foreach (var obj in mission.Objectives)
                SetObjectiveState(mission, obj, ObjectiveState.Active);

            var current = GetCurrentObjective(mission.MissionId);
            if (current != null)
                OnCurrentObjectiveChanged?.Invoke(mission, current);

            var snapshot = new List<ObjectiveProgress>(mission.Objectives);
            foreach (var obj in snapshot)
            {
                if (mission.State != MissionState.Active)
                    break;
                EvaluateExistingStateForObjective(mission, obj, def);
            }
        }
    }

    private void EvaluateExistingStateForObjective(
        MissionProgress mission,
        ObjectiveProgress objProgress,
        MissionDefinition missionDef)
    {
        if (mission == null || objProgress == null || missionDef == null)
            return;

        if (mission.State != MissionState.Active || objProgress.State != ObjectiveState.Active)
            return;

        var objDef = FindObjectiveDef(missionDef, objProgress.ObjectiveId);
        if (objDef == null)
            return;

        if (objDef.ConditionType == ObjectiveConditionType.InventoryContains)
        {
            var inv = FindFirstObjectByType<TER.Items.Inventory>();
            if (inv != null && !string.IsNullOrEmpty(objDef.RequiredItemId) && inv.HasId(objDef.RequiredItemId))
            {
                CompleteObjective(mission, objProgress, objDef, missionDef);
            }
            return;
        }

        GameFlagStore store = ResolveFlagStore();
        bool checkHistoricalSignals = objDef.ConditionType == ObjectiveConditionType.FlagSet;

        SyncPreExistingTokens(objDef.CompletionSignals, objProgress, store, checkHistoricalSignals);
        SyncPreExistingTokens(objDef.FailSignals, objProgress, store, checkHistoricalSignals);

        if (MatchesSignals(objDef.CompletionSignals, objDef.CompletionMatchMode, objProgress.ReceivedSignals))
        {
            CompleteObjective(mission, objProgress, objDef, missionDef);
            return;
        }

        if (MatchesSignals(objDef.FailSignals, objDef.FailMatchMode, objProgress.ReceivedSignals))
        {
            FailObjective(mission, objProgress, objDef, missionDef, "Điều kiện thất bại");
        }
    }

    private void SyncPreExistingTokens(
        IReadOnlyList<string> required,
        ObjectiveProgress objProgress,
        GameFlagStore store,
        bool checkHistoricalSignals)
    {
        if (required == null || objProgress == null)
            return;

        foreach (string token in required)
        {
            if (string.IsNullOrEmpty(token) || objProgress.ReceivedSignals.Contains(token))
                continue;

            bool hasInFlagStore = store != null && store.Has(token);
            bool hasInSignalHistory = checkHistoricalSignals &&
                missionManager != null &&
                missionManager.HasReceivedSignal(token);

            if (hasInFlagStore || hasInSignalHistory)
                objProgress.ReceivedSignals.Add(token);
        }
    }

    // ---------- Signals ----------

    private void HandleSignal(string signalId)
    {
        if (string.IsNullOrEmpty(signalId) || missionManager == null) return;

        // Duyệt mọi mission Active — không chỉ mission focus
        var missionsSnapshot = new List<MissionProgress>(missionManager.Progress.Values);
        foreach (var mission in missionsSnapshot)
        {
            if (mission.State != MissionState.Active) continue;
            if (mission.Objectives == null || mission.Objectives.Count == 0) continue;

            CheckSignalsForMission(mission, signalId);
        }

        EvaluateNonActiveMissions(signalId: signalId, addedItem: null, inventory: null);
    }

    private void EvaluateNonActiveMissions(
        string signalId,
        TER.Items.ItemDefinition addedItem,
        TER.Items.Inventory inventory)
    {
        if (missionManager == null || !missionManager.AllowCompleteLockedMissions)
            return;

        GameFlagStore store = ResolveFlagStore();
        var missionsSnapshot = new List<MissionProgress>(missionManager.Progress.Values);

        foreach (var mission in missionsSnapshot)
        {
            if (mission == null ||
                (mission.State != MissionState.Locked && mission.State != MissionState.Available))
                continue;

            var def = missionManager.GetDefinition(mission.MissionId);
            if (def == null || def.Objectives == null || def.Objectives.Count == 0)
                continue;

            if (AreRequiredObjectivesSatisfied(def, signalId, addedItem, ref inventory, store))
                missionManager.CompleteMission(mission.MissionId, allowNonActive: true);
        }
    }

    private bool AreRequiredObjectivesSatisfied(
        MissionDefinition missionDef,
        string currentSignalId,
        TER.Items.ItemDefinition addedItem,
        ref TER.Items.Inventory inventory,
        GameFlagStore store)
    {
        bool hasRequiredObjective = false;
        bool touchedByCurrentEvent = false;

        foreach (var objDef in missionDef.Objectives)
        {
            if (objDef == null || objDef.IsOptional)
                continue;

            hasRequiredObjective = true;

            if (objDef.ConditionType == ObjectiveConditionType.InventoryContains)
            {
                if (string.IsNullOrEmpty(objDef.RequiredItemId))
                    return false;

                bool matchesAddedItem = addedItem != null &&
                    string.Equals(objDef.RequiredItemId, addedItem.Id, StringComparison.OrdinalIgnoreCase);
                if (matchesAddedItem)
                {
                    touchedByCurrentEvent = true;
                    continue;
                }

                if (inventory == null)
                    inventory = FindFirstObjectByType<TER.Items.Inventory>();

                if (inventory == null || !inventory.HasId(objDef.RequiredItemId))
                    return false;

                continue;
            }

            if (MatchesCurrentOrStoredSignals(objDef.FailSignals, objDef.FailMatchMode, currentSignalId, store))
                return false;

            if (!MatchesCurrentOrStoredSignals(objDef.CompletionSignals, objDef.CompletionMatchMode, currentSignalId, store))
                return false;

            if (!string.IsNullOrEmpty(currentSignalId) && ContainsToken(objDef.CompletionSignals, currentSignalId))
                touchedByCurrentEvent = true;
        }

        return hasRequiredObjective && touchedByCurrentEvent;
    }

    private bool MatchesCurrentOrStoredSignals(
        IReadOnlyList<string> required,
        SignalMatchMode mode,
        string currentSignalId,
        GameFlagStore store)
    {
        if (required == null || required.Count == 0)
            return false;

        if (mode == SignalMatchMode.Any)
        {
            foreach (string token in required)
            {
                if (HasTokenSatisfied(token, currentSignalId, store))
                    return true;
            }
            return false;
        }

        foreach (string token in required)
        {
            if (!HasTokenSatisfied(token, currentSignalId, store))
                return false;
        }
        return true;
    }

    private bool HasTokenSatisfied(string token, string currentSignalId, GameFlagStore store)
    {
        if (string.IsNullOrEmpty(token))
            return false;

        if (string.Equals(token, currentSignalId, StringComparison.Ordinal))
            return true;

        if (store != null && store.Has(token))
            return true;

        return missionManager != null && missionManager.HasReceivedSignal(token);
    }

    private static bool ContainsToken(IReadOnlyList<string> tokens, string target)
    {
        if (tokens == null || string.IsNullOrEmpty(target))
            return false;

        foreach (string token in tokens)
        {
            if (string.Equals(token, target, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private void CheckSignalsForMission(MissionProgress mission, string signalId)
    {
        var def = missionManager.GetDefinition(mission.MissionId);
        if (def == null) return;

        // Snapshot — vì có thể sửa list trong lúc duyệt
        var snapshot = new List<ObjectiveProgress>(mission.Objectives);

        foreach (var objProgress in snapshot)
        {
            if (objProgress.State != ObjectiveState.Active) continue;

            var objDef = FindObjectiveDef(def, objProgress.ObjectiveId);
            if (objDef == null) continue;

            if (!objProgress.ReceivedSignals.Contains(signalId))
                objProgress.ReceivedSignals.Add(signalId);

            // Check completion trước fail
            if (MatchesSignals(objDef.CompletionSignals, objDef.CompletionMatchMode, objProgress.ReceivedSignals))
            {
                CompleteObjective(mission, objProgress, objDef, def);
                continue;
            }

            if (MatchesSignals(objDef.FailSignals, objDef.FailMatchMode, objProgress.ReceivedSignals))
            {
                FailObjective(mission, objProgress, objDef, def, "Điều kiện thất bại");
            }
        }
    }

    private static bool MatchesSignals(IReadOnlyList<string> required, SignalMatchMode mode, List<string> received)
    {
        if (required == null || required.Count == 0) return false;

        if (mode == SignalMatchMode.Any)
        {
            foreach (var s in required)
                if (!string.IsNullOrEmpty(s) && received.Contains(s)) return true;
            return false;
        }

        // All
        foreach (var s in required)
            if (string.IsNullOrEmpty(s) || !received.Contains(s)) return false;
        return true;
    }

    // ---------- Objective transitions ----------

    private void CompleteObjective(MissionProgress mission, ObjectiveProgress obj,
        ObjectiveDefinition objDef, MissionDefinition missionDef)
    {
        SetObjectiveState(mission, obj, ObjectiveState.Completed);
        OnObjectiveCompleted?.Invoke(mission, obj);

        if (logObjectiveChanges)
            Debug.Log($"[ObjectiveManager] {mission.MissionId}.{obj.ObjectiveId} -> Completed");

        if (!string.IsNullOrEmpty(obj.ObjectiveId))
        {
            string objCompletedToken = $"objective.completed.{obj.ObjectiveId}";
            ResolveFlagStore()?.Set(objCompletedToken);
        }

        if (missionDef.CompletionMode == MissionCompletionMode.Sequential)
        {
            var next = GetNextLockedObjective(mission);
            if (next != null)
            {
                SetObjectiveState(mission, next, ObjectiveState.Active);
                OnCurrentObjectiveChanged?.Invoke(mission, next);
                EvaluateExistingStateForObjective(mission, next, missionDef);
                if (mission.State != MissionState.Active)
                    return;
            }
        }

        CheckMissionOutcome(mission, missionDef);
    }

    private void FailObjective(MissionProgress mission, ObjectiveProgress obj,
        ObjectiveDefinition objDef, MissionDefinition missionDef, string reason)
    {
        obj.FailReason = reason;
        SetObjectiveState(mission, obj, ObjectiveState.Failed);
        OnObjectiveFailed?.Invoke(mission, obj, reason);

        if (logObjectiveChanges)
            Debug.Log($"[ObjectiveManager] {mission.MissionId}.{obj.ObjectiveId} -> Failed ({reason})");

        // Sequential + optional fail -> mở objective kế
        if (missionDef.CompletionMode == MissionCompletionMode.Sequential && objDef.IsOptional)
        {
            var next = GetNextLockedObjective(mission);
            if (next != null)
            {
                SetObjectiveState(mission, next, ObjectiveState.Active);
                OnCurrentObjectiveChanged?.Invoke(mission, next);
                EvaluateExistingStateForObjective(mission, next, missionDef);
                if (mission.State != MissionState.Active)
                    return;
            }
        }

        CheckMissionOutcome(mission, missionDef);
    }

    private void SetObjectiveState(MissionProgress mission, ObjectiveProgress obj, ObjectiveState newState)
    {
        if (obj.State == newState) return;

        obj.State = newState;
        OnObjectiveStateChanged?.Invoke(mission, obj);
    }

    private void CheckMissionOutcome(MissionProgress mission, MissionDefinition def)
    {
        bool anyRequiredFailed = false;
        bool allRequiredCompleted = true;

        foreach (var objProgress in mission.Objectives)
        {
            var objDef = FindObjectiveDef(def, objProgress.ObjectiveId);
            if (objDef == null) continue;
            if (objDef.IsOptional) continue;

            if (objProgress.State == ObjectiveState.Failed)
            {
                anyRequiredFailed = true;
                break;
            }

            if (objProgress.State != ObjectiveState.Completed)
                allRequiredCompleted = false;
        }

        if (anyRequiredFailed)
        {
            missionManager.FailMission(mission.MissionId, "Objective bắt buộc thất bại");
            return;
        }

        if (allRequiredCompleted)
        {
            missionManager.CompleteMission(mission.MissionId);
        }
    }

    // ---------- Helpers ----------

    private static ObjectiveDefinition FindObjectiveDef(MissionDefinition mission, string objectiveId)
    {
        if (mission == null || mission.Objectives == null) return null;

        foreach (var o in mission.Objectives)
            if (o != null && o.Id == objectiveId) return o;

        return null;
    }

    private static ObjectiveProgress GetNextLockedObjective(MissionProgress mission)
    {
        foreach (var obj in mission.Objectives)
            if (obj.State == ObjectiveState.Locked) return obj;
        return null;
    }

    public ObjectiveProgress GetCurrentObjective(string missionId)
    {
        var mission = missionManager.GetProgress(missionId);
        if (mission == null || mission.Objectives == null) return null;

        foreach (var obj in mission.Objectives)
            if (obj.State == ObjectiveState.Active) return obj;

        return null;
    }

    public ObjectiveDefinition GetObjectiveDefinition(string missionId, string objectiveId)
    {
        var def = missionManager.GetDefinition(missionId);
        if (def == null) return null;
        return FindObjectiveDef(def, objectiveId);
    }

    public bool TryCompleteInventoryObjective(
        string missionId, string objectiveId)
    {
        if (missionManager == null)
            return false;

        MissionProgress mission = missionManager.GetProgress(missionId);
        if (mission == null || mission.State != MissionState.Active ||
            mission.Objectives == null)
            return false;

        ObjectiveProgress progress = null;
        foreach (ObjectiveProgress candidate in mission.Objectives)
        {
            if (candidate != null && candidate.ObjectiveId == objectiveId)
            {
                progress = candidate;
                break;
            }
        }

        if (progress == null || progress.State != ObjectiveState.Active)
            return false;

        MissionDefinition missionDefinition =
            missionManager.GetDefinition(missionId);
        ObjectiveDefinition objectiveDefinition =
            FindObjectiveDef(missionDefinition, objectiveId);
        if (objectiveDefinition == null ||
            objectiveDefinition.ConditionType !=
                ObjectiveConditionType.InventoryContains)
            return false;

        CompleteObjective(
            mission, progress, objectiveDefinition, missionDefinition);
        return true;
    }
}
