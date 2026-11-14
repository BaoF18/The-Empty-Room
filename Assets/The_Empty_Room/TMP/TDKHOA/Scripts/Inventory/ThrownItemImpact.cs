using System.Collections;
using System.Collections.Generic;
using UnityEngine;

using ItemDefinition = TER.Items.ItemDefinition;

namespace TER.TDKHOA.Items
{
    /// <summary>
    /// Quỹ đạo ném và tiếng chạm sàn. Damage sẽ gắn vào chỗ va chạm này sau.
    /// </summary>
    [DisallowMultipleComponent]
    public class ThrownItemImpact : MonoBehaviour
    {
        const float GroundNormalY = 0.5f;

        ItemDefinition item;
        LayerMask groundMask;
        bool played;

        public void Launch(ItemDefinition definition, LayerMask ground, Vector3 velocity, Transform ignoreRoot, float ignoreSeconds)
        {
            item = definition;
            groundMask = ground;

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
            if (played || collision == null || !IsGround(collision))
                return;

            played = true;
            if (item == null || item.DropItemSound == null || AudioManager.Instance == null)
                return;

            Vector3 point = collision.contactCount > 0
                ? collision.GetContact(0).point
                : transform.position;
            AudioManager.Instance.PlaySFX_3D(item.DropItemSound, point, 1f, AudioType.SFX);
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
