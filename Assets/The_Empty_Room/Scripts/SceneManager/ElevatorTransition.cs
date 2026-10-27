using System.Collections;
using TER.Interaction;
using TER.Story;
using UnityEngine;

public class ElevatorTransition : MonoBehaviour, IInteractable
{
    [Header("Scene Settings")]
    [SerializeField] private string targetSceneName;

    [Header("Door References")]
    [SerializeField] private Transform leftDoor;
    [SerializeField] private Transform rightDoor;

    [Header("Door Movement Settings")]
    [SerializeField] private float closeSpeed = 2.0f;
    [SerializeField] private float delayAfterClose = 0.5f;

    [Header("Lock & Completion")]
    [SerializeField] private InteractionGate requirement;
    [SerializeField] private bool locked;
    [Tooltip("Flag / Signal sẽ được bật khi sử dụng thang máy thành công (dùng để hoàn thành Task).")]
    [SerializeField] private string usedFlag;

    [Header("Elevator Audio Settings")]
    [SerializeField] private AudioSource elevatorAudioSource;

    [Header("Door Close Audio Config")]
    [SerializeField] private AudioClip doorCloseSound;
    [SerializeField] private AudioType doorCloseAudioType = AudioType.SFX; // Dropdown chọn loại âm thanh

    [Header("Elevator Loop Audio Config")]
    [SerializeField] private AudioClip elevatorMovingLoopSound;
    [SerializeField] private AudioType movingLoopAudioType = AudioType.SFX; // Dropdown chọn loại âm thanh
    [SerializeField] private float movingSoundDuration = 3.0f;

    private bool isTransitioning = false;

    public string Prompt
    {
        get
        {
            if (isTransitioning)
                return string.Empty;

            if (locked)
                return requirement.ResolveLockedPrompt("Nhấn E — Thang máy đang khóa");

            return "Nhấn E — Đi thang máy";
        }
    }

    public bool CanInteract(InteractionContext context)
    {
        return !isTransitioning;
    }

    public void Interact(InteractionContext context)
    {
        if (isTransitioning)
            return;

        if (locked)
        {
            if (!requirement.IsSatisfied(context))
            {
                StoryFeedback.Notify(
                    context,
                    requirement.ResolveFailMessage("Thang máy đang khóa."));
                return;
            }

            requirement.ConsumeItemIfNeeded(context);
            locked = false;
        }

        if (!string.IsNullOrEmpty(usedFlag))
        {
            var flags = context != null && context.Flags != null
                ? context.Flags
                : TER.Flags.GameFlagStore.FindActiveStore();
            flags?.Set(usedFlag);
        }

        StartCoroutine(ElevatorSequence());
    }

    private IEnumerator ElevatorSequence()
    {
        isTransitioning = true;

        // 1. Phát âm thanh đóng cửa dựa trên AudioType đã chọn từ Dropdown
        if (elevatorAudioSource != null && doorCloseSound != null)
        {
            float closeVolume = AudioManager.Instance != null
                ? AudioManager.Instance.GetFinalVolume(doorCloseAudioType)
                : 1.0f;

            elevatorAudioSource.PlayOneShot(doorCloseSound, closeVolume);
        }

        // Tính toán vị trí đóng cửa
        Vector3 leftTargetPos = new Vector3(leftDoor.localPosition.x + 0.6f, leftDoor.localPosition.y, leftDoor.localPosition.z);
        Vector3 rightTargetPos = new Vector3(rightDoor.localPosition.x - 0.6f, rightDoor.localPosition.y, rightDoor.localPosition.z);

        // Di chuyển cửa đóng lại
        while (Vector3.Distance(leftDoor.localPosition, leftTargetPos) > 0.001f ||
               Vector3.Distance(rightDoor.localPosition, rightTargetPos) > 0.001f)
        {
            leftDoor.localPosition = Vector3.MoveTowards(leftDoor.localPosition, leftTargetPos, closeSpeed * Time.deltaTime);
            rightDoor.localPosition = Vector3.MoveTowards(rightDoor.localPosition, rightTargetPos, closeSpeed * Time.deltaTime);

            yield return null;
        }

        leftDoor.localPosition = leftTargetPos;
        rightDoor.localPosition = rightTargetPos;

        yield return new WaitForSeconds(delayAfterClose);

        // 2. Chạy âm thanh thang máy di chuyển dựa trên AudioType đã chọn từ Dropdown
        if (elevatorAudioSource != null && elevatorMovingLoopSound != null)
        {
            float loopVolume = AudioManager.Instance != null
                ? AudioManager.Instance.GetFinalVolume(movingLoopAudioType)
                : 1.0f;

            elevatorAudioSource.clip = elevatorMovingLoopSound;
            elevatorAudioSource.volume = loopVolume;
            elevatorAudioSource.loop = true;
            elevatorAudioSource.Play();
        }

        yield return new WaitForSeconds(movingSoundDuration);

        // 3. Load Scene
        if (GameSceneManager.Instance != null)
        {
            GameSceneManager.Instance.LoadScene(targetSceneName);
        }
        else
        {
            Debug.LogError("Không tìm thấy GameSceneManager trong Scene!");
        }
    }
}