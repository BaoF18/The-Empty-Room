using UnityEngine;

namespace TER.RunEnd
{
    public abstract class RunEndTrigger : MonoBehaviour
    {
        [SerializeField]
        [TextArea(1, 3)]
        private string message = "Bạn đã thua.";

        protected void RequestEnd()
        {
            RequestEnd(message);
        }

        protected void RequestEnd(string text)
        {
            if (RunSession.Instance == null)
            {
                Debug.LogWarning("Chưa có RunSession đang bật trong scene.", this);
                return;
            }

            if (string.IsNullOrWhiteSpace(text))
                text = message;

            RunSession.Instance.RequestEnd(text);
        }
    }
}
