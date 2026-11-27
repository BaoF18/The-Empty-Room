using UnityEngine;

namespace TER.EnemyAI
{
    /// <summary>
    /// Manages the lifecycle and transitions between different enemy phases within the Obunga prefab.
    /// Acts as the central director to enable and disable specific entity components.
    /// </summary>
    public class ObungaPhaseManager : MonoBehaviour
    {
        [Header("Phase References")]
        [Tooltip("Reference to the child GameObject handling Phase 1 and 2 (TheThing).")]
        public GameObject phase1And2Object;

        [Tooltip("Reference to the child GameObject handling the Final Phase (ThatThing).")]
        public GameObject phase3Object;

        private void Start()
        {
            // Ensure the correct initial state when the parent prefab spawns into the world
            if (phase1And2Object != null) phase1And2Object.SetActive(true);
            if (phase3Object != null) phase3Object.SetActive(false);
        }

        /// <summary>
        /// Safely deactivates the Phase 1/2 entity and activates the Phase 3 entity.
        /// This method is intended to be called by TheWatcherEnemy upon completing its final Phase 2 jumpscare.
        /// </summary>
        public void TransitionToFinalPhase()
        {
            Debug.Log("[ObungaPhaseManager] Initiating transition to the Final Phase.");

            // 1. Deactivate the old phase entity to cease its logic and rendering
            if (phase1And2Object != null)
            {
                phase1And2Object.SetActive(false);
            }

            // 2. Activate the new phase entity
            if (phase3Object != null)
            {
                phase3Object.SetActive(true);

                // 3. Trigger the specific setup logic for the final phase
                ThatThingEnemy finalPhaseScript = phase3Object.GetComponent<ThatThingEnemy>();
                if (finalPhaseScript != null)
                {
                    finalPhaseScript.InitiateFinalPhase();
                }
                else
                {
                    Debug.LogError("[ObungaPhaseManager] Critical Error: 'ThatThingEnemy' script is missing on the Phase 3 object!");
                }
            }
        }

        /// <summary>
        /// Resets Obunga back to Phase 1/2 (TheWatcher) and cleans up any active Phase 3 (ThatThing) state.
        /// </summary>
        public void ResetToInitialPhase()
        {
            Debug.Log("[ObungaPhaseManager] Resetting Obunga back to initial Phase 1.");

            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            if (phase3Object != null)
            {
                ThatThingEnemy finalPhaseScript = phase3Object.GetComponent<ThatThingEnemy>();
                if (finalPhaseScript == null)
                    finalPhaseScript = phase3Object.GetComponentInChildren<ThatThingEnemy>(true);

                if (finalPhaseScript != null)
                {
                    finalPhaseScript.ResetPhaseToHidden();
                }

                phase3Object.SetActive(false);
            }

            if (phase1And2Object != null)
            {
                if (!phase1And2Object.activeSelf)
                {
                    phase1And2Object.SetActive(true);
                }

                TheWatcherEnemy watcherScript = phase1And2Object.GetComponent<TheWatcherEnemy>();
                if (watcherScript == null)
                    watcherScript = phase1And2Object.GetComponentInChildren<TheWatcherEnemy>(true);

                if (watcherScript != null)
                {
                    watcherScript.ResetPhaseToInitial();
                }
            }
        }
    }
}