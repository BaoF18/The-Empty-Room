using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TER.EnemyAI.Base;

namespace TER.EnemyAI
{
    public class SensoryBorrowEnemy : EnemyBase
    {
        public static List<SensoryBorrowEnemy> AllEnemies = new List<SensoryBorrowEnemy>();
        public static event Action<bool> OnSuperChaseTriggered;

        [Header("Dual Detection Settings")]
        public float maxToleranceTime = 5.0f;
        public float centerScreenTolerance = 0.2f;
        public LayerMask obstacleMask;

        [Header("Audio Settings")]
        public AudioClip lookClip;
        public AudioClip crackClip;
        public AudioClip screamClip;
        public AudioClip musicClip;

        public AudioSource buildUpSource;
        public AudioSource screamSource;
        public AudioSource musicSource; 

        public bool isObservedByDevice = false;
        public float DangerPercentage => currentAnger / maxToleranceTime;

        private float currentAnger = 0f;
        private bool isSuperChasing = false;
        private Camera mainCam;
        private float stareGraceTimer = 0f;

        protected override void Awake()
        {
            base.Awake();
            mainCam = Camera.main;
        }

        private void OnEnable() => AllEnemies.Add(this);
        private void OnDisable() => AllEnemies.Remove(this);

        protected override void HandleStateMachine()
        {
            if (isSuperChasing)
            {
                if (playerTransform != null)
                {
                    agent.SetDestination(playerTransform.position);
                    agent.isStopped = false;
                }
                return;
            }

            bool isStaredDirectly = CheckDirectStare();

            if (isStaredDirectly)
            {
                stareGraceTimer = 0.5f;
            }
            else if (stareGraceTimer > 0f)
            {
                stareGraceTimer -= Time.deltaTime;
                isStaredDirectly = true;
            }

            if (isObservedByDevice || isStaredDirectly)
            {
                currentAnger += Time.deltaTime;

                if (buildUpSource != null && lookClip != null)
                {
                    if (!buildUpSource.isPlaying)
                    {
                        buildUpSource.clip = lookClip;
                        buildUpSource.Play();
                    }
                    buildUpSource.volume = DangerPercentage;
                }

                if (currentAnger >= maxToleranceTime) TriggerSuperChase();
            }
            else
            {
                currentAnger -= Time.deltaTime * 1.5f;

                if (buildUpSource != null && buildUpSource.isPlaying)
                {
                    buildUpSource.volume = DangerPercentage;
                    if (currentAnger <= 0f) buildUpSource.Stop();
                }
            }

            currentAnger = Mathf.Clamp(currentAnger, 0f, maxToleranceTime);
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

        private void TriggerSuperChase()
        {
            isSuperChasing = true;
            agent.speed *= 2f;

            if (buildUpSource != null) buildUpSource.Stop();

            if (screamSource != null && crackClip != null)
            {
                screamSource.PlayOneShot(crackClip);
            }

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
    }
}
