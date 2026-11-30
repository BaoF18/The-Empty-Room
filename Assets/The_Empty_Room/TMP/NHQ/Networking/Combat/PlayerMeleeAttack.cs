using TER.Player.Core;
using TER.Player.Input;
using Unity.Netcode;
using UnityEngine;

namespace TER.Combat
{
    [DisallowMultipleComponent]
    public class PlayerMeleeAttack : NetworkBehaviour
    {
        [SerializeField] private float range = 2.2f;
        [SerializeField] private float damage = 100f;
        [SerializeField] private float radius = 0.6f;
        [SerializeField] private float attackCooldown = 0.25f;

        static readonly RaycastHit[] HitBuffer = new RaycastHit[16];

        PlayerInputReader inputReader;
        float nextLocalAttackTime;
        float nextServerAttackTime;

        void Start()
        {
            if (IsNetworkSession())
                return;

            BindInput();
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if (IsNetworkSession())
                return;

            UnbindInput();
        }

        public override void OnNetworkSpawn()
        {
            if (!IsOwner)
            {
                enabled = false;
                return;
            }

            BindInput();
        }

        public override void OnNetworkDespawn()
        {
            UnbindInput();
        }

        void HandleAttack()
        {
            if (!isActiveAndEnabled)
                return;

            if (IsNetworkSession())
            {
                if (!IsSpawned || !IsOwner)
                    return;
            }

            if (PlayerInteractionLock.IsBusy)
                return;

            var survival = GetComponent<TER.Player.Survival.PlayerSurvivalState>();
            if (survival != null && !survival.IsAlive)
                return;

            if (Time.unscaledTime < nextLocalAttackTime)
                return;
            nextLocalAttackTime = Time.unscaledTime + attackCooldown;

            Camera view = GetComponentInChildren<Camera>();
            Vector3 origin = view != null
                ? view.transform.position
                : transform.position + Vector3.up * 1.4f;
            Vector3 direction = view != null
                ? view.transform.forward
                : transform.forward;

            if (IsNetworkSession())
                AttackServerRpc(origin, direction);
            else
                DamageAlongRay(origin, direction, transform, gameObject, false);
        }

        void BindInput()
        {
            if (inputReader == null)
                inputReader = GetComponent<PlayerInputReader>();
            if (inputReader == null)
                return;

            inputReader.OnAttackPressed -= HandleAttack;
            inputReader.OnAttackPressed += HandleAttack;
        }

        void UnbindInput()
        {
            if (inputReader == null)
                return;

            inputReader.OnAttackPressed -= HandleAttack;
        }

        bool IsNetworkSession()
        {
            return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        }

        [ServerRpc]
        void AttackServerRpc(Vector3 origin, Vector3 direction, ServerRpcParams rpcParams = default)
        {
            if (Time.unscaledTime < nextServerAttackTime)
                return;
            nextServerAttackTime = Time.unscaledTime + attackCooldown * 0.8f;

            if (!NetworkManager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId, out var client))
                return;

            NetworkObject player = client.PlayerObject;
            if (player == null)
                return;

            var survival = player.GetComponent<TER.Player.Survival.PlayerSurvivalState>();
            if (survival != null && !survival.IsAlive)
                return;

            Vector3 playerPosition = player.transform.position;
            if ((origin - playerPosition).sqrMagnitude > 9f)
                origin = playerPosition + Vector3.up * 1.4f;

            if (direction.sqrMagnitude < 0.0001f)
                direction = player.transform.forward;
            else
                direction.Normalize();

            DamageAlongRay(origin, direction, player.transform, player.gameObject, true);
        }

        void DamageAlongRay(Vector3 origin, Vector3 direction, Transform attacker, GameObject damageSource, bool enemiesOnly)
        {
            if (direction.sqrMagnitude < 0.0001f)
                direction = attacker.forward;
            else
                direction.Normalize();

            int hitCount = Physics.SphereCastNonAlloc(
                origin,
                radius,
                direction,
                HitBuffer,
                range,
                ~0,
                QueryTriggerInteraction.Ignore);

            float nearest = float.MaxValue;
            Collider nearestCollider = null;

            for (int i = 0; i < hitCount; i++)
            {
                Collider collider = HitBuffer[i].collider;
                if (collider == null)
                    continue;

                if (collider.transform == attacker || collider.transform.IsChildOf(attacker))
                    continue;

                if (HitBuffer[i].distance < nearest)
                {
                    nearest = HitBuffer[i].distance;
                    nearestCollider = collider;
                }
            }

            if (nearestCollider == null)
                return;

            HealthComponent health = nearestCollider.GetComponentInParent<HealthComponent>();
            if (health == null || health.IsDead)
                return;

            if (enemiesOnly && health.GetComponent<EnemyDeathReporter>() == null)
                return;

            health.TakeDamage(damage, damageSource);
        }
    }
}
