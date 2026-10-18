using System;
using System.Collections.Generic;
using UnityEngine;

public class ObjectiveManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private MissionManager missionManager;
    [SerializeField] private MissionEventChannel eventChannel;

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
    }

    void OnDisable()
    {
        if (missionManager != null)
            missionManager.OnMissionStateChanged -= HandleMissionStateChanged;

        if (eventChannel != null)
            eventChannel.OnSignalRaised -= HandleSignal;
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
        }
        else // Parallel
        {
            foreach (var obj in mission.Objectives)
                SetObjectiveState(mission, obj, ObjectiveState.Active);

            var current = GetCurrentObjective(mission.MissionId);
            if (current != null)
                OnCurrentObjectiveChanged?.Invoke(mission, current);
        }
    }

    // ---------- Signals ----------

    private void HandleSignal(string signalId)
    {
        if (string.IsNullOrEmpty(signalId)) return;

        // Duyệt mọi mission Active — không chỉ mission focus
        foreach (var mission in missionManager.Progress.Values)
        {
            if (mission.State != MissionState.Active) continue;
            if (mission.Objectives == null || mission.Objectives.Count == 0) continue;

            CheckSignalsForMission(mission, signalId);
        }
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

        if (missionDef.CompletionMode == MissionCompletionMode.Sequential)
        {
            var next = GetNextLockedObjective(mission);
            if (next != null)
            {
                SetObjectiveState(mission, next, ObjectiveState.Active);
                OnCurrentObjectiveChanged?.Invoke(mission, next);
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
