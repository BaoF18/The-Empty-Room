using System.Collections.Generic;
using UnityEngine;

namespace TER.EnemyAI
{
    /// <summary>
    /// A place an <see cref="AbductorEnemy"/> likes to walk through.
    /// Put this on an empty object in the scene. Spawned enemies find every active point themselves.
    /// The point is a location, not a person: do not parent it to a moving NPC.
    /// First is the opening destination of a circuit. Last closes it, then the enemy starts again from First.
    /// </summary>
    public class AbductorInterestPoint : MonoBehaviour
    {
        public enum Role
        {
            Normal,
            First,
            Last
        }

        private static readonly List<AbductorInterestPoint> all = new List<AbductorInterestPoint>();

        [SerializeField] private Role role = Role.Normal;

        public static IReadOnlyList<AbductorInterestPoint> All => all;

        public Vector3 Position => transform.position;

        public Role InterestRole => role;

        private void OnEnable()
        {
            if (!all.Contains(this))
                all.Add(this);
        }

        private void OnDisable()
        {
            all.Remove(this);
        }

        private void OnDrawGizmos()
        {
            switch (role)
            {
                case Role.First: Gizmos.color = new Color(0.2f, 0.9f, 0.3f, 0.9f); break;
                case Role.Last: Gizmos.color = new Color(1f, 0.45f, 0.1f, 0.9f); break;
                default: Gizmos.color = new Color(0.3f, 0.85f, 1f, 0.9f); break;
            }
            Gizmos.DrawWireSphere(transform.position, 0.4f);
        }
    }
}
