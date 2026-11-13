using TER.Player.Networking;
using Unity.Netcode;
using UnityEngine;

namespace TER.Items
{
    /// <summary>
    /// Vật phẩm Dầu (GDD Mục 5.5 - Oil): Đổ vũng dầu lên sàn gây té ngã trong 5s.
    /// </summary>
    [CreateAssetMenu(fileName = "NewOilItem", menuName = "TER/Items/Oil Item")]
    public class OilItemDefinition : ItemDefinition
    {
        [Header("Oil Hazard Prefab (Cần có NetworkObject & OilHazardZone)")]
        public GameObject oilHazardPrefab;
        public float forwardOffset = 1.4f;

        public override bool Use(GameObject user)
        {
            if (user == null || oilHazardPrefab == null)
                return false;

            Vector3 rayOrigin = user.transform.position + user.transform.forward * forwardOffset + Vector3.up * 1.5f;
            Vector3 spawnPos = user.transform.position + user.transform.forward * forwardOffset;

            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore))
            {
                spawnPos = hit.point + Vector3.up * 0.03f;
            }

            Quaternion rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(user.transform.forward, Vector3.up).normalized);

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                PlayerNetworkSync netSync = user.GetComponent<PlayerNetworkSync>();
                if (netSync != null && netSync.IsSpawned)
                {
                    netSync.RequestSpawnOilServerRpc(oilHazardPrefab.name, spawnPos, rot);
                    return true;
                }
            }

            Instantiate(oilHazardPrefab, spawnPos, rot);
            return true;
        }
    }
}

