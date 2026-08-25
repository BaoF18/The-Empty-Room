using System;
using UnityEngine;

public class LockPick : MonoBehaviour
{
    public event Action Unlocked;

    public Camera cam;
    public Transform innerLock;
    public Transform pickPosition;

    [Header("Settings")]
    public float maxAngle = 90f;
    public float lockSpeed = 10f;
    [Range(1, 25)]
    public float lockRange = 10f;

    [Tooltip("Điều chỉnh góc này nếu model 3D bị quay ngang/ngược khi chạy")]
    public float rotationOffset = 0f;

    private float eulerAngle;
    private float unlockAngle;
    private Vector2 unlockRange;

    private float keyPressTime;
    private bool movePick = true;
    private bool hasUnlocked;
    private bool isPlaying;

    public bool IsPlaying => isPlaying;

    private void Start()
    {
        if (cam == null)
            cam = Camera.main;

        if (!isPlaying)
            enabled = false;
    }

    private void Update()
    {
        if (!isPlaying)
            return;

        transform.position = pickPosition.position;

        HandlePickMovement();
        HandleLockTurning();
    }

    public void BeginPlay()
    {
        if (cam == null)
            cam = Camera.main;

        isPlaying = true;
        hasUnlocked = false;
        movePick = true;
        keyPressTime = 0f;
        enabled = true;
        ResetLock();
    }

    public void EndPlay()
    {
        isPlaying = false;
        keyPressTime = 0f;
        movePick = true;
        enabled = false;
    }

    public void ResetLock()
    {
        hasUnlocked = false;
        unlockAngle = UnityEngine.Random.Range(-maxAngle + lockRange, maxAngle - lockRange);
        unlockRange = new Vector2(unlockAngle - lockRange, unlockAngle + lockRange);

        if (innerLock != null)
            innerLock.localRotation = Quaternion.identity;
    }

    private void HandlePickMovement()
    {
        if (!movePick || cam == null)
            return;

        Vector2 pickScreenPos;
        RectTransform rectTransform = transform as RectTransform;

        if (rectTransform != null)
        {
            Vector3 worldPivot = rectTransform.TransformPoint(rectTransform.rect.center);
            pickScreenPos = RectTransformUtility.WorldToScreenPoint(cam, worldPivot);
        }
        else
        {
            pickScreenPos = cam.WorldToScreenPoint(transform.position);
        }

        Vector2 directionToMouse = (Vector2)UnityEngine.Input.mousePosition - pickScreenPos;
        if (directionToMouse.sqrMagnitude < 0.0001f)
            return;

        eulerAngle = Mathf.Atan2(directionToMouse.x, directionToMouse.y) * Mathf.Rad2Deg;
        eulerAngle = Mathf.Clamp(eulerAngle, -maxAngle, maxAngle);
        transform.localRotation = Quaternion.Euler(0, 0, eulerAngle + rotationOffset);
    }

    private void HandleLockTurning()
    {
        if (UnityEngine.Input.GetKeyDown(KeyCode.D))
        {
            movePick = false;
            keyPressTime = 1f;
        }

        if (UnityEngine.Input.GetKeyUp(KeyCode.D))
        {
            movePick = true;
            keyPressTime = 0f;
        }

        if (innerLock == null)
            return;

        float diff = Mathf.Abs(eulerAngle - unlockAngle);
        float accuracy = Mathf.Clamp01(1 - (diff / maxAngle));

        float maxAllowedRotation = accuracy * maxAngle;
        float targetRotation = maxAllowedRotation * keyPressTime;

        float currentZ = innerLock.localEulerAngles.z;
        if (currentZ > 180)
            currentZ -= 360;

        float lockLerp = Mathf.Lerp(currentZ, targetRotation, Time.deltaTime * lockSpeed);
        innerLock.localRotation = Quaternion.Euler(0, 0, lockLerp);

        if (lockLerp < maxAllowedRotation - 1f)
            return;

        if (eulerAngle < unlockRange.y && eulerAngle > unlockRange.x)
        {
            if (keyPressTime > 0 && !hasUnlocked)
            {
                hasUnlocked = true;
                Debug.Log("Unlocked!");
                Unlocked?.Invoke();
            }

            return;
        }

        if (keyPressTime > 0)
        {
            float shake = UnityEngine.Random.Range(-1f, 1f) * (1 - accuracy) * 5f;
            transform.localRotation = Quaternion.Euler(0, 0, eulerAngle + rotationOffset + shake);
        }
    }
}
