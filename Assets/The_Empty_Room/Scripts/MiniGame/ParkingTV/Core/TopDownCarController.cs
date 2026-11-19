using System;
using System.Collections.Generic;
using UnityEngine;
using TER.MiniGame.ParkingTV.Audio;

namespace TER.MiniGame.ParkingTV.Core
{
    /// <summary>
    /// Điều khiển xe hơi Top-Down 2D trong không gian UI RectTransform:
    /// - Tiến / lùi bằng W/S (hoặc Up/Down)
    /// - Đánh lái xoay xe bằng A/D (hoặc Left/Right)
    /// - Kiểm tra va chạm với cọc tiêu / rào chắn: Nảy nhẹ lại + bóp còi bíp bíp + rung màn hình
    /// - Điều biến âm thanh nổ máy idle / chạy
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class TopDownCarController : MonoBehaviour
    {
        [Header("Thông số điều khiển lái xe")]
        [Tooltip("Tốc độ tiến tối đa")]
        [SerializeField] private float maxSpeed = 220f;

        [Tooltip("Tốc độ lùi tối đa")]
        [SerializeField] private float maxReverseSpeed = 120f;

        [Tooltip("Gia tốc tăng tốc")]
        [SerializeField] private float acceleration = 500f;

        [Tooltip("Lực ma sát hãm xe khi nhả ga")]
        [SerializeField] private float deceleration = 380f;

        [Tooltip("Tốc độ đánh lái (độ / giây)")]
        [SerializeField] private float steerSpeed = 135f;

        [Tooltip("Lực nảy bật lùi khi va chạm cọc tiêu / rào chắn")]
        [SerializeField] private float bounceFactor = 0.55f;

        [Header("Khu vực sân chơi & Chướng ngại vật")]
        [Tooltip("Khu vực bãi đỗ xe để giới hạn xe không chạy ra khỏi màn hình")]
        [SerializeField] private RectTransform playAreaRect;

        [Tooltip("Danh sách các cọc tiêu / rào chắn cần tránh")]
        [SerializeField] private List<RectTransform> obstacleList = new List<RectTransform>();

        [Header("Âm thanh xe")]
        [SerializeField] private AudioSource engineAudioSource;
        [SerializeField] private AudioSource sfxAudioSource;

        [Tooltip("Tiếng còi bíp bíp khi đâm cọc (để trống sẽ tự động phát âm thanh giả lập)")]
        [SerializeField] private AudioClip hornBeepClip;

        [Tooltip("Tiếng máy nổ không tải (để trống sẽ tự động giả lập)")]
        [SerializeField] private AudioClip engineIdleClip;

        [Tooltip("Tiếng máy chạy (để trống sẽ tự động giả lập)")]
        [SerializeField] private AudioClip engineDriveClip;

        [Header("Hiệu ứng Rung (Screen Shake Juice)")]
        [SerializeField] private Transform screenShakeContainer;
        [SerializeField] private float shakeIntensity = 8f;

        private RectTransform carRect;
        private float currentSpeed = 0f;
        private float currentSteerAngle = 0f;
        private bool isControlEnabled = true;

        private Vector2 defaultStartPos;
        private float defaultStartAngle;
        private float collisionCooldown = 0f;
        private float shakeTimer = 0f;
        private Vector3 initialContainerPos;

        public float CurrentSpeed => currentSpeed;
        public bool IsStationary => Mathf.Abs(currentSpeed) < 5f;
        public RectTransform CarRect => carRect;

        public event Action OnCarHitObstacle;

        private void Awake()
        {
            carRect = GetComponent<RectTransform>();
            defaultStartPos = carRect.anchoredPosition;
            defaultStartAngle = carRect.localEulerAngles.z;

            if (screenShakeContainer != null)
            {
                initialContainerPos = screenShakeContainer.localPosition;
            }

            SetupAudio();
        }

        private void SetupAudio()
        {
            if (engineAudioSource == null)
            {
                engineAudioSource = gameObject.AddComponent<AudioSource>();
                engineAudioSource.playOnAwake = false;
                engineAudioSource.loop = true;
                engineAudioSource.spatialBlend = 0f; // 2D UI
            }

            if (sfxAudioSource == null)
            {
                sfxAudioSource = gameObject.AddComponent<AudioSource>();
                sfxAudioSource.playOnAwake = false;
                sfxAudioSource.loop = false;
                sfxAudioSource.spatialBlend = 0f; // 2D UI
            }

            // Nạp hoặc giả lập âm thanh
            hornBeepClip = ParkingAudioSynthesizer.GetHornBeep(hornBeepClip);
            engineIdleClip = ParkingAudioSynthesizer.GetEngineIdle(engineIdleClip);
            engineDriveClip = ParkingAudioSynthesizer.GetEngineDrive(engineDriveClip);

            // Bật sẵn loop engine
            if (engineAudioSource != null && engineIdleClip != null)
            {
                engineAudioSource.clip = engineIdleClip;
                engineAudioSource.volume = 0.25f;
                engineAudioSource.Play();
            }
        }

        private void Update()
        {
            if (collisionCooldown > 0f)
                collisionCooldown -= Time.deltaTime;

            UpdateScreenShake();

            if (!isControlEnabled)
            {
                UpdateEngineSound(0f);
                return;
            }

            HandleInputAndMovement();
            CheckObstacleCollisions();
            ClampWithinPlayArea();
        }

        private void HandleInputAndMovement()
        {
            float inputV = 0f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) inputV += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) inputV -= 1f;

            float inputH = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) inputH -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) inputH += 1f;

            // 1. Gia tốc và Hãm phanh
            if (inputV > 0f)
            {
                currentSpeed = Mathf.MoveTowards(currentSpeed, maxSpeed, acceleration * Time.deltaTime);
            }
            else if (inputV < 0f)
            {
                currentSpeed = Mathf.MoveTowards(currentSpeed, -maxReverseSpeed, acceleration * Time.deltaTime);
            }
            else
            {
                currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, deceleration * Time.deltaTime);
            }

            // 2. Bẻ lái (Xe quay khi đang lăn bánh)
            if (Mathf.Abs(currentSpeed) > 1f)
            {
                // Khi lùi thì bẻ lái ngược lại như lái xe thật
                float steerDir = currentSpeed >= 0f ? -inputH : inputH;
                float speedFactor = Mathf.Clamp01(Mathf.Abs(currentSpeed) / (maxSpeed * 0.4f));
                currentSteerAngle += steerDir * steerSpeed * speedFactor * Time.deltaTime;
                carRect.localRotation = Quaternion.Euler(0f, 0f, currentSteerAngle);
            }

            // 3. Di chuyển vị trí (Vector hướng theo góc quay hiện tại của xe)
            Vector2 forwardDir = carRect.up;
            carRect.anchoredPosition += forwardDir * (currentSpeed * Time.deltaTime);

            UpdateEngineSound(inputV);
        }

        private void UpdateEngineSound(float inputV)
        {
            if (engineAudioSource == null) return;

            float absSpeed = Mathf.Abs(currentSpeed);
            if (absSpeed > 10f || Mathf.Abs(inputV) > 0.1f)
            {
                if (engineAudioSource.clip != engineDriveClip && engineDriveClip != null)
                {
                    engineAudioSource.clip = engineDriveClip;
                    engineAudioSource.Play();
                }
                engineAudioSource.pitch = Mathf.Lerp(0.85f, 1.4f, absSpeed / maxSpeed);
                engineAudioSource.volume = Mathf.Lerp(0.2f, 0.45f, absSpeed / maxSpeed);
            }
            else
            {
                if (engineAudioSource.clip != engineIdleClip && engineIdleClip != null)
                {
                    engineAudioSource.clip = engineIdleClip;
                    engineAudioSource.Play();
                }
                engineAudioSource.pitch = 1.0f;
                engineAudioSource.volume = 0.22f;
            }
        }

        /// <summary>
        /// Kiểm tra va chạm với các cọc tiêu / rào chắn
        /// </summary>
        private void CheckObstacleCollisions()
        {
            if (collisionCooldown > 0f) return;

            Vector2 carPos = carRect.anchoredPosition;
            float carRadius = Mathf.Min(carRect.rect.width, carRect.rect.height) * 0.45f;

            for (int i = 0; i < obstacleList.Count; i++)
            {
                RectTransform obs = obstacleList[i];
                if (obs == null || !obs.gameObject.activeInHierarchy) continue;

                Vector2 obsPos = obs.anchoredPosition;
                // Tính khoảng cách bounding box / sphere
                float obsRadius = Mathf.Min(obs.rect.width, obs.rect.height) * 0.42f;
                float minDist = carRadius + obsRadius;

                float dist = Vector2.Distance(carPos, obsPos);
                if (dist < minDist)
                {
                    // Xảy ra va chạm cọc tiêu!
                    TriggerBounce(obsPos);
                    break;
                }
            }
        }

        /// <summary>
        /// Nảy lùi lại, bóp còi bíp bíp và rung màn hình
        /// </summary>
        private void TriggerBounce(Vector2 obstaclePos)
        {
            collisionCooldown = 0.25f;

            // Đẩy xe giật lùi ngược hướng chướng ngại vật
            Vector2 pushDir = (carRect.anchoredPosition - obstaclePos).normalized;
            if (pushDir == Vector2.zero) pushDir = -carRect.up;

            carRect.anchoredPosition += pushDir * 18f;
            currentSpeed = -currentSpeed * bounceFactor;

            // Phát còi xe "Bíp bíp!"
            PlayHornSound();

            // Rung màn hình
            TriggerScreenShake();

            OnCarHitObstacle?.Invoke();
        }

        public void PlayHornSound()
        {
            if (sfxAudioSource != null && hornBeepClip != null)
            {
                sfxAudioSource.PlayOneShot(hornBeepClip, 0.7f);
            }
        }

        private void TriggerScreenShake()
        {
            if (screenShakeContainer != null)
            {
                shakeTimer = 0.18f;
            }
        }

        private void UpdateScreenShake()
        {
            if (screenShakeContainer == null) return;

            if (shakeTimer > 0f)
            {
                shakeTimer -= Time.deltaTime;
                Vector3 offset = new Vector3(
                    UnityEngine.Random.Range(-shakeIntensity, shakeIntensity),
                    UnityEngine.Random.Range(-shakeIntensity, shakeIntensity),
                    0f
                );
                screenShakeContainer.localPosition = initialContainerPos + offset;
            }
            else
            {
                screenShakeContainer.localPosition = initialContainerPos;
            }
        }

        /// <summary>
        /// Giữ xe không chạy ra khỏi viền màn hình TV
        /// </summary>
        private void ClampWithinPlayArea()
        {
            if (playAreaRect == null) return;

            Rect area = playAreaRect.rect;
            Vector2 pos = carRect.anchoredPosition;

            float halfW = carRect.rect.width * 0.45f;
            float halfH = carRect.rect.height * 0.45f;

            float minX = area.xMin + halfW;
            float maxX = area.xMax - halfW;
            float minY = area.yMin + halfH;
            float maxY = area.yMax - halfH;

            bool hitWall = false;
            if (pos.x < minX) { pos.x = minX; hitWall = true; }
            if (pos.x > maxX) { pos.x = maxX; hitWall = true; }
            if (pos.y < minY) { pos.y = minY; hitWall = true; }
            if (pos.y > maxY) { pos.y = maxY; hitWall = true; }

            if (hitWall && Mathf.Abs(currentSpeed) > 30f)
            {
                currentSpeed = -currentSpeed * 0.4f;
                PlayHornSound();
                TriggerScreenShake();
            }

            carRect.anchoredPosition = pos;
        }

        public void SetControlEnabled(bool enabled)
        {
            isControlEnabled = enabled;
            if (!enabled)
            {
                currentSpeed = 0f;
                UpdateEngineSound(0f);
            }
        }

        public void ResetCar(Vector2? position = null, float? angle = null)
        {
            carRect.anchoredPosition = position ?? defaultStartPos;
            currentSteerAngle = angle ?? defaultStartAngle;
            carRect.localRotation = Quaternion.Euler(0f, 0f, currentSteerAngle);
            currentSpeed = 0f;
            SetControlEnabled(true);
        }

        public void RegisterObstacle(RectTransform obstacle)
        {
            if (obstacle != null && !obstacleList.Contains(obstacle))
            {
                obstacleList.Add(obstacle);
            }
        }
    }
}

