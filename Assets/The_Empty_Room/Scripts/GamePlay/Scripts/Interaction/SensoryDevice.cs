using UnityEngine;
using TMPro;
using TER.EnemyAI;

namespace TER.PlayerSystems
{
    public class SensoryDevice : MonoBehaviour
    {
        [Header("Sightjacking Setup")]
        public KeyCode holdKey = KeyCode.T;

        [Header("Cinematic Effects")]
        public Camera playerCam;
        public TextMeshProUGUI lookAwayText;
        public GameObject blindnessVolume;
        public float maxShake = 0.3f;
        public float maxTextShake = 20f;

        private Vector3 originalCamLocalPos;
        private Quaternion originalCamLocalRot;
        private Transform originalCamParent;
        private Vector2 originalTextPos;

        private SensoryBorrowEnemy currentEnemy;
        private bool isBorrowing = false;
        private bool isPenaltyActive = false;

        private TER.Player.Input.PlayerInputReader inputReader;

        private void Awake()
        {
            if (playerCam != null)
            {
                originalCamLocalPos = playerCam.transform.localPosition;
                originalCamLocalRot = playerCam.transform.localRotation;
                originalCamParent = playerCam.transform.parent;
            }
            if (lookAwayText != null)
            {
                originalTextPos = lookAwayText.rectTransform.anchoredPosition;
                lookAwayText.gameObject.SetActive(false);
            }

            inputReader = GetComponent<TER.Player.Input.PlayerInputReader>();
        }

        private void OnEnable()
        {
            SensoryBorrowEnemy.OnSuperChaseTriggered += TriggerPenalty;
        }

        private void OnDisable()
        {
            SensoryBorrowEnemy.OnSuperChaseTriggered -= TriggerPenalty;
        }

        private void Update()
        {
            bool wantsToBorrow = inputReader != null && inputReader.IsSensoryHolding;

            if (wantsToBorrow && !isBorrowing) StartBorrowing();
            if (!wantsToBorrow && isBorrowing) StopBorrowing();


            if (isBorrowing && currentEnemy != null)
            {
                playerCam.transform.position = currentEnemy.transform.position + Vector3.up * 1.5f;
                playerCam.transform.rotation = currentEnemy.transform.rotation;
            }

            if (!isPenaltyActive)
            {
                float maxDanger = 0f;
                foreach (var enemy in SensoryBorrowEnemy.AllEnemies)
                {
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
            playerCam.transform.SetParent(null);

        }

        private void StopBorrowing()
        {
            if (!isBorrowing) return;
            isBorrowing = false;
            if (currentEnemy != null) currentEnemy.isObservedByDevice = false;

            playerCam.transform.SetParent(originalCamParent);
            playerCam.transform.localPosition = originalCamLocalPos;
            playerCam.transform.localRotation = originalCamLocalRot;
        }

        

        private void FindClosestEnemy()
        {
            float closestDist = float.MaxValue;
            currentEnemy = null;

            foreach (var enemy in SensoryBorrowEnemy.AllEnemies)
            {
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
            if (isPenaltyActive) return;

            if (dangerPct > 0.1f)
            {
                playerCam.fieldOfView = Mathf.Lerp(60f, 35f, dangerPct);

                Vector3 basePos = originalCamLocalPos;
                if (isBorrowing && currentEnemy != null)
                {
                    basePos = currentEnemy.transform.position + Vector3.up * 1.5f;
                }

                if (isBorrowing)
                    playerCam.transform.position = basePos + Random.insideUnitSphere * (maxShake * dangerPct);
                else
                    playerCam.transform.localPosition = basePos + Random.insideUnitSphere * (maxShake * dangerPct);

                if (lookAwayText != null)
                {
                    lookAwayText.gameObject.SetActive(true);
                    lookAwayText.color = new Color(1, 0, 0, dangerPct);
                    lookAwayText.rectTransform.anchoredPosition = originalTextPos + Random.insideUnitCircle * (maxTextShake * dangerPct);
                }
            }
            else
            {
                if (lookAwayText != null) lookAwayText.gameObject.SetActive(false);
                if (!isBorrowing)
                {
                    playerCam.fieldOfView = Mathf.Lerp(playerCam.fieldOfView, 60f, Time.deltaTime * 5f);
                    playerCam.transform.localPosition = Vector3.Lerp(playerCam.transform.localPosition, originalCamLocalPos, Time.deltaTime * 10f);
                }
            }
        }

        private void TriggerPenalty(bool state)
        {
            isPenaltyActive = state;

            if (blindnessVolume != null) blindnessVolume.SetActive(state);
            if (lookAwayText != null) lookAwayText.gameObject.SetActive(false);

            StopBorrowing();

            playerCam.fieldOfView = 60f;
            playerCam.transform.localPosition = originalCamLocalPos;
        }
    }
}
