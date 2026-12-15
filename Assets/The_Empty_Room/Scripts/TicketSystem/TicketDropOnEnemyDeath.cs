using TER.EnemyAI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TER.TicketSystem
{
    /// <summary>
    /// Flexible, event-driven component that can be attached to any enemy prefab to drop
    /// a Gift Ticket pickup upon defeat without modifying existing enemy AI logic.
    /// </summary>
    [DisallowMultipleComponent]
    public class TicketDropOnEnemyDeath : MonoBehaviour
    {
        [Header("Ticket Prefab")]
        [Tooltip("World ticket prefab carrying GiftTicketPickup.")]
        [SerializeField] private GameObject ticketPickupPrefab;

        [Header("Drop Rules")]
        [Range(0f, 1f)]
        [Tooltip("Probability (0..1) that defeating this enemy drops a Gift Ticket.")]
        [SerializeField] private float dropChance = 0.25f;

        [Tooltip("When enabled on multi-life bosses (e.g., ThatThingEnemy), only roll the drop on permanent defeat.")]
        [SerializeField] private bool requirePermanentDefeat = true;

        [Tooltip("Maximum number of tickets that can drop across the current scene/run (0 = unlimited).")]
        [Min(0)]
        [SerializeField] private int maxDropsPerScene = 1;

        [Header("Placement")]
        [SerializeField] private float groundClearance = 0.1f;
        [SerializeField] private float raycastStartHeight = 1.5f;
        [SerializeField] private float raycastMaxDistance = 5.0f;
        [SerializeField] private LayerMask groundLayerMask = ~0;

        private HealthComponent _healthComponent;
        private ThatThingEnemy _thatThingEnemy;
        private bool _hasDroppedFromThisEnemy;

        private static int _dropsInCurrentScene;
        private static int _trackedSceneHandle = -1;

        private void Awake()
        {
            _healthComponent = GetComponent<HealthComponent>();
            _thatThingEnemy = GetComponent<ThatThingEnemy>();
        }

        private void OnEnable()
        {
            SyncSceneDropCounter();

            if (_healthComponent != null)
            {
                _healthComponent.OnDie.AddListener(HandleEnemyDied);
            }
        }

        private void OnDisable()
        {
            if (_healthComponent != null)
            {
                _healthComponent.OnDie.RemoveListener(HandleEnemyDied);
            }
        }

        /// <summary>
        /// Resets the per-scene drop cap counter (useful for custom run resets or automated tests).
        /// </summary>
        public static void ResetSceneDropCounter()
        {
            _dropsInCurrentScene = 0;
        }

        private void HandleEnemyDied()
        {
            if (!CanDropTicketNow())
                return;

            if (!ShouldRollDropSuccess())
                return;

            SpawnTicketAtEnemyPosition();
        }

        private bool CanDropTicketNow()
        {
            if (_hasDroppedFromThisEnemy || ticketPickupPrefab == null)
                return false;

            if (!IsServerOrOffline())
                return false;

            if (requirePermanentDefeat && _thatThingEnemy != null && !_thatThingEnemy.IsPermanentlyDefeated)
                return false;

            SyncSceneDropCounter();
            if (maxDropsPerScene > 0 && _dropsInCurrentScene >= maxDropsPerScene)
                return false;

            return true;
        }

        private bool ShouldRollDropSuccess()
        {
            if (dropChance <= 0f)
                return false;

            if (dropChance >= 1f)
                return true;

            return Random.value <= dropChance;
        }

        private void SpawnTicketAtEnemyPosition()
        {
            _hasDroppedFromThisEnemy = true;
            _dropsInCurrentScene++;

            Vector3 spawnPosition = ResolveGroundedDropPosition(transform.position);
            GameObject spawnedTicket = Instantiate(ticketPickupPrefab, spawnPosition, ticketPickupPrefab.transform.rotation);

            NetworkObject networkObject = spawnedTicket.GetComponent<NetworkObject>();
            if (networkObject != null && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                networkObject.Spawn(true);
            }
        }

        private Vector3 ResolveGroundedDropPosition(Vector3 origin)
        {
            Vector3 rayOrigin = origin + Vector3.up * raycastStartHeight;
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, raycastMaxDistance, groundLayerMask, QueryTriggerInteraction.Ignore))
            {
                return hit.point + Vector3.up * groundClearance;
            }

            return origin + Vector3.up * groundClearance;
        }

        private static bool IsServerOrOffline()
        {
            return NetworkManager.Singleton == null ||
                   !NetworkManager.Singleton.IsListening ||
                   NetworkManager.Singleton.IsServer;
        }

        private static void SyncSceneDropCounter()
        {
            int activeHandle = SceneManager.GetActiveScene().handle;
            if (activeHandle != _trackedSceneHandle)
            {
                _trackedSceneHandle = activeHandle;
                _dropsInCurrentScene = 0;
            }
        }
    }
}
