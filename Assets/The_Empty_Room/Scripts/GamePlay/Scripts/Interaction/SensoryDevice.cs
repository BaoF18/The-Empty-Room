using TER.EnemyAI;
using TER.EnemyAI.Network;
using TER.Player.Input;
using TMPro;
using UnityEngine;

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

        private SensoryBorrowEnemy_Net currentEnemy_Multi;
        private SensoryBorrowEnemy currentEnemy;
        private bool isBorrowing = false;
        private bool isPenaltyActive = false;

        private PlayerInputReader inputReader;
        private bool wasSensoryHolding = false;
        /*
        private void Awake()
        {
            inputReader = GetComponentInParent<PlayerInputReader>();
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
        }*/

        private void Awake()
        {
            if (playerCam == null) playerCam = Camera.main;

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
        }

        private void OnEnable()
        {
            SensoryBorrowEnemy.OnSuperChaseTriggered += TriggerPenalty;
            SensoryBorrowEnemy_Net.OnSuperChaseTriggered += TriggerPenalty;
        }

        private void OnDisable()
        {
            SensoryBorrowEnemy.OnSuperChaseTriggered -= TriggerPenalty;
            SensoryBorrowEnemy_Net.OnSuperChaseTriggered -= TriggerPenalty;
        }

        private void Update()
        {

            if (inputReader != null)
            {
                bool isHolding = inputReader.IsSensoryHolding;
                if (isHolding && !wasSensoryHolding) StartBorrowing();
                if (!isHolding && wasSensoryHolding) StopBorrowing();
                wasSensoryHolding = isHolding;
            }

            //if (Input.GetKeyDown(holdKey)) StartBorrowing();
            //if (Input.GetKeyUp(holdKey)) StopBorrowing();

            /*
            if (isBorrowing && currentEnemy != null)
            {
                playerCam.transform.position = currentEnemy.transform.position + Vector3.up * 1.5f;
                playerCam.transform.rotation = currentEnemy.transform.rotation;
            }

            // --- TÌM CON QUÁI ĐANG TỨC GIẬN NHẤT ĐỂ HIỂN THỊ CHỮ ---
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
            }*/

            if (isBorrowing)
            {
                Transform targetCamPos = null;
                if (currentEnemy != null) targetCamPos = currentEnemy.transform;
                else if (currentEnemy_Multi != null) targetCamPos = currentEnemy_Multi.transform;

                if (targetCamPos != null)
                {
                    playerCam.transform.position = targetCamPos.position + Vector3.up * 1.5f;
                    playerCam.transform.rotation = targetCamPos.rotation;
                }
            }

            if (!isPenaltyActive)
            {
                float maxDanger = 0f;

                foreach (var enemy in SensoryBorrowEnemy.AllEnemies)
                {
                    if (enemy.DangerPercentage > maxDanger) maxDanger = enemy.DangerPercentage;
                }
                foreach (var enemy in SensoryBorrowEnemy_Net.AllEnemies)
                {
                    if (enemy.DangerPercentage > maxDanger) maxDanger = enemy.DangerPercentage;
                }

                UpdateEffects(maxDanger);
            }
        }

        /*
        private void StartBorrowing()
        {
            if (isPenaltyActive) return;
            FindClosestEnemy();
            if (currentEnemy == null) return;

            isBorrowing = true;
            currentEnemy.isObservedByDevice = true;
            playerCam.transform.SetParent(null);
        }*/

        private void StartBorrowing()
        {
            if (isPenaltyActive) return;
            FindClosestEnemy(); 

            if (currentEnemy == null && currentEnemy_Multi == null) return;

            isBorrowing = true;

            if (currentEnemy != null) currentEnemy.isObservedByDevice = true;
            if (currentEnemy_Multi != null) currentEnemy_Multi.localDeviceIsBorrowing = true;

            playerCam.transform.SetParent(null);
        }

        private void StopBorrowing()
        {
            if (!isBorrowing) return;
            isBorrowing = false;
            if (currentEnemy != null) currentEnemy.isObservedByDevice = false;
            if (currentEnemy_Multi != null) currentEnemy_Multi.localDeviceIsBorrowing = false;

            playerCam.transform.SetParent(originalCamParent);
            playerCam.transform.localPosition = originalCamLocalPos;
            playerCam.transform.localRotation = originalCamLocalRot;
        }

        /*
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
        }*/

        private void FindClosestEnemy()
        {
            float closestDist = float.MaxValue;
            currentEnemy = null;
            currentEnemy_Multi = null;

            foreach (var enemy in SensoryBorrowEnemy.AllEnemies)
            {
                float dist = Vector3.Distance(transform.position, enemy.transform.position);
                if (dist < closestDist)
                {
                    closestDist = dist;
                    currentEnemy = enemy;
                    currentEnemy_Multi = null; 
                }
            }

            foreach (var enemy in SensoryBorrowEnemy_Net.AllEnemies)
            {
                float dist = Vector3.Distance(transform.position, enemy.transform.position);
                if (dist < closestDist)
                {
                    closestDist = dist;
                    currentEnemy_Multi = enemy;
                    currentEnemy = null; 
                }
            }
        }

        /*
        private void UpdateEffects(float dangerPct)
        {
            if (isPenaltyActive) return;

            if (dangerPct > 0.1f)
            {
                playerCam.fieldOfView = Mathf.Lerp(60f, 35f, dangerPct);
                Vector3 basePos = isBorrowing ? (currentEnemy.transform.position + Vector3.up * 1.5f) : originalCamLocalPos;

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
        }*/

        private void UpdateEffects(float dangerPct)
        {
            if (isPenaltyActive) return;

            if (dangerPct > 0.1f)
            {
                playerCam.fieldOfView = Mathf.Lerp(60f, 35f, dangerPct);

                // Lấy tọa độ gốc để rung
                Vector3 basePos = originalCamLocalPos;
                if (isBorrowing)
                {
                    if (currentEnemy != null) basePos = currentEnemy.transform.position + Vector3.up * 1.5f;
                    else if (currentEnemy_Multi != null) basePos = currentEnemy_Multi.transform.position + Vector3.up * 1.5f;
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
