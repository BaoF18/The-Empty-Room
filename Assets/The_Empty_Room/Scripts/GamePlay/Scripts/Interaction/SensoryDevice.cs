using UnityEngine;
using TMPro;
using TER.EnemyAI;
using TER.EnemyAI.Networking;
using Unity.Netcode;
using UnityEngine.Rendering;

namespace TER.PlayerSystems
{
    public class SensoryDevice : MonoBehaviour
    {
        [Header("Sightjacking Setup")]
        public KeyCode holdKey = KeyCode.T;

        [Header("Cinematic Effects")]
        public TextMeshProUGUI lookAwayText;
        public Volume blindnessVolume;

        public float maxShake = 0.3f;
        public float maxTextShake = 20f;

        private Vector2 originalTextPos;
        private SensoryBorrowEnemy currentEnemy;
        private bool isBorrowing = false;
        private bool isPenaltyActive = false;

        private TER.Player.Input.PlayerInputReader inputReader;
        private HealthComponent playerHealth;
        private bool wasDeadHandled = false;
        private float shakeReturnTimer = 0f;

        // Eye-level offset pushed slightly forward so the sightjack camera does not clip inside the 3D head mesh.
        [SerializeField] private float borrowEyeHeight = 1.55f;
        [SerializeField] private float borrowForwardOffset = 0.35f;

        private Vector3 GetBorrowOffset(Transform enemyTransform)
        {
            if (enemyTransform == null) return Vector3.up * borrowEyeHeight;
            return Vector3.up * borrowEyeHeight + enemyTransform.forward * borrowForwardOffset;
        }

        private void Awake()
        {
            if (lookAwayText != null)
            {
                originalTextPos = lookAwayText.rectTransform.anchoredPosition;
                lookAwayText.gameObject.SetActive(false);
            }

            // Utilize the controller for initial volume setup if it's ready, otherwise handle locally.
            if (CameraShakeController.Instance != null)
            {
                CameraShakeController.Instance.SetVolumeActive(blindnessVolume, false);
            }
            else if (blindnessVolume != null)
            {
                blindnessVolume.weight = 0f;
                blindnessVolume.gameObject.SetActive(false);
            }

            inputReader = GetComponent<TER.Player.Input.PlayerInputReader>();
            playerHealth = GetComponentInParent<HealthComponent>();
        }

        private void OnEnable()
        {
            SensoryBorrowEnemy.OnSuperChaseTriggered += HandleGlobalSuperChaseTriggered;
        }

        private void OnDisable()
        {
            SensoryBorrowEnemy.OnSuperChaseTriggered -= HandleGlobalSuperChaseTriggered;
            if (isBorrowing)
            {
                StopBorrowing();
            }
            wasDeadHandled = false;
            shakeReturnTimer = 0f;
        }

        private static bool IsMultiplayerActive =>
            NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        private bool IsLocalOwner()
        {
            if (!IsMultiplayerActive) return true;
            var netObj = GetComponentInParent<NetworkObject>();
            return netObj != null && netObj.IsOwner;
        }

        public bool IsBorrowingEnemy(SensoryBorrowEnemy enemy)
        {
            return isBorrowing && currentEnemy != null && currentEnemy == enemy;
        }

        /// <summary>
        /// Immediately cancels Sightjacking and restores camera control (used when grabbed by a Jumpscare).
        /// </summary>
        public void ForceAbortBorrowing()
        {
            if (isBorrowing)
            {
                StopBorrowing();
            }
            if (lookAwayText != null)
            {
                lookAwayText.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Applies or clears the SensoryBorrow blindness penalty strictly for the targeted local player in multiplayer.
        /// </summary>
        public void ApplyNetworkPenalty(bool state)
        {
            if (!IsLocalOwner()) return;
            TriggerPenalty(state);
        }

        private void HandleGlobalSuperChaseTriggered(bool state)
        {
            // In multiplayer, EnemyNetworkSync delivers penalties strictly to the affected player via ApplyNetworkPenalty.
            if (IsMultiplayerActive) return;
            TriggerPenalty(state);
        }

        private void Update()
        {
            if (!IsLocalOwner()) return;

            // Failsafe: Ensure the central controller exists
            if (CameraShakeController.Instance == null) return;

            // Run dead-state camera/volume cleanup strictly once per death transition so death/spectator cameras are never overwritten.
            if (playerHealth != null && playerHealth.IsDead)
            {
                if (!wasDeadHandled)
                {
                    wasDeadHandled = true;
                    bool isLocalDevice = inputReader != null && inputReader.enabled;
                    bool wasBorrowing = isBorrowing;

                    if (isPenaltyActive || isBorrowing)
                    {
                        TriggerPenalty(false);
                    }

                    if (isLocalDevice)
                    {
                        // Snap FOV and camera offset back immediately once if danger zoom/shake was active without borrowing.
                        if (!wasBorrowing && shakeReturnTimer > 0f)
                        {
                            CameraShakeController.Instance.RestoreCameraToPlayer();
                        }

                        shakeReturnTimer = 0f;
                        if (lookAwayText != null) lookAwayText.gameObject.SetActive(false);
                    }
                }
                return;
            }

            wasDeadHandled = false;

            bool wantsToBorrow = inputReader != null && inputReader.IsSensoryHolding;

            if (wantsToBorrow && !isBorrowing) StartBorrowing();
            if (!wantsToBorrow && isBorrowing) StopBorrowing();

            // Continuous camera tracking handled via controller
            if (isBorrowing && currentEnemy != null)
            {
                CameraShakeController.Instance.AttachCameraToPoint(currentEnemy.transform, GetBorrowOffset(currentEnemy.transform));
            }

            if (!isPenaltyActive)
            {
                float maxDanger = 0f;
                bool multiplayer = IsMultiplayerActive;
                foreach (var enemy in SensoryBorrowEnemy.AllEnemies)
                {
                    if (enemy == null) continue;

                    if (multiplayer)
                    {
                        bool relevant = (isBorrowing && currentEnemy == enemy);
                        if (!relevant && enemy.TryGetComponent<EnemyNetworkSync>(out var netSync))
                        {
                            relevant = netSync.IsAggroOnLocalPlayer;
                        }
                        if (!relevant) continue;
                    }

                    if (enemy.DangerPercentage > maxDanger)
                    {
                        maxDanger = enemy.DangerPercentage;
                    }
                }
                UpdateEffects(maxDanger);
            }
        }

        private void StartBorrowing()
        {
            if (isPenaltyActive) return;
            FindClosestEnemy();

            if (currentEnemy == null) return;

            isBorrowing = true;
            currentEnemy.isObservedByDevice = true;
        }

        private void StopBorrowing()
        {
            if (!isBorrowing) return;
            isBorrowing = false;

            if (currentEnemy != null) currentEnemy.isObservedByDevice = false;

            if (CameraShakeController.Instance != null)
            {
                CameraShakeController.Instance.RestoreCameraToPlayer();
            }
        }

        private void FindClosestEnemy()
        {
            float closestDist = float.MaxValue;
            currentEnemy = null;

            foreach (var enemy in SensoryBorrowEnemy.AllEnemies)
            {
                if (enemy == null) continue;
                float dist = Vector3.Distance(transform.position, enemy.transform.position);
                if (dist < closestDist)
                {
                    closestDist = dist;
                    currentEnemy = enemy;
                }
            }
        }

        private void UpdateEffects(float dangerPct)
        {
            // Delegate the camera shaking and FOV adjustment to the feedback controller
            if (CameraShakeController.Instance != null)
            {
                Transform targetTrans = currentEnemy != null ? currentEnemy.transform : null;
                CameraShakeController.Instance.ApplyContinuousShake(dangerPct, maxShake, isBorrowing, targetTrans, GetBorrowOffset(targetTrans));
            }

            // Handle UI text shake locally, as it pertains strictly to this specific device
            if (dangerPct > 0.1f)
            {
                shakeReturnTimer = 1.5f;
                if (lookAwayText != null)
                {
                    lookAwayText.gameObject.SetActive(true);
                    lookAwayText.color = new Color(1, 0, 0, dangerPct);
                    lookAwayText.rectTransform.anchoredPosition = originalTextPos + Random.insideUnitCircle * (maxTextShake * dangerPct);
                }
            }
            else
            {
                if (shakeReturnTimer > 0f)
                {
                    shakeReturnTimer = Mathf.Max(0f, shakeReturnTimer - Time.deltaTime);
                }
                if (lookAwayText != null) lookAwayText.gameObject.SetActive(false);
            }
        }

        private void TriggerPenalty(bool state)
        {
            isPenaltyActive = state;

            // Delegate volume control and camera restoration
            if (CameraShakeController.Instance != null)
            {
                CameraShakeController.Instance.SetVolumeActive(blindnessVolume, state);
            }

            if (lookAwayText != null) lookAwayText.gameObject.SetActive(false);

            StopBorrowing();
        }
    }
}