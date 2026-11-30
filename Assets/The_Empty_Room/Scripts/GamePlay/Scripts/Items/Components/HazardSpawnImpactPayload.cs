using Unity.Netcode;
using UnityEngine;

namespace TER.Items.Network
{
    /// <summary>
    /// Plug-and-play hazard spawner payload for throwable utility items (Oil bottle, Molotov, Gas canister).
    /// Spawns a configured hazard prefab (e.g., OilHazardZone) on the Server upon impact and syncs via NGO.
    /// </summary>
    public class HazardSpawnImpactPayload : MonoBehaviour, IThrowablePayload
    {
        [Header("Hazard Spawn Settings")]
        [Tooltip("Prefab to spawn on impact (must have NetworkObject registered in DefaultNetworkPrefabs for Multiplayer).")]
        [SerializeField] private GameObject hazardPrefab;
        [SerializeField] private float minGroundNormalY = 0.45f;
        [SerializeField] private float surfaceOffset = 0.03f;
        [SerializeField] private bool destroyProjectileOnSpawn = true;

        [Header("Audio & Visuals")]
        [SerializeField] private GameObject shatterVfxPrefab;
        [SerializeField] private AudioClip shatterClip;
        [SerializeField] private float vfxDestroyDelay = 2f;

        private GameObject activeHazardPrefab;
        private bool hasSpawned;

        public void OnLaunched(GameObject projectile, GameObject thrower, ItemDefinition itemDef)
        {
            hasSpawned = false;
            activeHazardPrefab = hazardPrefab;

            if (activeHazardPrefab == null && itemDef is OilItemDefinition oilDef)
            {
                activeHazardPrefab = oilDef.oilHazardPrefab;
            }
        }

        public bool OnImpactServer(
            GameObject projectile,
            Collision collision,
            GameObject thrower,
            Vector3 impactPoint,
            Vector3 impactNormal,
            out bool shouldBroadcastEffects)
        {
            shouldBroadcastEffects = false;
            if (hasSpawned || activeHazardPrefab == null) return false;

            if (impactNormal.y < minGroundNormalY)
                return false;

            hasSpawned = true;
            Vector3 spawnPos = impactPoint + Vector3.up * surfaceOffset;
            Quaternion spawnRot = Quaternion.FromToRotation(Vector3.up, impactNormal);

            GameObject hazard = Instantiate(activeHazardPrefab, spawnPos, spawnRot);
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && NetworkManager.Singleton.IsServer)
            {
                NetworkObject netObj = hazard.GetComponent<NetworkObject>();
                if (netObj != null)
                {
                    netObj.Spawn(true);
                }
            }

            shouldBroadcastEffects = true;
            return destroyProjectileOnSpawn;
        }

        public void OnImpactClient(Vector3 impactPoint, Vector3 impactNormal)
        {
            if (shatterVfxPrefab != null)
            {
                GameObject vfx = Instantiate(shatterVfxPrefab, impactPoint, Quaternion.identity);
                Destroy(vfx, vfxDestroyDelay);
            }

            if (shatterClip != null)
            {
                if (AudioManager.Instance != null)
                    AudioManager.Instance.PlaySFX_3D(shatterClip, impactPoint, 1f, AudioType.SFX);
                else
                    TER.EnemyAI.Base.EnemyBase.PlayClipAtPoint3D(shatterClip, impactPoint, 1f, minDistance: 3f, maxDistance: 22f);
            }
        }
    }
}

