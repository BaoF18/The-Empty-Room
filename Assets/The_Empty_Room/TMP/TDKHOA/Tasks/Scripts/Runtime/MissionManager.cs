using System;
using System.Collections.Generic;
using TER.Flags;
using UnityEngine;

public sealed class MissionManager : MonoBehaviour
{
    private sealed class SavedMissionState
    {
        public readonly MissionProgress Progress;
        public readonly HashSet<string> Signals;

        public SavedMissionState(
            MissionProgress progress,
            HashSet<string> signals)
        {
            Progress = progress;
            Signals = signals;
        }
    }

    private static readonly Dictionary<string, SavedMissionState> SavedStates = new();

    [Header("Data")]
    [SerializeField] private MissionCatalog catalog;
    [SerializeField] private MissionEventChannel eventChannel;
    [SerializeField] private GameFlagStore flagStore;

    [Header("Progression")]
    [Tooltip("When completing a mission, automatically skip earlier uncompleted missions in the catalog.")]
    [SerializeField] private bool skipEarlierMissionsOnComplete = true;
    [Tooltip("Allow completing locked missions out of order when their objectives are satisfied.")]
    [SerializeField] private bool allowCompleteLockedMissions = true;

    [Header("Debug")]
    [SerializeField] private bool logStateChanges = true;

    private readonly Dictionary<string, MissionProgress> _progress = new();
    private readonly HashSet<string> _receivedSignals = new();
    private bool _deferMissionUnlockEvaluation;

    // ---------- Events ----------

    /// Raised on every mission state transition along with its reason.
    public event Action<MissionProgress, MissionStateChangeReason> OnMissionStateChanged;

    /// Raised when an active mission completes.
    public event Action<MissionProgress> OnMissionCompleted;

    /// Raised when an active mission fails, passing the fail reason.
    public event Action<MissionProgress, string> OnMissionFailed;

    // ---------- Public accessors ----------

    public IReadOnlyDictionary<string, MissionProgress> Progress => _progress;
    public bool AllowCompleteLockedMissions => allowCompleteLockedMissions;

    public bool HasReceivedSignal(string signalId)
    {
        if (string.IsNullOrEmpty(signalId))
            return false;

        if (_receivedSignals.Contains(signalId))
            return true;

        GameFlagStore store = ResolveFlagStore();
        return store != null && store.Has(signalId);
    }

    /// <summary>
    /// Holds signal-based mission unlocks while the completed mission is shown.
    /// Signals are still recorded and evaluated when the display interval ends.
    /// </summary>
    public void BeginMissionCompletionDisplay()
    {
        _deferMissionUnlockEvaluation = true;
    }

    /// <summary>
    /// Resumes signal-based mission unlocks after the completed display interval.
    /// </summary>
    public void EndMissionCompletionDisplay()
    {
        if (!_deferMissionUnlockEvaluation)
            return;

        _deferMissionUnlockEvaluation = false;
        EvaluateRules();
    }

    public GameFlagStore ResolveFlagStore()
    {
        if (flagStore == null)
            flagStore = GameFlagStore.FindActiveStore();

        return flagStore;
    }

    // ---------- Lifecycle ----------

    void Awake()
    {
        ValidateData();
        BuildProgress();
    }

    void Start()
    {
        SyncExistingFlags();

        // Run after every scene component has had a chance to subscribe to
        // mission events (ObjectiveManager, HUD, Journal, etc.).
        ProcessOnStartMissions();
        EvaluateRules();
    }

    void OnEnable()
    {
        if (eventChannel != null)
            eventChannel.OnSignalRaised += ReceiveSignal;

        GameFlagStore.FlagSet += HandleFlagSet;
    }

    void OnDisable()
    {
        if (eventChannel != null)
            eventChannel.OnSignalRaised -= ReceiveSignal;

        GameFlagStore.FlagSet -= HandleFlagSet;
    }

    public void SaveProgressForSceneReturn()
    {
        if (catalog == null || catalog.Missions == null)
            return;

        foreach (MissionDefinition definition in catalog.Missions)
        {
            if (definition == null || !definition.PersistProgressAcrossSceneLoads ||
                !_progress.TryGetValue(definition.Id, out MissionProgress progress))
                continue;

            HashSet<string> relevantSignals = new();
            AddReceivedSignals(definition.RequiredSignals, relevantSignals);

            if (definition.Objectives != null)
            {
                foreach (ObjectiveDefinition objective in definition.Objectives)
                {
                    if (objective == null)
                        continue;

                    AddReceivedSignals(objective.CompletionSignals, relevantSignals);
                }
            }

            SavedStates[definition.Id] = new SavedMissionState(progress, relevantSignals);
        }
    }

    private void AddReceivedSignals(
        IReadOnlyList<string> candidates, HashSet<string> destination)
    {
        if (candidates == null)
            return;

        foreach (string signal in candidates)
        {
            if (!string.IsNullOrEmpty(signal) && _receivedSignals.Contains(signal))
                destination.Add(signal);
        }
    }

    private void SyncExistingFlags()
    {
        GameFlagStore store = ResolveFlagStore();
        if (store == null || store.Flags == null)
            return;

        foreach (string flag in store.Flags)
        {
            if (!string.IsNullOrEmpty(flag))
                _receivedSignals.Add(flag);
        }
    }

    private void HandleFlagSet(string flag)
    {
        if (string.IsNullOrEmpty(flag))
            return;

        if (eventChannel != null)
            eventChannel.Raise(flag);
        else
            ReceiveSignal(flag);
    }

    // ---------- Setup ----------

    private void BuildProgress()
    {
        if (catalog == null) return;

        foreach (var def in catalog.Missions)
        {
            if (def == null) continue;

            if (def.PersistProgressAcrossSceneLoads &&
                SavedStates.TryGetValue(def.Id, out SavedMissionState saved))
            {
                _progress[def.Id] = saved.Progress;
                _receivedSignals.UnionWith(saved.Signals);
                SavedStates.Remove(def.Id);
            }
            else if (!_progress.ContainsKey(def.Id))
            {
                _progress[def.Id] = new MissionProgress(def.Id);
            }
        }
    }

    private void ProcessOnStartMissions()
    {
        if (catalog == null || catalog.Missions == null)
            return;

        foreach (MissionDefinition definition in catalog.Missions)
        {
            if (definition == null ||
                definition.Activation != MissionActivation.OnStart)
                continue;
            if (!_progress.TryGetValue(definition.Id, out var progress)) continue;
            if (progress.State != MissionState.Locked) continue;

            ActivateMission(progress, signal: "on_start");
        }
    }

    private void ValidateData()
    {
        if (catalog == null)
        {
            Debug.LogError("[MissionManager] Catalog is null.", this);
            return;
        }
        if (eventChannel == null)
            Debug.LogWarning("[MissionManager] Event Channel is null.", this);

        foreach (MissionDefinition definition in catalog.Missions)
        {
            if (definition == null) continue;

            if (string.IsNullOrEmpty(definition.Id))
            {
                Debug.LogWarning($"[MissionManager] Mission '{definition.name}' has empty Id.", this);
                continue;
            }

            if (definition.Activation != MissionActivation.OnStart &&
                (definition.RequiredSignals == null ||
                    definition.RequiredSignals.Count == 0))
                Debug.LogWarning($"[MissionManager] Mission '{definition.Id}' has no required signals and is not OnStart — it will never unlock.", this);
        }
    }

    // ---------- Signals ----------

    public void ReceiveSignal(string signalId)
    {
        if (string.IsNullOrEmpty(signalId)) return;

        _receivedSignals.Add(signalId);

        if (logStateChanges)
            Debug.Log($"[MissionManager] Signal: {signalId}");

        if (!_deferMissionUnlockEvaluation)
            EvaluateRules();
    }

    private void EvaluateRules()
    {
        if (catalog == null || catalog.Missions == null)
            return;

        foreach (MissionDefinition definition in catalog.Missions)
        {
            if (definition == null ||
                definition.Activation == MissionActivation.OnStart)
                continue;
            if (!_progress.TryGetValue(definition.Id, out var progress)) continue;
            if (progress.State != MissionState.Locked) continue;
            if (!RuleSatisfied(definition)) continue;

            ActivateMission(
                progress, signal: ResolveTriggerSignal(definition));
        }
    }

    private bool RuleSatisfied(MissionDefinition definition)
    {
        var signals = definition.RequiredSignals;

        if (signals == null || signals.Count == 0)
            return false;

        if (definition.MatchMode == SignalMatchMode.Any)
        {
            foreach (var s in signals)
                if (!string.IsNullOrEmpty(s) && HasReceivedSignal(s))
                    return true;
            return false;
        }

        foreach (var s in signals)
            if (string.IsNullOrEmpty(s) || !HasReceivedSignal(s))
                return false;
        return true;
    }

    private string ResolveTriggerSignal(MissionDefinition definition)
    {
        var signals = definition.RequiredSignals;
        if (signals == null) return string.Empty;

        foreach (var s in signals)
            if (!string.IsNullOrEmpty(s) && HasReceivedSignal(s))
                return s;

        return string.Empty;
    }

    // ---------- State transitions ----------

    private void ActivateMission(MissionProgress progress, string signal)
    {
        progress.UnlockedAt = Time.time;
        progress.UnlockedBySignal = signal;

        SetState(progress, MissionState.Active, MissionStateChangeReason.AutoActivated);
    }

    public void CompleteMission(string missionId)
    {
        CompleteMission(missionId, allowNonActive: false);
    }

    public void CompleteMission(string missionId, bool allowNonActive)
    {
        if (!_progress.TryGetValue(missionId, out var progress)) return;
        if (progress.State == MissionState.Completed || progress.State == MissionState.Failed) return;
        if (!allowNonActive && progress.State != MissionState.Active) return;

        progress.CompletedAt = Time.time;
        SetState(progress, MissionState.Completed, MissionStateChangeReason.Completed);

        OnMissionCompleted?.Invoke(progress);

        MissionDefinition definition = GetDefinition(missionId);
        if (skipEarlierMissionsOnComplete && definition != null)
            SkipEarlierMissions(definition);

        EmitCompletionSignals(missionId, definition);
    }

    public void SkipMission(string missionId)
    {
        if (!_progress.TryGetValue(missionId, out var progress)) return;
        if (progress.State == MissionState.Completed || progress.State == MissionState.Failed) return;

        progress.CompletedAt = Time.time;
        SetState(progress, MissionState.Completed, MissionStateChangeReason.Skipped);
        EmitCompletionSignals(missionId, GetDefinition(missionId));
    }

    private void SkipEarlierMissions(MissionDefinition completedDefinition)
    {
        if (catalog == null || catalog.Missions == null)
            return;

        List<(string Id, MissionDefinition Definition)> skippedMissions = null;

        // Follow the order in MissionCatalog.Missions and stop at the completed mission.
        foreach (MissionDefinition candidate in catalog.Missions)
        {
            if (candidate == null)
                continue;

            if (candidate == completedDefinition || candidate.Id == completedDefinition.Id)
                break;

            if (!_progress.TryGetValue(candidate.Id, out var candidateProgress))
                continue;

            if (candidateProgress.State == MissionState.Completed ||
                candidateProgress.State == MissionState.Failed)
                continue;

            candidateProgress.CompletedAt = Time.time;
            SetState(candidateProgress, MissionState.Completed, MissionStateChangeReason.Skipped);
            skippedMissions ??= new List<(string, MissionDefinition)>();
            skippedMissions.Add((candidate.Id, candidate));
        }

        if (skippedMissions == null)
            return;

        // Defer unlock evaluation while recording skipped flags so intermediate missions do not flash unlocked.
        bool wasDeferred = _deferMissionUnlockEvaluation;
        _deferMissionUnlockEvaluation = true;
        try
        {
            foreach (var skipped in skippedMissions)
                RecordCompletionFlags(skipped.Id, skipped.Definition);
        }
        finally
        {
            _deferMissionUnlockEvaluation = wasDeferred;
        }
    }

    private void EmitCompletionSignals(string missionId, MissionDefinition definition)
    {
        (string signalId, string defaultSignal) = RecordCompletionFlags(missionId, definition);
        RaiseOrReceiveSignal(signalId);
        if (signalId != defaultSignal)
            RaiseOrReceiveSignal(defaultSignal);
    }

    private void RaiseOrReceiveSignal(string signalId)
    {
        if (eventChannel != null)
            eventChannel.Raise(signalId);
        else
            ReceiveSignal(signalId);
    }

    private (string signalId, string defaultSignal) RecordCompletionFlags(
        string missionId, MissionDefinition definition)
    {
        string defaultSignal = $"mission.completed.{missionId}";
        string signalId = definition != null &&
            !string.IsNullOrWhiteSpace(definition.CompletionSignalId)
                ? definition.CompletionSignalId
                : defaultSignal;

        _receivedSignals.Add(signalId);
        _receivedSignals.Add(defaultSignal);

        GameFlagStore store = ResolveFlagStore();
        if (store != null)
        {
            store.Set(signalId);
            if (signalId != defaultSignal)
                store.Set(defaultSignal);
        }

        return (signalId, defaultSignal);
    }

    public void FailMission(string missionId, string reason)
    {
        if (!_progress.TryGetValue(missionId, out var progress)) return;
        if (progress.State != MissionState.Active) return;

        progress.FailReason = reason;
        SetState(progress, MissionState.Failed, MissionStateChangeReason.Failed);

        OnMissionFailed?.Invoke(progress, reason);
    }

    private void SetState(MissionProgress progress, MissionState newState, MissionStateChangeReason reason)
    {
        if (progress.State == newState) return;

        if (logStateChanges)
            Debug.Log($"[MissionManager] {progress.MissionId}: {progress.State} → {newState} ({reason})");

        progress.State = newState;
        OnMissionStateChanged?.Invoke(progress, reason);
    }

    // ---------- Focus & priority ----------

    /// Returns the highest-priority active mission based on catalog order.
    public MissionProgress GetDefaultFocusMission()
    {
        MissionProgress best = null;
        MissionDefinition bestDef = null;

        foreach (var p in _progress.Values)
        {
            if (p.State != MissionState.Active) continue;

            var def = GetDefinition(p.MissionId);
            if (def == null) continue;

            if (best == null || IsHigherPriority(def, bestDef))
            {
                best = p;
                bestDef = def;
            }
        }
        return best;
    }

    private bool IsHigherPriority(MissionDefinition a, MissionDefinition b)
    {
        return GetCatalogIndex(a) < GetCatalogIndex(b);
    }

    private int GetCatalogIndex(MissionDefinition definition)
    {
        if (catalog == null || catalog.Missions == null || definition == null)
            return int.MaxValue;

        for (int i = 0; i < catalog.Missions.Count; i++)
        {
            MissionDefinition entry = catalog.Missions[i];
            if (entry != null && (entry == definition || entry.Id == definition.Id))
                return i;
        }

        return int.MaxValue;
    }

    // ---------- UI helpers ----------

    public MissionProgress GetProgress(string missionId) =>
        _progress.TryGetValue(missionId, out var p) ? p : null;

    public MissionDefinition GetDefinition(string missionId) =>
        catalog != null ? catalog.FindById(missionId) : null;

    public List<MissionProgress> GetMissionsByState(MissionState state)
    {
        var result = new List<MissionProgress>();
        foreach (var p in _progress.Values)
            if (p.State == state) result.Add(p);

        result.Sort(CompareMissionsByPriority);
        return result;
    }

    public int CompareMissionsByPriority(MissionProgress x, MissionProgress y)
    {
        var dx = GetDefinition(x.MissionId);
        var dy = GetDefinition(y.MissionId);
        if (dx == null || dy == null) return 0;
        return GetCatalogIndex(dx).CompareTo(GetCatalogIndex(dy));
    }

    // ---------- Debug ----------

    [ContextMenu("Debug/Reset All Progress")]
    public void ResetAllProgress()
    {
        if (catalog != null && catalog.Missions != null)
        {
            foreach (MissionDefinition definition in catalog.Missions)
            {
                if (definition != null)
                    SavedStates.Remove(definition.Id);
            }
        }
        _receivedSignals.Clear();
        _progress.Clear();
        BuildProgress();
        ProcessOnStartMissions();
        Debug.Log("[MissionManager] Progress reset.");
    }
}
