using UnityEngine;

public class SignalOnTrigger : MonoBehaviour
{
    [SerializeField] private MissionEventChannel eventChannel;
    [SerializeField] private string signalId;
    [Tooltip("Để trống nếu trigger chấp nhận mọi collider.")]
    [SerializeField] private string requiredTag = "Player";
    [SerializeField] private bool triggerOnce = true;

    private bool hasTriggered;

    private void OnTriggerEnter(Collider other) => TryRaise(other.gameObject);
    private void OnTriggerEnter2D(Collider2D other) => TryRaise(other.gameObject);

    private void TryRaise(GameObject enteringObject)
    {
        if (!isActiveAndEnabled || (triggerOnce && hasTriggered))
            return;

        if (!string.IsNullOrWhiteSpace(requiredTag) &&
            !enteringObject.CompareTag(requiredTag) &&
            !enteringObject.transform.root.CompareTag(requiredTag))
            return;

        if (eventChannel == null || string.IsNullOrWhiteSpace(signalId))
        {
            Debug.LogWarning("SignalOnTrigger chưa được cấu hình đầy đủ.", this);
            return;
        }

        eventChannel.Raise(signalId);
        hasTriggered = true;
    }
}