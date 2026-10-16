using UnityEngine;

public class MissionDebugPanel : MonoBehaviour
{
    [SerializeField] private MissionManager manager;
    [SerializeField] private MissionEventChannel eventChannel;
    [SerializeField] private string missionId = "urania_intro";
    [SerializeField] private string testSignal = "dialogue.completed.urania_act1";

    [ContextMenu("Debug/Raise Test Signal")]
    private void DebugRaiseSignal()
    {
        if (eventChannel == null) { Debug.LogWarning("EventChannel null"); return; }
        eventChannel.Raise(testSignal);
    }

    [ContextMenu("Debug/Accept")]
    private void DebugAccept() => manager.AcceptMission(missionId);

    [ContextMenu("Debug/Complete")]
    private void DebugComplete() => manager.CompleteMission(missionId);

    [ContextMenu("Debug/Fail")]
    private void DebugFail() => manager.FailMission(missionId, "debug fail");
}
