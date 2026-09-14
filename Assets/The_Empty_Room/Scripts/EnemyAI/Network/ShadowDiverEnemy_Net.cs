using System.Collections;
using System.Collections.Generic;
using TER.EnemyAI.Base;
using TER.Player.Core; 
using UnityEngine;
using UnityEngine.AI;
using Photon.Pun;
using UnityEngine.Events;

namespace TER.EnemyAI.Network
{
    [RequireComponent(typeof(AudioSource))]
    public class ShadowDiverEnemy_Net : EnemyBase_Net
    {
        public static List<ShadowDiverEnemy_Net> activeDivers = new List<ShadowDiverEnemy_Net>();

        [Header("Debug")]
        public bool forceHuntingMode = false;

        [Header("Shadow Diver Settings")]
        public float vanishRadius = 2.5f;
        public float reachRadius = 6f;
        public LayerMask lightLayer;
        public LayerMask obstacleLayer;

        [Header("Sanity & Glitch")]
        public float glitchTriggerRadius = 15f;

        [Header("Stalking Jumpscare (Punishment)")]
        public AudioSource audioSource;
        public AudioClip[] jumpscareClips;
        [Range(1, 5)] public int jumpscareVolumeBoost = 2;
        public AudioClip[] caveSoundClips;
        [Range(0f, 1f)] public float caveSoundVolume = 0.4f;

        [Header("Kill Jumpscare (Hunting Cinematic)")]
        public AudioClip corruptionClip;
        public AudioClip approachingClip;
        public AudioClip[] attackJumpscareClips;

        [Header("Integration Hooks")]
        public UnityEvent OnPlayerRooted;
        public UnityEvent OnPlayerReleased;
        public UnityEvent OnPlayerInstaKill;
        public ParticleSystem reachParticles;

        private bool isHuntingMode = false;
        private bool isReaching = false;
        private bool isJumpscaring = false;

        private GameObject localStalkJumpscareUI;
        private GameObject localKillJumpscareUI;
        private CameraGlitchEffect localCameraGlitch;
        private PlayerMovementController localPlayerMovement;

        [Header("Stalking Behavior")]
        public float wanderRadius = 15f;
        public float stareTime = 4f;
        public float wanderTime = 6f;
        private float stalkTimer = 0f;
        private bool isWandering = false;

        private MaterialPropertyBlock propBlock;
        private Dictionary<Renderer, Color> originalEmissions = new Dictionary<Renderer, Color>();

        private void OnEnable()
        {
            activeDivers.Add(this);
            propBlock = new MaterialPropertyBlock();
            if (audioSource == null) audioSource = GetComponent<AudioSource>();

            if (PhotonNetwork.IsMasterClient) DecideBehavior();
        }

        private void OnDisable()
        {
            activeDivers.Remove(this);
        }

        protected override void Start()
        {
            base.Start();

            if (!PhotonNetwork.IsMasterClient)
            {
                if (agent != null) agent.enabled = false;
            }
        }

        private void DecideBehavior()
        {
            if (!PhotonNetwork.IsMasterClient) return;

            isHuntingMode = forceHuntingMode || (Random.value > 0.7f);
            isReaching = false;
            isJumpscaring = false;
            ChangeState(isHuntingMode ? EnemyState.Chasing : EnemyState.Idle);
        }

        private void CacheLocalPlayerEffects()
        {
            if (localStalkJumpscareUI != null) return;

            GameObject[] players = GameObject.FindGameObjectsWithTag("Player");
            foreach (GameObject p in players)
            {
                PhotonView pv = p.GetComponent<PhotonView>();
                if (pv != null && pv.IsMine)
                {
                    localPlayerMovement = p.GetComponent<PlayerMovementController>();
                    localCameraGlitch = p.GetComponentInChildren<CameraGlitchEffect>(true);

                    Transform[] allChildren = p.GetComponentsInChildren<Transform>(true);
                    foreach (Transform child in allChildren)
                    {
                        if (child.name == "Jumpscare_Screen") localStalkJumpscareUI = child.gameObject;
                        if (child.name == "KillJumpscare_Screen") localKillJumpscareUI = child.gameObject;
                    }
                    break;
                }
            }
        }

        protected override void HandleStateMachine()
        {
            if (!PhotonNetwork.IsMasterClient) return;

            if (isJumpscaring) return;

            if (currentTarget == null) return;

            float distanceToPlayer = GetFlatDistance(transform.position, currentTarget.position);

            if (!isHuntingMode) ProcessStalking(distanceToPlayer);
            else ProcessHunting(distanceToPlayer);
        }

        private void ProcessStalking(float distance)
        {
            if (distance <= vanishRadius && HasLineOfSight())
            {
                isJumpscaring = true;
                agent.isStopped = true;

                photonView.RPC("RpcPlayStalkJumpscare", RpcTarget.All);

                Invoke("VanishAndRelocate", 1f); 
                return;
            }

            stalkTimer -= Time.deltaTime;
            if (stalkTimer <= 0)
            {
                isWandering = !isWandering;
                stalkTimer = isWandering ? wanderTime : stareTime;

                if (isWandering && agent.isOnNavMesh)
                {
                    Vector3 randomPoint = transform.position + Random.insideUnitSphere * wanderRadius;
                    if (NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, wanderRadius, NavMesh.AllAreas))
                    {
                        agent.SetDestination(hit.position);
                        agent.isStopped = false;
                    }
                    else isWandering = false;
                }
                else if (agent.isOnNavMesh) agent.isStopped = true;
            }

            if (!isWandering)
            {
                Vector3 lookPos = currentTarget.position;
                lookPos.y = transform.position.y;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookPos - transform.position), Time.deltaTime * 5f);
            }
        }

        private void ProcessHunting(float distance)
        {
            if (isReaching || !agent.isOnNavMesh) return;

            agent.isStopped = false;
            agent.SetDestination(currentTarget.position);

            if (distance <= reachRadius && HasLineOfSight())
            {
                isReaching = true;
                isJumpscaring = true;
                agent.isStopped = true;

                PhotonView targetView = currentTarget.GetComponent<PhotonView>();
                if (targetView != null)
                {
                    photonView.RPC("RpcStartHuntingCinematic", targetView.Owner);
                    StartCoroutine(MasterShadowReachRoutine(targetView.Owner));
                }
            }
        }

        [PunRPC]
        private void RpcPlayStalkJumpscare()
        {
            if (audioSource != null)
            {
                if (jumpscareClips.Length > 0)
                    audioSource.PlayOneShot(jumpscareClips[Random.Range(0, jumpscareClips.Length)], 1f);
                if (caveSoundClips.Length > 0)
                    audioSource.PlayOneShot(caveSoundClips[Random.Range(0, caveSoundClips.Length)], caveSoundVolume);
            }

            CacheLocalPlayerEffects();
            if (localStalkJumpscareUI != null) StartCoroutine(FlashUI(localStalkJumpscareUI, 0.5f));
        }

        [PunRPC]
        private void RpcStartHuntingCinematic()
        {
            CacheLocalPlayerEffects();

            if (localPlayerMovement != null) localPlayerMovement.enabled = false;
            if (localCameraGlitch != null) localCameraGlitch.StartCinematicGlitch();
            OnPlayerRooted?.Invoke();

            if (audioSource != null && corruptionClip != null)
                audioSource.PlayOneShot(corruptionClip, 1f);
        }

        [PunRPC]
        private void RpcFinishHuntingCinematic()
        {
            CacheLocalPlayerEffects();

            if (audioSource != null && attackJumpscareClips.Length > 0)
                audioSource.PlayOneShot(attackJumpscareClips[Random.Range(0, attackJumpscareClips.Length)], 1f);

            if (localKillJumpscareUI != null) localKillJumpscareUI.SetActive(true);

            OnPlayerInstaKill?.Invoke();
        }

        private IEnumerator MasterShadowReachRoutine(Photon.Realtime.Player victimPlayer)
        {
            if (reachParticles != null) reachParticles.Play();

            float targetDistance = 1.2f;
            float distanceToCover = GetFlatDistance(transform.position, currentTarget.position) - targetDistance;
            if (distanceToCover < 0) distanceToCover = 0;

            float originalSpeed = agent.speed;
            float originalStoppingDist = agent.stoppingDistance;

            agent.speed = Mathf.Max(0.1f, distanceToCover / 6f);
            agent.stoppingDistance = targetDistance;
            if (agent.isOnNavMesh) agent.isStopped = false;

            float timer = 0f;

            while (timer < 1f)
            {
                timer += Time.deltaTime;
                yield return null;
            }

            photonView.RPC("RpcPlayApproachingSound", RpcTarget.All);

            while (timer < 6f)
            {
                if (agent.isOnNavMesh && currentTarget != null) agent.SetDestination(currentTarget.position);
                timer += Time.deltaTime;
                yield return null;
            }

            agent.isStopped = true;

            photonView.RPC("RpcFinishHuntingCinematic", victimPlayer);

            yield return new WaitForSeconds(2f);

            if (reachParticles != null) reachParticles.Stop();

            agent.speed = originalSpeed;
            agent.stoppingDistance = originalStoppingDist;
            VanishAndRelocate();
        }

        [PunRPC]
        private void RpcPlayApproachingSound()
        {
            if (audioSource != null && approachingClip != null)
                audioSource.PlayOneShot(approachingClip, 1f);
        }

        private IEnumerator FlashUI(GameObject uiElement, float duration)
        {
            uiElement.SetActive(true);
            yield return new WaitForSeconds(duration);
            uiElement.SetActive(false);
        }

        private float GetFlatDistance(Vector3 pos1, Vector3 pos2)
        {
            pos1.y = 0;
            pos2.y = 0;
            return Vector3.Distance(pos1, pos2);
        }

        private bool HasLineOfSight()
        {
            Vector3 origin = transform.position + Vector3.up;
            Vector3 target = currentTarget.position + Vector3.up;

            if (Physics.Linecast(origin, target, out RaycastHit hit, obstacleLayer, QueryTriggerInteraction.Ignore))
                return false;
            return true;
        }

        private void VanishAndRelocate()
        {
            Vector3 randomPoint = currentTarget.position + Random.insideUnitSphere * 40f;
            if (NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, 40f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
                DecideBehavior();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (((1 << other.gameObject.layer) & lightLayer) != 0) ToggleLight(other, false);
        }

        private void OnTriggerExit(Collider other)
        {
            if (((1 << other.gameObject.layer) & lightLayer) != 0)
            {
                bool isCoveredByAnother = false;
                foreach (ShadowDiverEnemy_Net diver in activeDivers)
                {
                    if (diver != this && diver.gameObject.activeInHierarchy)
                    {
                        if (Vector3.Distance(diver.transform.position, other.transform.position) <= 12f)
                        {
                            isCoveredByAnother = true;
                            break;
                        }
                    }
                }
                if (!isCoveredByAnother) ToggleLight(other, true);
            }
        }

        private void ToggleLight(Collider c, bool turnOn)
        {
            Light[] lights = c.GetComponentsInChildren<Light>();
            foreach (Light l in lights) l.enabled = turnOn;

            Renderer[] renderers = c.GetComponentsInChildren<Renderer>();
            foreach (Renderer r in renderers)
            {
                if (!originalEmissions.ContainsKey(r))
                {
                    if (r.material.HasProperty("_EmissiveColor"))
                        originalEmissions[r] = r.material.GetColor("_EmissiveColor");
                    else
                        originalEmissions[r] = Color.black;
                }

                r.GetPropertyBlock(propBlock);
                Color targetColor = turnOn ? originalEmissions[r] : Color.black;
                propBlock.SetColor("_EmissiveColor", targetColor);
                r.SetPropertyBlock(propBlock);
            }
        }
    }
}