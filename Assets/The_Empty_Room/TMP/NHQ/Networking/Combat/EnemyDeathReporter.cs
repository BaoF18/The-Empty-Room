using System.Collections;
using TER.EnemyAI;
using TER.EnemyAI.Base;
using Unity.Netcode;
using UnityEngine;

namespace TER.Combat
{
    [DisallowMultipleComponent]
    public class EnemyDeathReporter : MonoBehaviour
    {
        HealthComponent health;
        bool reported;

        public bool HasAppliedDifficultyStats { get; private set; }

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

            ApplyGddDifficultyStats(enemy);
        }

        public static void ApplyGddDifficultyStats(GameObject enemy)
        {
            if (enemy == null)
                return;

            float mult = TER.Services.SessionManager.GetDifficultyStatMultiplier();
            float baseHp = 100f;

            var shadow = enemy.GetComponent<ShadowDiverEnemy>();
            var sensory = enemy.GetComponent<SensoryBorrowEnemy>();
            var staticDist = enemy.GetComponent<StaticDistanceEnemy>();

            if (shadow != null)
            {
                baseHp = 150f;
                shadow.SetGddSpeed(8f);
                ApplyDealerDamage(enemy, 12f * mult);
            }
            else if (sensory != null)
            {
                baseHp = 200f;
                sensory.SetGddSpeed(15f);
                sensory.attackDamage = 20f;
                sensory.difficultyMultiplier = mult;
                ApplyDealerDamage(enemy, 20f * mult);
            }
            else if (staticDist != null)
            {
                baseHp = 100f;
                staticDist.SetGddSpeed(12f);
                staticDist.attackDamage = 16;
                ApplyDealerDamage(enemy, 16f * mult);
            }
            else
            {
                string lowerName = enemy.name.ToLowerInvariant();
                if (lowerName.Contains("shadow")) baseHp = 150f;
                else if (lowerName.Contains("sensory")) baseHp = 200f;
                else if (lowerName.Contains("static")) baseHp = 100f;
            }

            HealthComponent hc = enemy.GetComponent<HealthComponent>();
            if (hc != null)
            {
                hc.ConfigureGddStats(baseHp, mult);
            }

            EnemyDeathReporter reporter = enemy.GetComponent<EnemyDeathReporter>();
            if (reporter != null)
            {
                reporter.HasAppliedDifficultyStats = true;
            }
        }

        static void ApplyDealerDamage(GameObject enemy, float damage)
        {
            if (damage <= 0f)
                return;

            DamageDealer[] dealers = enemy.GetComponentsInChildren<DamageDealer>(true);
            for (int i = 0; i < dealers.Length; i++)
            {
                if (dealers[i] == null || dealers[i].weaponData != null)
                    continue;

                // Preserve lethal cinematic dealers (e.g., ShadowDiver InstaKill_DamageDealer configured at 9999).
                if (dealers[i].damageAmount >= 9000f)
                    continue;

                dealers[i].damageAmount = damage;
            }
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
            ulong killerId = health != null ? health.LastAttackerClientId : ulong.MaxValue;
            CombatFloorDirector.Instance?.RegisterKill(killerId);

            EnemyBase baseEnemy = GetComponent<EnemyBase>();
            float despawnDelay = baseEnemy != null ? Mathf.Max(0f, baseEnemy.deathAnimationDespawnDelay) : 0f;

            if (despawnDelay > 0.01f && isActiveAndEnabled)
            {
                StartCoroutine(DespawnAfterDelay(despawnDelay));
                return;
            }

            DespawnOrDestroyNow();
        }

        private IEnumerator DespawnAfterDelay(float delay)
        {
            yield return new WaitForSeconds(delay);
            DespawnOrDestroyNow();
        }

        private void DespawnOrDestroyNow()
        {
            NetworkObject netObj = GetComponent<NetworkObject>();
            if (netObj != null && netObj.IsSpawned)
                netObj.Despawn(true);
            else
                Destroy(gameObject);
        }
    }
}
