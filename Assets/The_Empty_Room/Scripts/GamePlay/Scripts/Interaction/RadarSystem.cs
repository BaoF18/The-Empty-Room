using Photon.Pun;
using System;
using System.Collections;
using TER.EnemyAI;
using TER.EnemyAI.Network; 
using TER.Player.Input;
using TMPro;
using UnityEngine;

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

        [Header("UI Reference")]
        public TextMeshProUGUI radarText;

        [Header("Audio (Radar Sounds)")]
        public AudioClip startRadarClip;
        public AudioClip beepingClip;
        public AudioClip warningClip;
        private AudioSource audioSource;

        [Header("Visual Shockwave (Child Object)")]
        public GameObject radarPulseObject;
        public float shockwaveExpandSpeed = 30f;
        public float shockwaveMaxRadius = 50f;

        public bool IsRadarActive => isActive;
        private bool isActive = false;
        private float pingTimer = 0f;
        private float currentPingInterval;
        private StaticDistanceEnemy[] activeEnemies;
        private PhotonView pv;

        private PlayerInputReader inputReader;

        private void Awake()
        {
            audioSource = GetComponent<AudioSource>();
            audioSource.spatialBlend = 0f;
            audioSource.playOnAwake = false;
            currentPingInterval = normalPingInterval;
            pv = GetComponent<PhotonView>();
            inputReader = GetComponentInParent<PlayerInputReader>();
        }

        private void OnEnable()
        {
            if (inputReader != null) inputReader.OnRadarToggleEvent += ToggleRadarState;
        }
        private void OnDisable()
        {
            if (inputReader != null) inputReader.OnRadarToggleEvent -= ToggleRadarState;
        }

        private void Start()
        {
            if (radarText != null) radarText.text = "";
        }

        private void Update()
        {
            if (pv != null && !pv.IsMine) return;

            if (isActive)
            {
                BroadcastSignal();
                PingDistanceToPlayer();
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
                    if (radarText != null) radarText.text = "";
                }
                else
                {
                    //activeEnemies = FindObjectsOfType<StaticDistanceEnemy>();
                    if (radarText != null)
                    {
                        radarText.text = "Initializing...";
                        radarText.color = Color.white;
                    }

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

        private void ToggleRadarState()
        {
            isActive = !isActive;

            if (!isActive)
            {
                OnRadarSignalBroadcast?.Invoke(false, transform.position);
                if (radarText != null) radarText.text = "";
            }
            else
            {
                //activeEnemies = FindObjectsOfType<StaticDistanceEnemy>();
                if (radarText != null)
                {
                    radarText.text = "Initializing...";
                    radarText.color = Color.white;
                }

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

        private void BroadcastSignal()
        {
            OnRadarSignalBroadcast?.Invoke(true, transform.position);
        }

        /*
        private void PingDistanceToPlayer()
        {
            pingTimer += Time.deltaTime;

            if (pingTimer >= currentPingInterval)
            {
                pingTimer = 0f;

                if (activeEnemies == null || activeEnemies.Length == 0)
                {
                    if (radarText != null) radarText.text = "No Signal";
                    PlayPingSound(beepingClip, 1.0f);
                    currentPingInterval = normalPingInterval;
                    return;
                }

                float closestDistance = float.MaxValue;

                foreach (var enemy in activeEnemies)
                {
                    if (enemy == null) continue;
                    float dist = Vector3.Distance(transform.position, enemy.transform.position);
                    if (dist < closestDistance) closestDistance = dist;
                }

                if (closestDistance != float.MaxValue)
                {
                    if (radarText != null)
                    {
                        radarText.text = $"Closest enemy in distance: {closestDistance:F1}m";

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
            }
        }*/

        private void PingDistanceToPlayer()
        {
            pingTimer += Time.deltaTime;

            if (pingTimer >= currentPingInterval)
            {
                pingTimer = 0f;

                // QUÉT TÌM CẢ 2 LOẠI QUÁI
                var singleEnemies = FindObjectsByType<StaticDistanceEnemy>(FindObjectsSortMode.None);
                var multiEnemies = FindObjectsByType<StaticDistanceEnemy_Net>(FindObjectsSortMode.None);

                if (singleEnemies.Length == 0 && multiEnemies.Length == 0)
                {
                    if (radarText != null) radarText.text = "No Signal";
                    PlayPingSound(beepingClip, 1.0f);
                    currentPingInterval = normalPingInterval;
                    return;
                }

                float closestDistance = float.MaxValue;

                // Đo khoảng cách quái Single
                foreach (var enemy in singleEnemies)
                {
                    if (enemy == null) continue;
                    float dist = Vector3.Distance(transform.position, enemy.transform.position);
                    if (dist < closestDistance) closestDistance = dist;
                }

                // Đo khoảng cách quái Multi
                foreach (var enemy in multiEnemies)
                {
                    if (enemy == null) continue;
                    float dist = Vector3.Distance(transform.position, enemy.transform.position);
                    if (dist < closestDistance) closestDistance = dist;
                }

                // Hiển thị UI và Âm thanh
                if (closestDistance != float.MaxValue)
                {
                    if (radarText != null)
                    {
                        radarText.text = $"Closest enemy in distance: {closestDistance:F1}m";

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
    }
}