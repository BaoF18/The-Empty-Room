using UnityEngine;

namespace TER.RunEnd
{
    [DisallowMultipleComponent]
    [AddComponentMenu("TER/Run End/Manual Trigger")]
    public class ManualRunEndTrigger : RunEndTrigger
    {
        [Tooltip("Gắn EndRun vào UnityEvent không tham số, ví dụ OnPlayerInstaKill hoặc nút bấm.")]
        public void EndRun()
        {
            RequestEnd();
        }
    }
}
