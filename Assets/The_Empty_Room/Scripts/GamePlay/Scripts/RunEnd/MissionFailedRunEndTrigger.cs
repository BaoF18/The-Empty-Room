using UnityEngine;

namespace TER.RunEnd
{
    [DisallowMultipleComponent]
    [AddComponentMenu("TER/Run End/Mission Failed Trigger")]
    public class MissionFailedRunEndTrigger : RunEndTrigger
    {
        [Tooltip("Để trống thì tự tìm MissionManager trong scene.")]
        [SerializeField] private MissionManager missionManager;

        [Tooltip("Dùng đúng câu Fail Reason của nhiệm vụ. Tắt thì luôn dùng Message của trigger.")]
        [SerializeField] private bool useMissionFailReason = true;

        private void OnEnable()
        {
            if (missionManager == null)
                missionManager = FindFirstObjectByType<MissionManager>();

            if (missionManager != null)
                missionManager.OnMissionFailed += OnMissionFailed;
        }

        private void OnDisable()
        {
            if (missionManager != null)
                missionManager.OnMissionFailed -= OnMissionFailed;
        }

        private void OnMissionFailed(MissionProgress progress, string reason)
        {
            if (useMissionFailReason)
                RequestEnd(reason);
            else
                RequestEnd();
        }
    }
}
