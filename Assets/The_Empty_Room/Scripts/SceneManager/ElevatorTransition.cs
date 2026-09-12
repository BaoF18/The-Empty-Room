using System.Collections;
using UnityEngine;

public class ElevatorTransition : MonoBehaviour
{
    [Header("Scene Settings")]
    [SerializeField] private string targetSceneName;

    [Header("Door References")]
    [SerializeField] private Transform leftDoor;
    [SerializeField] private Transform rightDoor;

    [Header("Door Movement Settings")]
    [SerializeField] private float closeSpeed = 2.0f;
    [SerializeField] private float delayAfterClose = 0.5f;

    [Header("Custom Trigger Assign")]
    [SerializeField] private Collider triggerCollider;

    private bool isTransitioning = false;

    private void Awake()
    {
        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;

            // Tự động gắn/kiểm tra component chuyển tiếp sự kiện từ TriggerCollider về script này
            ElevatorTriggerListener listener = triggerCollider.gameObject.GetComponent<ElevatorTriggerListener>();
            if (listener == null)
            {
                listener = triggerCollider.gameObject.AddComponent<ElevatorTriggerListener>();
            }
            listener.Init(this);
        }
        else
        {
            Debug.LogError("Chưa gán Trigger Collider vào ElevatorTransition!");
        }
    }

    // Hàm nhận sự kiện va chạm được chuyển tiếp từ TriggerCollider
    public void OnPlayerEnterTrigger(Collider other)
    {
        if (isTransitioning) return;

        if (other.CompareTag("Player"))
        {
            StartCoroutine(ElevatorSequence());
        }
    }

    private IEnumerator ElevatorSequence()
    {
        isTransitioning = true;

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

        // Gọi SceneManager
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

// Class phụ để hứng sự kiện Trigger từ object con
public class ElevatorTriggerListener : MonoBehaviour
{
    private ElevatorTransition mainScript;

    public void Init(ElevatorTransition script)
    {
        mainScript = script;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (mainScript != null)
        {
            mainScript.OnPlayerEnterTrigger(other);
        }
    }
}