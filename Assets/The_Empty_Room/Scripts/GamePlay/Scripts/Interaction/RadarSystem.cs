using System;
using System.Collections;
using UnityEngine;
using TMPro;
using TER.EnemyAI;

namespace TER.Items
{
    [RequireComponent(typeof(AudioSource))]
    public class RadarSystem : MonoBehaviour
    {
        public static event Action<bool, Vector3> OnRadarSignalBroadcast;

        [Header("Radar Settings")]
        public KeyCode toggleKey = KeyCode.R;
        public float normalPingInterval = 1.0f;
        public float yellowPingInterval = 0.5f;
        public float redPingInterval = 0.2f;
        public float maxSafeTime = 3.0f;

        [Header("Audio (Radar Sounds)")]
        public AudioClip startRadarClip;
        public AudioClip beepingClip;
        public AudioClip warningClip;

        [Header("Visual Shockwave (Child Object)")]
        public GameObject radarPulseObject;
        public float shockwaveExpandSpeed = 30f;
        public float shockwaveMaxRadius = 50f;

        public bool IsRadarActive => isActive;

        private TextMeshProUGUI radarText;
        private TextMeshProUGUI countdownText;

        private AudioSource audioSource;
        private bool isActive = false;
        private float pingTimer = 0f;
        private float currentPingInterval;
        private float activeTimer = 0f;

        private bool isRemote;

        private void Awake()
        {
            audioSource = GetComponent<AudioSource>();
            audioSource.spatialBlend = 0f;
            audioSource.playOnAwake = false;
            currentPingInterval = normalPingInterval;
        }

        private void Start()
        {
            AutoLinkUI();
            ResetUI();
        }

        private void Update()
        {
            // Remote player avatars do not have active first-person monitor UI on the Server or other Clients.
            // Their radar state is driven strictly by SetRemoteRadar() from PlayerNetworkSync.
            if (isRemote)
            {
                return;
            }

            if (radarText != null && radarText.gameObject == null) radarText = null;
            if (countdownText != null && countdownText.gameObject == null) countdownText = null;

            AutoLinkUI();

            // Prevent scanning if the player is not holding the monitor OR not on the radar screen (Screen 9)
            if (!IsHoldingAndOnRadarScreen())
            {
                if (isActive)
                {
                    isActive = false;
                    OnRadarSignalBroadcast?.Invoke(false, transform.position);
                    ResetUI();
                }
                return; // Stop update loop here, blocking toggle input and scanning
            }

            HandleInput();

            if (isActive)
            {
                activeTimer += Time.deltaTime;
                UpdateCountdownUI();

                BroadcastSignal();
                PingDistanceToPlayer();
            }
        }

        // Checks if the UI text is actually active and visible in the scene
        private bool IsHoldingAndOnRadarScreen()
        {
            return radarText != null && radarText.gameObject.activeInHierarchy;
        }

        private void AutoLinkUI()
        {
            if (radarText != null && countdownText != null) return;

            TextMeshProUGUI[] allTexts = GetComponentsInChildren<TextMeshProUGUI>(true);
            foreach (var t in allTexts)
            {
                bool isHiddenTemplate = false;
                Transform curr = t.transform;
                while (curr != null)
                {
                    if (curr.name.Contains("HeldTemplate_"))
                    {
                        isHiddenTemplate = true;
                        break;
                    }
                    curr = curr.parent;
                }

                if (isHiddenTemplate) continue;

                if (t.gameObject.name == "Num" && radarText == null) radarText = t;
                if (t.gameObject.name == "Countdown" && countdownText == null) countdownText = t;
            }
        }

        /*
        private void HandleInput()
        {
            if (Input.GetKeyDown(toggleKey))
            {
                isActive = !isActive;

                if (!isActive)
                {
                    OnRadarSignalBroadcast?.Invoke(false, transform.position);
                    ResetUI();
                }
                else
                {
                    if (radarText != null)
                    {
                        radarText.text = "INIT...";
                        radarText.color = Color.white;
                    }

                    activeTimer = 0f;

                    if (startRadarClip != null)
                    {
                        audioSource.pitch = 1f;
                        audioSource.PlayOneShot(startRadarClip);
                    }

                    if (radarPulseObject != null)
                    {
                        StartCoroutine(SpawnShockwaveEffect());
                    }

                    pingTimer = currentPingInterval;
                }
            }
        }*/

        private void HandleInput()
        {
            if (isRemote) return; // Bản sao của người khác không được tự đọc bàn phím của máy mình!

            if (Input.GetKeyDown(toggleKey))
            {
                ApplyRadarState(!isActive);
            }
        }

        private void ApplyRadarState(bool active)
        {
            isActive = active;

            if (!isActive)
            {
                OnRadarSignalBroadcast?.Invoke(false, transform.position);
                ResetUI();
            }
            else
            {
                if (radarText != null)
                {
                    radarText.text = "INIT...";
                    radarText.color = Color.white;
                }
                activeTimer = 0f;
                if (startRadarClip != null && audioSource != null)
                {
                    audioSource.pitch = 1f;
                    audioSource.PlayOneShot(startRadarClip);
                }
                if (radarPulseObject != null)
                {
                    StartCoroutine(SpawnShockwaveEffect());
                }
                pingTimer = currentPingInterval;
            }
        }

        private void ResetUI()
        {
            if (radarText != null)
            {
                radarText.text = "--- M";
                radarText.color = Color.white;
            }
            if (countdownText != null)
            {
                countdownText.text = "Countdown: --";
                countdownText.color = Color.white;
            }
        }

        private void UpdateCountdownUI()
        {
            if (countdownText == null) return;

            float remainingTime = Mathf.Max(0f, maxSafeTime - activeTimer);
            countdownText.text = $"Countdown: {remainingTime:F1}s";

            if (remainingTime <= 0f)
            {
                countdownText.color = Color.red;
            }
            else
            {
                countdownText.color = Color.white;
            }
        }

        private void BroadcastSignal()
        {
            OnRadarSignalBroadcast?.Invoke(true, transform.position);
        }

        private void PingDistanceToPlayer()
        {
            pingTimer += Time.deltaTime;

            if (pingTimer >= currentPingInterval)
            {
                pingTimer = 0f;

                var singleEnemies = FindObjectsOfType<StaticDistanceEnemy>();

                // Display "NO TARGET" when the level is a safe zone or enemies are dead
                if (singleEnemies.Length == 0)
                {
                    if (radarText != null)
                    {
                        radarText.text = "NO TARGET";
                        radarText.color = Color.gray;
                    }
                    PlayPingSound(beepingClip, 1.0f);
                    currentPingInterval = normalPingInterval;
                    return;
                }

                float closestDistance = float.MaxValue;

                foreach (var enemy in singleEnemies)
                {
                    if (enemy == null) continue;
                    var enemyHealth = enemy.GetComponent<HealthComponent>();
                    if (enemyHealth != null && enemyHealth.IsDead) continue;
                    float dist = Vector3.Distance(transform.position, enemy.transform.position);
                    if (dist < closestDistance) closestDistance = dist;
                }

                if (closestDistance != float.MaxValue)
                {
                    if (radarText != null)
                    {
                        radarText.text = $"{closestDistance:F1} M";

                        if (closestDistance <= 3f)
                        {
                            radarText.color = Color.red;
                            currentPingInterval = redPingInterval;
                            PlayPingSound(warningClip, 2.5f);
                        }
                        else if (closestDistance <= 8f)
                        {
                            radarText.color = Color.yellow;
                            currentPingInterval = yellowPingInterval;
                            PlayPingSound(warningClip, 1.5f);
                        }
                        else
                        {
                            radarText.color = Color.white;
                            currentPingInterval = normalPingInterval;
                            PlayPingSound(beepingClip, 1.0f);
                        }
                    }
                }
                else
                {
                    if (radarText != null)
                    {
                        radarText.text = "NO TARGET";
                        radarText.color = Color.gray;
                    }
                    PlayPingSound(beepingClip, 1.0f);
                    currentPingInterval = normalPingInterval;
                }
            }
        }

        private void PlayPingSound(AudioClip clip, float speedPitch)
        {
            if (clip != null)
            {
                audioSource.pitch = speedPitch;
                audioSource.PlayOneShot(clip);
            }
        }

        private IEnumerator SpawnShockwaveEffect()
        {
            if (radarPulseObject == null) yield break;

            radarPulseObject.transform.localScale = Vector3.zero;
            radarPulseObject.SetActive(true);

            float currentRadius = 0f;

            while (currentRadius < shockwaveMaxRadius)
            {
                currentRadius += shockwaveExpandSpeed * Time.deltaTime;
                radarPulseObject.transform.localScale = Vector3.one * currentRadius;
                yield return null;
            }

            radarPulseObject.SetActive(false);
        }

        public void SetRemoteMode(bool remote)
        {
            isRemote = remote;
            if (audioSource != null)
            {
                // Nếu là máy mình thì nghe 2D (0f), nếu là Radar trên tay bạn bè thì phát âm thanh 3D (1f)!
                audioSource.spatialBlend = remote ? 1f : 0f;
                audioSource.maxDistance = 20f;
                audioSource.rolloffMode = AudioRolloffMode.Linear;
            }
        }

        /// <summary>
        /// Turns the local radar off without marking this instance as a remote copy.
        /// </summary>
        public void DeactivateLocal()
        {
            if (!isActive)
                return;

            ApplyRadarState(false);
        }

        public void SetRemoteRadar(bool active)
        {
            isRemote = true;
            if (isActive == active) return;
            ApplyRadarState(active);
        }

        public void FillCharge()
        {
            activeTimer = 0f;
            UpdateCountdownUI();
        }
    }
}
