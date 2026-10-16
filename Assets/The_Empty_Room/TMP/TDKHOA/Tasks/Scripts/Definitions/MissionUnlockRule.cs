using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
        fileName = "MissionUnlockRule",
        menuName = "TER/Tasks/Mission Unlock Rule")]
public class MissionUnlockRule : ScriptableObject
{
    [Header("Mission được mở")]
    [SerializeField] private string missionId;

    [Header("Signal yêu cầu")]
    [SerializeField] private List<string> requiredSignals = new();
    [SerializeField] private SignalMatchMode matchMode = SignalMatchMode.Any;

    [Header("Cách kích hoạt")]
    [SerializeField] private MissionActivation activation = MissionActivation.RequireAccept;

    public string MissionId => missionId;
    public IReadOnlyList<string> RequiredSignals => requiredSignals;
    public SignalMatchMode MatchMode => matchMode;
    public MissionActivation Activation => activation;
}
