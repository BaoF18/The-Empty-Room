using Unity.Netcode;
using UnityEngine;

namespace TER.Combat
{
    [DisallowMultipleComponent]
    public class EnemyDeathReporter : MonoBehaviour
    {
        HealthComponent health;
        bool reported;

        void Awake()
        {
            health = GetComponent<HealthComponent>();
            if (health == null)
                health = gameObject.AddComponent<HealthComponent>();
        }

        void OnEnable()
        {
            if (health != null)
                health.OnDie.AddListener(Report);
        }

        void OnDisable()
        {
            if (health != null)
                health.OnDie.RemoveListener(Report);
        }

        public static void Ensure(GameObject enemy)
        {
            if (enemy == null)
                return;

            if (enemy.GetComponent<HealthComponent>() == null)
                enemy.AddComponent<HealthComponent>();

            if (enemy.GetComponent<EnemyDeathReporter>() == null)
                enemy.AddComponent<EnemyDeathReporter>();
        }

        void Report()
        {
            if (reported)
                return;

            if (NetworkManager.Singleton != null &&
                NetworkManager.Singleton.IsListening &&
                !NetworkManager.Singleton.IsServer)
            {
                return;
            }

            reported = true;
            CombatFloorDirector.Instance?.RegisterKill();

            NetworkObject netObj = GetComponent<NetworkObject>();
            if (netObj != null && netObj.IsSpawned)
                netObj.Despawn(true);
            else
                Destroy(gameObject);
        }
    }
}
