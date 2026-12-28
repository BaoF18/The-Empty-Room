using System;
using UnityEngine;
using UnityEngine.UI;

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

    [Header("Progress UI")]
    [SerializeField] private Image progressFillImage;
    [SerializeField] private Color turningColor = new Color(0.92f, 0.72f, 0.28f, 0.95f);
    [SerializeField] private Color stuckColor = new Color(0.88f, 0.28f, 0.20f, 0.95f);
    [SerializeField] private Color unlockedColor = new Color(0.35f, 0.85f, 0.45f, 1f);
    [SerializeField] private float progressColorLerpSpeed = 12f;

    private float eulerAngle;
    private float unlockAngle;
    private Vector2 unlockRange;

    private float keyPressTime;
    private bool movePick = true;
    private bool hasUnlocked;
    private bool isPlaying;

    public bool IsPlaying => isPlaying;
    public float UnlockProgress { get; private set; }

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
        UpdateProgressUI(0f, false, false, immediate: true);
    }

    public void ResetLock()
    {
        hasUnlocked = false;
        unlockAngle = UnityEngine.Random.Range(-maxAngle + lockRange, maxAngle - lockRange);
        unlockRange = new Vector2(unlockAngle - lockRange, unlockAngle + lockRange);

        if (innerLock != null)
            innerLock.localRotation = Quaternion.identity;

        UpdateProgressUI(0f, false, false, immediate: true);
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

        float progress = maxAngle > 0.0001f ? Mathf.Clamp01(Mathf.Abs(lockLerp) / maxAngle) : 0f;

        if (lockLerp < maxAllowedRotation - 1f)
        {
            UpdateProgressUI(progress, isStuck: false, isUnlocked: hasUnlocked);
            return;
        }

        if (eulerAngle < unlockRange.y && eulerAngle > unlockRange.x)
        {
            if (keyPressTime > 0 && !hasUnlocked)
            {
                hasUnlocked = true;
                UpdateProgressUI(1f, isStuck: false, isUnlocked: true, immediate: true);
                Debug.Log("Unlocked!");
                Unlocked?.Invoke();
            }
            else
            {
                UpdateProgressUI(progress, isStuck: false, isUnlocked: hasUnlocked);
            }

            return;
        }

        if (keyPressTime > 0)
        {
            UpdateProgressUI(progress, isStuck: true, isUnlocked: false);
            float shake = UnityEngine.Random.Range(-1f, 1f) * (1 - accuracy) * 5f;
            transform.localRotation = Quaternion.Euler(0, 0, eulerAngle + rotationOffset + shake);
        }
        else
        {
            UpdateProgressUI(progress, isStuck: false, isUnlocked: hasUnlocked);
        }
    }

    private void UpdateProgressUI(float normalizedProgress, bool isStuck, bool isUnlocked, bool immediate = false)
    {
        UnlockProgress = Mathf.Clamp01(normalizedProgress);

        if (progressFillImage == null)
            return;

        progressFillImage.fillAmount = UnlockProgress;

        Color targetColor = isUnlocked ? unlockedColor : (isStuck ? stuckColor : turningColor);
        if (immediate)
        {
            progressFillImage.color = targetColor;
        }
        else
        {
            progressFillImage.color = Color.Lerp(
                progressFillImage.color,
                targetColor,
                Time.deltaTime * progressColorLerpSpeed);
        }
    }
}
