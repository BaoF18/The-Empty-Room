using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Photon.Pun;
using TER.EnemyAI.Base;

namespace TER.EnemyAI.Network
{
    // Kế thừa thêm IPunObservable để đồng bộ thanh Tức giận (Anger) siêu mượt
    public class SensoryBorrowEnemy_Net : EnemyBase_Net, IPunObservable
    {
        public static List<SensoryBorrowEnemy_Net> AllEnemies = new List<SensoryBorrowEnemy_Net>();
        public static event Action<bool> OnSuperChaseTriggered;

        [Header("Dual Detection Settings")]
        public float maxToleranceTime = 5.0f;
        public float centerScreenTolerance = 0.2f;
        public LayerMask obstacleMask;

        [Header("Wander Settings (Idle)")]
        public float wanderRadius = 15f;
        public float wanderTime = 6f;
        public float idleWaitTime = 4f;
        private float wanderTimer = 0f;
        private bool isWandering = false;

        [Header("Audio Settings")]
        public AudioClip lookClip;
        public AudioClip crackClip;
        public AudioClip screamClip;
        public AudioClip musicClip;

        public AudioSource buildUpSource;
        public AudioSource screamSource;
        public AudioSource musicSource;

        public float DangerPercentage => currentAnger / maxToleranceTime;
        private float currentAnger = 0f;

        private Camera mainCam;
        private float stareGraceTimer = 0f;
        private bool amIObserving = false; 
        public bool localDeviceIsBorrowing = false; 

        private HashSet<int> observingPlayerIDs = new HashSet<int>();

        protected override void Awake()
        {
            base.Awake();
            mainCam = Camera.main;
        }

        private void OnEnable() => AllEnemies.Add(this);
        private void OnDisable() => AllEnemies.Remove(this);

        protected override void Start()
        {
            base.Start();

            if (!PhotonNetwork.IsMasterClient)
            {
                if (agent != null) agent.enabled = false;
            }
        }

        public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
        {
            if (stream.IsWriting)
            {
                stream.SendNext(currentAnger);
            }
            else
            {
                currentAnger = (float)stream.ReceiveNext();
            }
        }

        protected override void Update()
        {
            if (currentState != EnemyState.Attacking)
            {
                ProcessLocalObservation();
            }

            UpdateAudioBuildup();

            base.Update();
        }

        private void ProcessLocalObservation()
        {
            bool isStaredDirectly = CheckDirectStare();

            if (isStaredDirectly) stareGraceTimer = 0.5f;
            else if (stareGraceTimer > 0f)
            {
                stareGraceTimer -= Time.deltaTime;
                isStaredDirectly = true;
            }

            bool currentlyObserving = isStaredDirectly || localDeviceIsBorrowing;

            if (currentlyObserving != amIObserving)
            {
                amIObserving = currentlyObserving;
                photonView.RPC("RpcReportObservation", RpcTarget.MasterClient, PhotonNetwork.LocalPlayer.ActorNumber, amIObserving);
            }
        }

        [PunRPC]
        private void RpcReportObservation(int actorNumber, bool isObserving)
        {
            if (!PhotonNetwork.IsMasterClient) return;

            if (isObserving) observingPlayerIDs.Add(actorNumber);
            else observingPlayerIDs.Remove(actorNumber);
        }

        protected override void HandleStateMachine()
        {
            if (!PhotonNetwork.IsMasterClient) return;

            if (currentState == EnemyState.Attacking)
            {
                if (currentTarget != null)
                {
                    agent.SetDestination(currentTarget.position);
                    agent.isStopped = false;
                }
                return;
            }

            if (observingPlayerIDs.Count > 0)
            {
                currentAnger += Time.deltaTime;
                if (currentAnger >= maxToleranceTime)
                {
                    ChangeState(EnemyState.Attacking); 
                }
            }
            else
            {
                currentAnger -= Time.deltaTime * 1.5f;
            }
            currentAnger = Mathf.Clamp(currentAnger, 0f, maxToleranceTime);

            if (currentState != EnemyState.Attacking) ProcessWandering();
        }

        public override void ChangeState(EnemyState newState)
        {
            if (currentState == newState || !PhotonNetwork.IsMasterClient) return;
            photonView.RPC("RpcSyncState_Borrow", RpcTarget.All, (int)newState);
        }

        [PunRPC]
        private void RpcSyncState_Borrow(int newStateInt)
        {
            EnemyState newState = (EnemyState)newStateInt;
            previousState = currentState;
            currentState = newState;
            stateTime = 0f;

            if (newState == EnemyState.Attacking)
            {
                TriggerSuperChaseLocal();
            }
        }

        private void UpdateAudioBuildup()
        {
            if (currentState == EnemyState.Attacking) return; 

            if (currentAnger > 0)
            {
                if (buildUpSource != null && lookClip != null)
                {
                    if (!buildUpSource.isPlaying)
                    {
                        buildUpSource.clip = lookClip;
                        buildUpSource.Play();
                    }
                    buildUpSource.volume = DangerPercentage;
                }
            }
            else
            {
                if (buildUpSource != null && buildUpSource.isPlaying)
                {
                    buildUpSource.Stop();
                }
            }
        }

        private void TriggerSuperChaseLocal()
        {
            if (PhotonNetwork.IsMasterClient && agent != null) agent.speed *= 2f;

            if (buildUpSource != null) buildUpSource.Stop();

            if (screamSource != null && crackClip != null)
                screamSource.PlayOneShot(crackClip);

            StartCoroutine(PlayChaseAudioRoutine());
            OnSuperChaseTriggered?.Invoke(true);
        }

        private IEnumerator PlayChaseAudioRoutine()
        {
            yield return new WaitForSeconds(1.0f);

            if (screamSource != null && screamClip != null)
            {
                screamSource.clip = screamClip;
                screamSource.loop = true;
                screamSource.volume = 1f;
                screamSource.Play();
            }

            if (musicSource != null && musicClip != null)
            {
                musicSource.clip = musicClip;
                musicSource.loop = true;
                musicSource.volume = 1f;
                musicSource.Play();
            }
        }

        private void ProcessWandering()
        {
            wanderTimer -= Time.deltaTime;
            if (wanderTimer <= 0)
            {
                isWandering = !isWandering;
                wanderTimer = isWandering ? wanderTime : idleWaitTime;

                if (isWandering && agent.isOnNavMesh)
                {
                    Vector3 randomPoint = transform.position + UnityEngine.Random.insideUnitSphere * wanderRadius;
                    if (NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, wanderRadius, NavMesh.AllAreas))
                    {
                        agent.SetDestination(hit.position);
                        agent.isStopped = false;
                    }
                    else isWandering = false;
                }
                else if (agent.isOnNavMesh) agent.isStopped = true;
            }
        }

        private bool CheckDirectStare()
        {
            if (mainCam == null) return false;

            Vector3 targetPos = transform.position + Vector3.up * 1.5f;
            Vector3 vp = mainCam.WorldToViewportPoint(targetPos);

            if (vp.z > 0 && Mathf.Abs(vp.x - 0.5f) < centerScreenTolerance && Mathf.Abs(vp.y - 0.5f) < centerScreenTolerance)
            {
                Vector3 startPos = mainCam.transform.position;
                Vector3 dir = (targetPos - startPos).normalized;
                float dist = Vector3.Distance(startPos, targetPos);

                if (Physics.Raycast(startPos, dir, out RaycastHit hit, dist, obstacleMask))
                {
                    if (hit.collider.transform.IsChildOf(this.transform) || hit.collider.gameObject == this.gameObject) return true;
                    if (hit.collider.transform.root == mainCam.transform.root) return true;

                    return false;
                }
                return true;
            }
            return false;
        }
    }
}