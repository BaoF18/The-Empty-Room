using UnityEngine;

public class SignalOnTrigger : MonoBehaviour
{
    [SerializeField] private MissionEventChannel eventChannel;
    [SerializeField] private string signalId;
    [Tooltip("Để trống nếu trigger chấp nhận mọi collider.")]
    [SerializeField] private string requiredTag = "Player";
    [SerializeField] private bool triggerOnce = true;
    [SerializeField] private AudioClip triggerAudio;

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

        if (string.IsNullOrWhiteSpace(signalId))
        {
            Debug.LogWarning("SignalOnTrigger chưa được cấu hình signalId.", this);
            return;
        }

        TER.Flags.GameFlagStore flags =
            enteringObject.GetComponentInParent<TER.Flags.GameFlagStore>();
        if (flags == null)
            flags = TER.Flags.GameFlagStore.FindActiveStore();

        bool flagWasAlreadySet = flags != null && flags.Has(signalId);
        bool signalWasRaised = eventChannel != null && eventChannel.Raise(signalId);

        if (flags != null)
            flags.Set(signalId);
        else if (eventChannel == null)
        {
            Debug.LogWarning("SignalOnTrigger chưa được cấu hình eventChannel hoặc GameFlagStore.", this);
            return;
        }

        bool shouldPlayAudio = !flagWasAlreadySet &&
            (signalWasRaised || eventChannel == null);
        if (triggerAudio != null && shouldPlayAudio)
            AudioSource.PlayClipAtPoint(triggerAudio, transform.position);

        hasTriggered = true;
    }
}
