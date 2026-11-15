using System.Collections;
using System.Collections.Generic;
using UnityEngine;

using ItemDefinition = TER.Items.ItemDefinition;
using WeaponItemDefinition = TER.Items.WeaponItemDefinition;

namespace TER.TDKHOA.Items
{
    /// <summary>
    /// Quỹ đạo ném, tiếng chạm sàn, và cú trúng quái của Weapon Item.
    /// </summary>
    [DisallowMultipleComponent]
    public class ThrownItemImpact : MonoBehaviour
    {
        const float GroundNormalY = 0.5f;

        ItemDefinition item;
        LayerMask groundMask;
        ItemThrowController thrower;
        int throwId;
        bool reportHits;
        bool played;
        bool broken;
        readonly HashSet<HealthComponent> hitEnemies = new HashSet<HealthComponent>();

        public void Launch(
            ItemDefinition definition,
            LayerMask ground,
            Vector3 velocity,
            Transform ignoreRoot,
            float ignoreSeconds,
            ItemThrowController owner,
            int id,
            bool reportDamage)
        {
            item = definition;
            groundMask = ground;
            thrower = owner;
            throwId = id;
            reportHits = reportDamage;

            Rigidbody body = GetComponent<Rigidbody>();
            if (body == null)
                return;

            body.isKinematic = false;
            body.useGravity = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearVelocity = velocity;

            if (ignoreRoot != null && ignoreSeconds > 0f)
                StartCoroutine(IgnoreThrower(ignoreRoot, ignoreSeconds));
        }

        void OnCollisionEnter(Collision collision)
        {
            if (collision == null || broken)
                return;

            if (reportHits && TryHitEnemy(collision))
            {
                broken = true;
                return;
            }

            if (played || !IsGround(collision))
                return;

            played = true;
            if (item == null || item.DropItemSound == null || AudioManager.Instance == null)
                return;

            Vector3 point = collision.contactCount > 0
                ? collision.GetContact(0).point
                : transform.position;
            AudioManager.Instance.PlaySFX_3D(item.DropItemSound, point, 1f, AudioType.SFX);
        }

        bool TryHitEnemy(Collision collision)
        {
            WeaponItemDefinition weapon = item as WeaponItemDefinition;
            if (weapon == null || !ItemThrowController.WeaponHasEffect(weapon))
                return false;

            Collider other = collision.collider;
            if (other == null)
                return false;

            HealthComponent health = other.GetComponentInParent<HealthComponent>();
            if (health == null || health.IsDead || !hitEnemies.Add(health))
                return false;
            if (!ItemThrowController.IsEnemy(health))
                return false;

            Vector3 point = collision.contactCount > 0
                ? collision.GetContact(0).point
                : other.transform.position;
            return thrower != null && thrower.ReportEnemyHit(throwId, health, weapon, point);
        }

        bool IsGround(Collision collision)
        {
            Collider other = collision.collider;
            if (other == null)
                return false;

            int layerBit = 1 << other.gameObject.layer;
            if ((groundMask.value & layerBit) == 0)
                return false;

            int count = collision.contactCount;
            for (int i = 0; i < count; i++)
            {
                if (collision.GetContact(i).normal.y >= GroundNormalY)
                    return true;
            }

            return false;
        }

        IEnumerator IgnoreThrower(Transform thrower, float seconds)
        {
            Collider[] mine = GetComponentsInChildren<Collider>(true);
            Collider[] theirs = thrower.GetComponentsInChildren<Collider>(true);
            var pairs = new List<ColliderPair>(mine.Length);

            for (int i = 0; i < mine.Length; i++)
            {
                Collider itemCollider = mine[i];
                if (itemCollider == null || itemCollider.isTrigger)
                    continue;

                for (int j = 0; j < theirs.Length; j++)
                {
                    Collider playerCollider = theirs[j];
                    if (playerCollider == null || !playerCollider.enabled || playerCollider.isTrigger)
                        continue;

                    Physics.IgnoreCollision(itemCollider, playerCollider, true);
                    pairs.Add(new ColliderPair(itemCollider, playerCollider));
                }
            }

            yield return new WaitForSeconds(seconds);

            for (int i = 0; i < pairs.Count; i++)
            {
                ColliderPair pair = pairs[i];
                if (pair.A != null && pair.B != null)
                    Physics.IgnoreCollision(pair.A, pair.B, false);
            }
        }

        readonly struct ColliderPair
        {
            public readonly Collider A;
            public readonly Collider B;

            public ColliderPair(Collider a, Collider b)
            {
                A = a;
                B = b;
            }
        }
    }
}
