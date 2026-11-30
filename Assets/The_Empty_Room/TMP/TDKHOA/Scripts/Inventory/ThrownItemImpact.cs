using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using TER.EnemyAI.Base;
using TER.Items.Network;

using ItemDefinition = TER.Items.ItemDefinition;
using WeaponItemDefinition = TER.Items.WeaponItemDefinition;

namespace TER.TDKHOA.Items
{
    /// <summary>
    /// Handles thrown item trajectory, ground bounce audio, modular IThrowablePayload impacts,
    /// and server-authoritative enemy damage without client-side double-damage.
    /// </summary>
    [DisallowMultipleComponent]
    public class ThrownItemImpact : MonoBehaviour
    {
        const float GroundNormalY = 0.5f;
        const float MinThrowImpactSpeed = 1.6f;
        const float PostGroundDisarmSpeed = 2.5f;
        const float PostGroundGraceSeconds = 0.25f;
        const float LaunchGraceSeconds = 0.15f;
        const float RestingSpeedThreshold = 0.9f;
        const float RestingDurationToDisarm = 0.25f;

        ItemDefinition item;
        LayerMask groundMask;
        ItemThrowController thrower;
        GameObject throwerGameObject;
        NetworkItemSync itemSync;
        NetworkObject cachedNetObj;
        Rigidbody cachedBody;
        IThrowablePayload[] payloads;
        int throwId;
        bool reportHits;
        bool serverAuthoritativeMode;
        bool played;
        bool broken;
        bool landedOnGround;
        float launchTime;
        float groundLandTime = -1f;
        float lastKnownSpeed;
        float lowSpeedTimer;
        readonly HashSet<HealthComponent> hitEnemies = new HashSet<HealthComponent>();

        /// <summary>
        /// Legacy & Singleplayer launch path. Preserves full compatibility with offline play
        /// and non-networked prefabs while still supporting attached IThrowablePayload components.
        /// </summary>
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
            throwerGameObject = owner != null ? owner.gameObject : (ignoreRoot != null ? ignoreRoot.gameObject : null);
            throwId = id;
            reportHits = reportDamage;
            serverAuthoritativeMode = false;
            played = false;
            broken = false;
            hitEnemies.Clear();

            CacheNetworkAndPayloads();
            NotifyPayloadsLaunched();
            ApplyLaunchPhysics(velocity, ignoreRoot, ignoreSeconds);
        }

        /// <summary>
        /// Server-authoritative multiplayer launch path.
        /// Physics and collision evaluation execute strictly on the Server; VFX/SFX replicate via ClientRpc.
        /// </summary>
        public void LaunchServerAuthoritative(
            ItemDefinition definition,
            LayerMask ground,
            Vector3 velocity,
            GameObject ownerObject,
            float ignoreSeconds,
            NetworkItemSync sync)
        {
            item = definition;
            groundMask = ground;
            thrower = ownerObject != null ? ownerObject.GetComponent<ItemThrowController>() : null;
            throwerGameObject = ownerObject;
            itemSync = sync;
            throwId = 0;
            reportHits = true;
            serverAuthoritativeMode = true;
            played = false;
            broken = false;
            hitEnemies.Clear();

            CacheNetworkAndPayloads();
            NotifyPayloadsLaunched();
            ApplyLaunchPhysics(velocity, ownerObject != null ? ownerObject.transform : null, ignoreSeconds);
        }

        private void CacheNetworkAndPayloads()
        {
            if (cachedNetObj == null)
                cachedNetObj = GetComponentInParent<NetworkObject>();
            if (itemSync == null)
                itemSync = GetComponentInParent<NetworkItemSync>();
            payloads = GetComponentsInChildren<IThrowablePayload>(true);
        }

        private void NotifyPayloadsLaunched()
        {
            if (payloads == null || payloads.Length == 0) return;

            GameObject rootObj = cachedNetObj != null ? cachedNetObj.gameObject : gameObject;
            for (int i = 0; i < payloads.Length; i++)
            {
                payloads[i].OnLaunched(rootObj, throwerGameObject, item);
            }
        }

        private void ApplyLaunchPhysics(Vector3 velocity, Transform ignoreRoot, float ignoreSeconds)
        {
            Rigidbody body = GetComponent<Rigidbody>();
            if (body == null)
                body = GetComponentInChildren<Rigidbody>(true);
            cachedBody = body;
            launchTime = Time.time;
            landedOnGround = false;
            groundLandTime = -1f;
            lowSpeedTimer = 0f;
            lastKnownSpeed = velocity.magnitude;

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

        private void FixedUpdate()
        {
            if (!reportHits || broken)
                return;

            if (cachedNetObj != null && cachedNetObj.IsSpawned && !IsNetworkServer)
                return;

            if (cachedBody == null)
            {
                DisarmThrownImpact();
                return;
            }

            lastKnownSpeed = cachedBody.linearVelocity.magnitude;

            // Once the item has touched the floor, permanently disarm after a short bounce window or once slowed down.
            if (landedOnGround)
            {
                if ((Time.time - groundLandTime) >= PostGroundGraceSeconds || lastKnownSpeed < PostGroundDisarmSpeed)
                {
                    DisarmThrownImpact();
                }
                return;
            }

            // Also disarm items that come to rest on props/tables/shelves outside groundMask.
            if ((Time.time - launchTime) >= LaunchGraceSeconds)
            {
                if (cachedBody.IsSleeping() || lastKnownSpeed < RestingSpeedThreshold)
                {
                    lowSpeedTimer += Time.fixedDeltaTime;
                    if (cachedBody.IsSleeping() || lowSpeedTimer >= RestingDurationToDisarm)
                    {
                        DisarmThrownImpact();
                    }
                }
                else
                {
                    lowSpeedTimer = 0f;
                }
            }
        }

        private bool CanDealImpactDamage()
        {
            if (!reportHits || broken)
                return false;

            if (cachedBody != null && cachedBody.IsSleeping())
                return false;

            // Evaluate pre-collision speed so an enemy running into a motionless floor item cannot trigger damage.
            if (landedOnGround)
            {
                if ((Time.time - groundLandTime) > PostGroundGraceSeconds)
                    return false;
                return lastKnownSpeed >= PostGroundDisarmSpeed;
            }

            return lastKnownSpeed >= MinThrowImpactSpeed;
        }

        private void DisarmThrownImpact()
        {
            reportHits = false;

            if (serverAuthoritativeMode && itemSync != null && !HasActiveFuse())
            {
                itemSync.SetLifecycleOnServer(NetworkItemLifecycle.FloorPickup);
            }
        }

        private bool IsNetworkServer =>
            (cachedNetObj != null && cachedNetObj.NetworkManager != null && cachedNetObj.NetworkManager.IsServer)
            || (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer);

        void OnCollisionEnter(Collision collision)
        {
            if (collision == null || broken)
                return;

            // Server-authority guard: prevent clients from calculating collisions or applying duplicate damage.
            if (cachedNetObj != null && cachedNetObj.IsSpawned && !IsNetworkServer)
                return;

            // If this prefab uses legacy ThrowableBomb and it is armed, let ThrowableBomb manage its own collision/fuse.
            var legacyBomb = GetComponentInParent<TER.Items.ThrowableBomb>();
            if (legacyBomb != null && legacyBomb.IsArmed)
                return;

            Vector3 impactPoint = collision.contactCount > 0
                ? collision.GetContact(0).point
                : transform.position;
            Vector3 impactNormal = collision.contactCount > 0
                ? collision.GetContact(0).normal
                : Vector3.up;

            bool canDealDamage = CanDealImpactDamage();

            // 1. Evaluate modular IThrowablePayload components first (Explosion, DirectDamage, HazardSpawn, etc.)
            if (canDealDamage && payloads != null && payloads.Length > 0)
            {
                GameObject rootObj = cachedNetObj != null ? cachedNetObj.gameObject : gameObject;
                bool anyBroadcast = false;
                bool anyDespawn = false;

                for (int i = 0; i < payloads.Length; i++)
                {
                    bool wantsDespawn = payloads[i].OnImpactServer(
                        rootObj,
                        collision,
                        throwerGameObject,
                        impactPoint,
                        impactNormal,
                        out bool wantsBroadcast);

                    if (wantsBroadcast) anyBroadcast = true;
                    if (wantsDespawn) anyDespawn = true;
                }

                if (anyBroadcast)
                {
                    if (itemSync != null)
                    {
                        itemSync.BroadcastImpactEffects(impactPoint, impactNormal, false);
                    }
                    else
                    {
                        for (int i = 0; i < payloads.Length; i++)
                        {
                            payloads[i].OnImpactClient(impactPoint, impactNormal);
                        }
                    }
                }

                if (anyDespawn)
                {
                    broken = true;
                    if (itemSync != null)
                        itemSync.DespawnOrDestroy();
                    else if (cachedNetObj != null && cachedNetObj.IsSpawned && IsNetworkServer)
                        cachedNetObj.Despawn(true);
                    else
                        Destroy(rootObj);
                    return;
                }
            }

            // 2. Fallback: standard WeaponItemDefinition enemy impact
            if (canDealDamage)
            {
                if (serverAuthoritativeMode)
                {
                    if (TryApplyServerAuthoritativeWeaponHit(collision, impactPoint))
                    {
                        broken = true;
                        return;
                    }
                }
                else if (TryHitEnemy(collision))
                {
                    broken = true;
                    return;
                }
            }

            // 3. Ground landing handling & drop sound
            if (!IsGround(collision))
                return;

            if (!landedOnGround)
            {
                landedOnGround = true;
                groundLandTime = Time.time;
            }

            if (lastKnownSpeed < PostGroundDisarmSpeed)
            {
                DisarmThrownImpact();
            }

            if (played)
                return;

            played = true;

            if (serverAuthoritativeMode && itemSync != null)
            {
                // Re-enable floor pickup once a non-fusing thrown item settles on the ground.
                if (!HasActiveFuse())
                {
                    itemSync.SetLifecycleOnServer(NetworkItemLifecycle.FloorPickup);
                }
                itemSync.BroadcastDropSound(item != null ? item.Id : string.Empty, impactPoint);
                return;
            }

            if (item == null || item.DropItemSound == null || AudioManager.Instance == null)
                return;

            AudioManager.Instance.PlaySFX_3D(item.DropItemSound, impactPoint, 1f, AudioType.SFX);
        }

        private bool HasActiveFuse()
        {
            if (payloads == null) return false;
            for (int i = 0; i < payloads.Length; i++)
            {
                if (payloads[i] is ExplosionImpactPayload exp && exp.IsFuseActive)
                    return true;
            }
            return false;
        }

        private bool TryApplyServerAuthoritativeWeaponHit(Collision collision, Vector3 impactPoint)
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

            GameObject source = throwerGameObject != null ? throwerGameObject : gameObject;

            if (weapon.damageAmount > 0f)
            {
                health.TakeDamage(weapon.damageAmount, source);
            }

            if (weapon.stunDuration > 0f)
            {
                EnemyBase enemy = health.GetComponentInParent<EnemyBase>();
                enemy?.ApplyStun(weapon.stunDuration);
            }

            if (itemSync != null)
            {
                itemSync.BroadcastWeaponImpactSound(weapon.Id, impactPoint);
                itemSync.DespawnOrDestroy();
            }
            else if (cachedNetObj != null && cachedNetObj.IsSpawned && IsNetworkServer)
            {
                cachedNetObj.Despawn(true);
            }
            else
            {
                Destroy(gameObject);
            }

            return true;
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

        IEnumerator IgnoreThrower(Transform throwerTransform, float seconds)
        {
            Collider[] mine = GetComponentsInChildren<Collider>(true);
            Collider[] theirs = throwerTransform.GetComponentsInChildren<Collider>(true);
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
