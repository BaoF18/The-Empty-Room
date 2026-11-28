using System;
using UnityEngine;

namespace TER.Radar
{
    /// <summary>
    /// Gắn lên object đứng tại vị trí objective.
    /// Bật RadarPing khi mission đang Active và, nếu có Objective Id, đúng objective đó đang Active.
    /// </summary>
    [RequireComponent(typeof(RadarPing))]
    public sealed class MissionRadarMarker : MonoBehaviour
    {
        [Header("Mission")]
        [Tooltip("Id trên MissionDefinition. Chấm chỉ hiện khi mission này đang Active.")]
        [SerializeField] private string missionId;

        [Tooltip("Id trên ObjectiveDefinition. Có id thì chỉ hiện khi đúng objective đang Active. Để trống thì hiện suốt lúc mission Active.")]
        [SerializeField] private string objectiveId;

        [Header("References")]
        [Tooltip("Để trống sẽ tự tìm MissionManager trong scene.")]
        [SerializeField] private MissionManager missionManager;

        [Tooltip("Để trống sẽ tự tìm ObjectiveManager trong scene.")]
        [SerializeField] private ObjectiveManager objectiveManager;

        [Header("Icon")]
        [Tooltip("Icon của objective này trên radar. Để trống thì dùng icon đã gán trên RadarPing, hoặc chấm theo Category.")]
        [SerializeField] private Sprite icon;

        [Tooltip("0 = dùng Dot Size của RadarDisplay, hoặc Icon Size đã gán trên RadarPing.")]
        [SerializeField] private float iconSize;

        private RadarPing ping;
        private bool warnedMissingId;

        private void Awake()
        {
            ping = GetComponent<RadarPing>();
            ApplyIcon();

            // Tắt trước OnEnable của RadarPing để chấm không hiện ở frame đầu.
            if (enabled && ping != null)
                ping.enabled = false;
        }

        private void OnEnable()
        {
            ResolveManagers();
            Subscribe();
            Refresh();
        }

        private void Start()
        {
            ResolveManagers();
            Subscribe();
            Refresh();
        }

        private void OnDisable()
        {
            Unsubscribe();
            if (ping != null)
                ping.enabled = false;
        }

        private void ResolveManagers()
        {
            if (missionManager == null)
                missionManager = FindFirstObjectByType<MissionManager>();

            if (objectiveManager == null)
                objectiveManager = FindFirstObjectByType<ObjectiveManager>();
        }

        private void Subscribe()
        {
            if (missionManager != null)
            {
                missionManager.OnMissionStateChanged -= HandleMissionChanged;
                missionManager.OnMissionStateChanged += HandleMissionChanged;
            }

            if (objectiveManager != null)
            {
                objectiveManager.OnObjectiveStateChanged -= HandleObjectiveChanged;
                objectiveManager.OnObjectiveStateChanged += HandleObjectiveChanged;
                objectiveManager.OnCurrentObjectiveChanged -= HandleObjectiveChanged;
                objectiveManager.OnCurrentObjectiveChanged += HandleObjectiveChanged;
            }
        }

        private void Unsubscribe()
        {
            if (missionManager != null)
                missionManager.OnMissionStateChanged -= HandleMissionChanged;

            if (objectiveManager != null)
            {
                objectiveManager.OnObjectiveStateChanged -= HandleObjectiveChanged;
                objectiveManager.OnCurrentObjectiveChanged -= HandleObjectiveChanged;
            }
        }

        private void HandleMissionChanged(MissionProgress progress, MissionStateChangeReason reason)
        {
            if (progress != null && !SameMission(progress.MissionId))
                return;

            Refresh();
        }

        private void HandleObjectiveChanged(MissionProgress progress, ObjectiveProgress objective)
        {
            if (progress != null && !SameMission(progress.MissionId))
                return;

            Refresh();
        }

        private void ApplyIcon()
        {
            if (ping == null)
                return;

            if (icon != null)
                ping.Icon = icon;

            if (iconSize > 0.01f)
                ping.IconSize = iconSize;

            ping.PinWhenOffscreen = true;
        }

        private void Refresh()
        {
            if (ping == null)
                return;

            bool show = ShouldShow();
            if (ping.enabled != show)
                ping.enabled = show;
        }

        private bool ShouldShow()
        {
            if (string.IsNullOrWhiteSpace(missionId))
            {
                if (!warnedMissingId)
                {
                    warnedMissingId = true;
                    Debug.LogWarning("[MissionRadarMarker] Chưa gán Mission Id.", this);
                }

                return false;
            }

            if (missionManager == null)
                return false;

            MissionProgress mission = missionManager.GetProgress(missionId.Trim());
            if (mission == null || mission.State != MissionState.Active)
                return false;

            if (string.IsNullOrWhiteSpace(objectiveId))
                return true;

            if (mission.Objectives == null)
                return false;

            string wanted = objectiveId.Trim();
            for (int i = 0; i < mission.Objectives.Count; i++)
            {
                ObjectiveProgress objective = mission.Objectives[i];
                if (objective == null || string.IsNullOrEmpty(objective.ObjectiveId))
                    continue;

                if (!string.Equals(objective.ObjectiveId.Trim(), wanted, StringComparison.Ordinal))
                    continue;

                return objective.State == ObjectiveState.Active;
            }

            return false;
        }

        private bool SameMission(string id)
        {
            if (string.IsNullOrWhiteSpace(missionId) || string.IsNullOrWhiteSpace(id))
                return false;

            return string.Equals(missionId.Trim(), id.Trim(), StringComparison.Ordinal);
        }
    }
}
