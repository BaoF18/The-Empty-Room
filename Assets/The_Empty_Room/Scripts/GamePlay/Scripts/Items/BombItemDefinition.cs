using TER.Player.Networking;
using Unity.Netcode;
using UnityEngine;

namespace TER.Items
{
    /// <summary>
    /// Item Bom ném (GDD Mục 5.5):
    /// - Normal Bomb: Sát thương 60, Tầm 5m
    /// - Large Bomb: Sát thương 95, Tầm 8m
    /// - Super Bomb: Sát thương 125, Tầm 10m
    /// </summary>
    [CreateAssetMenu(fileName = "NewBombItem", menuName = "TER/Items/Bomb Item")]
    public class BombItemDefinition : ItemDefinition
    {
        [Header("Bomb Configuration (GDD 5.5)")]
        [Tooltip("Prefab có gắn NetworkObject & ThrowableBomb (đã đăng ký vào NetworkPrefabsList)")]
        public GameObject bombPrefab;
        public float explosionDamage = 60f;
        public float explosionRadius = 5f;

        public override bool Use(GameObject user)
        {
            if (user == null || bombPrefab == null)
                return false;

            Camera cam = user.GetComponentInChildren<Camera>();
            Vector3 origin = cam != null
                ? cam.transform.position + cam.transform.forward * 0.8f
                : user.transform.position + Vector3.up * 1.4f + user.transform.forward * 0.8f;
            Vector3 forward = cam != null ? cam.transform.forward : user.transform.forward;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                PlayerNetworkSync netSync = user.GetComponent<PlayerNetworkSync>();
                if (netSync != null && netSync.IsSpawned)
                {
                    netSync.RequestThrowBombServerRpc(bombPrefab.name, origin, forward, explosionDamage, explosionRadius);
                    return true;
                }
            }

            // Chế độ Single-player (Offline)
            GameObject obj = Instantiate(bombPrefab, origin, Quaternion.identity);
            ThrowableBomb bomb = obj.GetComponent<ThrowableBomb>();
            if (bomb != null)
            {
                bomb.SetThrower(user);
                bomb.ConfigureStats(explosionDamage, explosionRadius);
                bomb.Throw(forward);
            }

            return true;
        }
    }
}

