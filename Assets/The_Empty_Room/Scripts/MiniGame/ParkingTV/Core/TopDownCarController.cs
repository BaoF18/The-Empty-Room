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
            AutoDiscoverObstacles();
        }

        private void Start()
        {
            AutoDiscoverObstacles();
        }

        /// <summary>
        /// Tự động tìm và đăng ký các chướng ngại vật trong khu vực chơi nếu người dùng chưa kịp kéo thủ công
        /// </summary>
        public void AutoDiscoverObstacles()
        {
            Transform searchRoot = playAreaRect != null ? playAreaRect.transform : transform.parent;
            if (searchRoot != null)
            {
                var found = searchRoot.GetComponentsInChildren<ParkingObstacle>(true);
                foreach (var obs in found)
                {
                    if (obs != null && obs.Rect != null && !obstacleList.Contains(obs.Rect))
                    {
                        obstacleList.Add(obs.Rect);
                    }
                }
            }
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
        /// Kiểm tra va chạm với các cọc tiêu / rào chắn bằng toạ độ màn hình (World/Screen Space)
        /// Hỗ trợ cả cọc tiêu tròn (Circle) lẫn rào chắn chữ nhật dài (Box AABB)
        /// </summary>
        private void CheckObstacleCollisions()
        {
            if (collisionCooldown > 0f) return;

            Vector3 carWorldPos = carRect.position;
            float carW = carRect.rect.width * carRect.lossyScale.x * 0.85f;
            float carH = carRect.rect.height * carRect.lossyScale.y * 0.85f;
            float carRadius = Mathf.Min(carW, carH) * 0.5f;

            for (int i = 0; i < obstacleList.Count; i++)
            {
                RectTransform obs = obstacleList[i];
                if (obs == null || !obs.gameObject.activeInHierarchy) continue;

                Vector3 obsWorldPos = obs.position;
                float obsW = obs.rect.width * obs.lossyScale.x;
                float obsH = obs.rect.height * obs.lossyScale.y;

                // Kiểm tra xem obstacle có gắn ParkingObstacle không
                ParkingObstacle pObs = obs.GetComponent<ParkingObstacle>();
                bool isBox = false;
                float hitboxScale = 0.9f;

                if (pObs != null)
                {
                    isBox = pObs.Shape == ObstacleShape.Box;
                    hitboxScale = pObs.HitboxScale;
                }
                else
                {
                    // Tự động nhận diện nếu chiều dài gấp 1.5 lần chiều rộng thì coi là hàng rào (Box)
                    isBox = (obsW > obsH * 1.5f) || (obsH > obsW * 1.5f);
                }

                obsW *= hitboxScale;
                obsH *= hitboxScale;

                bool collided = false;

                if (isBox)
                {
                    // 1. Va chạm hình chữ nhật (Box AABB) dành cho hàng rào dài
                    float halfObsW = obsW * 0.5f;
                    float halfObsH = obsH * 0.5f;

                    // Tìm điểm gần nhất trên hình chữ nhật tới tâm xe
                    float closestX = Mathf.Clamp(carWorldPos.x, obsWorldPos.x - halfObsW, obsWorldPos.x + halfObsW);
                    float closestY = Mathf.Clamp(carWorldPos.y, obsWorldPos.y - halfObsH, obsWorldPos.y + halfObsH);

                    float distSq = (carWorldPos.x - closestX) * (carWorldPos.x - closestX) +
                                   (carWorldPos.y - closestY) * (carWorldPos.y - closestY);

                    if (distSq <= (carRadius * carRadius))
                    {
                        collided = true;
                    }
                }
                else
                {
                    // 2. Va chạm hình tròn (Circle) dành cho cọc tiêu tròn
                    float obsRadius = Mathf.Min(obsW, obsH) * 0.5f;
                    float dist = Vector2.Distance(new Vector2(carWorldPos.x, carWorldPos.y), new Vector2(obsWorldPos.x, obsWorldPos.y));

                    if (dist <= (carRadius + obsRadius))
                    {
                        collided = true;
                    }
                }

                if (collided)
                {
                    TriggerBounce(obs);
                    break;
                }
            }
        }

        /// <summary>
        /// Nảy lùi lại, bóp còi bíp bíp và rung màn hình
        /// </summary>
        private void TriggerBounce(RectTransform obstacle)
        {
            collisionCooldown = 0.22f;

            // Đẩy xe giật lùi ngược hướng chướng ngại vật
            Vector3 pushDirWorld = (carRect.position - obstacle.position).normalized;
            if (pushDirWorld == Vector3.zero) pushDirWorld = -carRect.up;

            Vector2 localPush = carRect.parent != null ? (Vector2)carRect.parent.InverseTransformDirection(pushDirWorld) : (Vector2)pushDirWorld;
            carRect.anchoredPosition += localPush.normalized * 22f;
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

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (carRect == null) carRect = GetComponent<RectTransform>();
            if (carRect == null) return;

            // Vẽ vòng tròn va chạm xe (màu xanh lá)
            Gizmos.color = Color.green;
            Vector3 carPos = carRect.position;
            float carRadius = Mathf.Min(carRect.rect.width * carRect.lossyScale.x, carRect.rect.height * carRect.lossyScale.y) * 0.42f;
            Gizmos.DrawWireSphere(carPos, carRadius);

            // Vẽ vùng va chạm của tất cả các chướng ngại vật (màu đỏ)
            Gizmos.color = Color.red;
            for (int i = 0; i < obstacleList.Count; i++)
            {
                RectTransform obs = obstacleList[i];
                if (obs == null) continue;

                Vector3 obsPos = obs.position;
                float obsW = obs.rect.width * obs.lossyScale.x * 0.9f;
                float obsH = obs.rect.height * obs.lossyScale.y * 0.9f;

                ParkingObstacle pObs = obs.GetComponent<ParkingObstacle>();
                bool isBox = (pObs != null && pObs.Shape == ObstacleShape.Box) || (obsW > obsH * 1.5f) || (obsH > obsW * 1.5f);

                if (isBox)
                {
                    Gizmos.DrawWireCube(obsPos, new Vector3(obsW, obsH, 1f));
                }
                else
                {
                    Gizmos.DrawWireSphere(obsPos, Mathf.Min(obsW, obsH) * 0.5f);
                }
            }
        }
#endif
    }
}

