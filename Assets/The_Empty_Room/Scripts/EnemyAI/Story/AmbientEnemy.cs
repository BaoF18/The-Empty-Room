using UnityEngine;
using UnityEngine.AI;

namespace TER.EnemyAI
{
    /// <summary>
    /// Đánh dấu quái do StoryEnemyDirector sinh ra.
    /// Xác chết gỡ khỏi trần ngay khi HealthComponent bật OnDie, dù object chưa bị Destroy.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)]
    public class AmbientEnemy : MonoBehaviour
    {
        StoryEnemyDirector director;
        NavMeshAgent agent;
        HealthComponent health;
        float spawnedAt;
        bool registered;
        bool held;
        bool releaseStop;

        public int TypeIndex { get; private set; }

        public bool IsDead => health != null && health.IsDead;

        public int CurrentFloor
        {
            get
            {
                float height = director != null ? director.FloorHeight : 5f;
                if (height < 0.01f)
                    height = 5f;
                return Mathf.RoundToInt(transform.position.y / height);
            }
        }

        public bool IsOnNavMesh
        {
            get
            {
                if (agent == null || !agent.isActiveAndEnabled)
                    return false;
                return agent.isOnNavMesh;
            }
        }

        void Awake()
        {
            Cache();
        }

        public void Initialize(StoryEnemyDirector owner, int typeIndex)
        {
            if (registered)
                return;

            director = owner;
            TypeIndex = typeIndex;
            spawnedAt = Time.time;
            Cache();

            if (health != null)
                health.OnDie.AddListener(HandleDied);

            if (director != null)
            {
                director.RegisterEnemy(this);
                registered = true;
            }
        }

        public bool IsPastNavGrace(float grace)
        {
            if (!isActiveAndEnabled || IsDead || IsOnNavMesh)
                return false;
            return Time.time - spawnedAt > grace;
        }

        public void SetHeld(bool value)
        {
            if (held == value)
                return;

            held = value;
            if (!held)
                releaseStop = true;
        }

        public void Release()
        {
            Unsubscribe();
            registered = false;
        }

        void LateUpdate()
        {
            if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
                return;

            if (held)
                agent.isStopped = true;
            else if (releaseStop)
            {
                agent.isStopped = false;
                releaseStop = false;
            }
        }

        void HandleDied()
        {
            Unsubscribe();
            if (registered && director != null)
                director.UnregisterEnemy(this);
            registered = false;
        }

        void OnDestroy()
        {
            Unsubscribe();
            if (registered && director != null)
                director.UnregisterEnemy(this);
            registered = false;
        }

        void Cache()
        {
            if (agent == null)
                agent = GetComponentInChildren<NavMeshAgent>();
            if (health == null)
                health = GetComponentInChildren<HealthComponent>();
        }

        void Unsubscribe()
        {
            if (health != null)
                health.OnDie.RemoveListener(HandleDied);
        }
    }
}
