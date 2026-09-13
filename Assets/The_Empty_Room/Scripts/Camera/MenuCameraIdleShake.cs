using UnityEngine;

public class MenuCameraIdleShake : MonoBehaviour
{
    [Header("Camera Reference")]
    [SerializeField] private Transform cameraTransform;

    [Header("Shake Settings")]
    [Tooltip("Độ mạnh của độ rung (Menu nên để từ 0.05 đến 0.2)")]
    [SerializeField] private float shakeIntensity = 0.08f;

    [Tooltip("Tốc độ lắc lư/rung")]
    [SerializeField] private float shakeSpeed = 1.5f;

    [Tooltip("Cho phép lắc nhẹ góc xoay (Rotation) để tăng cảm giác chân thực")]
    [SerializeField] private bool enableRotationShake = true;
    [SerializeField] private float rotationIntensity = 0.5f;

    private Vector3 initialPosition;
    private Quaternion initialRotation;
    private float seedX;
    private float seedY;
    private float seedZ;

    private void Awake()
    {
        // Nếu chưa gán Camera vào Inspector thì tự lấy transform của chính GameObject này
        if (cameraTransform == null)
        {
            cameraTransform = transform;
        }

        // Tạo seed ngẫu nhiên để mỗi lần mở game độ rung không bị trùng lặp
        seedX = Random.Range(0f, 100f);
        seedY = Random.Range(100f, 200f);
        seedZ = Random.Range(200f, 300f);
    }

    private void OnEnable()
    {
        // Lưu lại vị trí và góc xoay gốc của Camera khi Scene vừa load
        initialPosition = cameraTransform.localPosition;
        initialRotation = cameraTransform.localRotation;
    }

    private void Update()
    {
        float time = Time.time * shakeSpeed;

        // Tính toán độ lệch vị trí (Position Offset) bằng Perlin Noise cho mượt
        float offsetX = (Mathf.PerlinNoise(seedX + time, 0f) - 0.5f) * 2f * shakeIntensity;
        float offsetY = (Mathf.PerlinNoise(0f, seedY + time) - 0.5f) * 2f * shakeIntensity;
        float offsetZ = (Mathf.PerlinNoise(seedZ + time, seedZ + time) - 0.5f) * 2f * (shakeIntensity * 0.5f);

        cameraTransform.localPosition = initialPosition + new Vector3(offsetX, offsetY, offsetZ);

        // Tính toán độ nghiêng nhẹ (Rotation Offset)
        if (enableRotationShake)
        {
            float rotX = (Mathf.PerlinNoise(seedY + time, 0f) - 0.5f) * 2f * rotationIntensity;
            float rotY = (Mathf.PerlinNoise(0f, seedX + time) - 0.5f) * 2f * rotationIntensity;
            float rotZ = (Mathf.PerlinNoise(seedZ + time, 0f) - 0.5f) * 2f * (rotationIntensity * 0.5f);

            cameraTransform.localRotation = initialRotation * Quaternion.Euler(rotX, rotY, rotZ);
        }
    }
}