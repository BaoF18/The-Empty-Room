using System.Collections.Generic;
using TER.EnemyAI.Base;
using TER.Player.Core;
using Unity.Netcode;
using UnityEngine;

namespace TER.Items
{
    /// <summary>
    /// Vùng dầu loang trên sàn (GDD Mục 5.5 - Oil):
    /// Gây té ngã / choáng (5 giây) cho quái vật (hoặc người chơi nếu bật affectPlayers) khi bước vào.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class OilHazardZone : NetworkBehaviour
    {
        [Header("Oil Hazard Settings (GDD 5.5)")]
        [SerializeField] private float slipDuration = 5.0f;
        [SerializeField] private float zoneLifetime = 20.0f;
        [SerializeField] private float perTargetCooldown = 7.0f;
        [SerializeField] private bool affectEnemies = true;
        [SerializeField] private bool affectPlayers = false;
        [SerializeField] private AudioClip slipSound;

        private readonly Dictionary<int, float> nextTriggerTime = new Dictionary<int, float>();
        private float despawnTimer;

        private void Awake()
        {
            Collider col = GetComponent<Collider>();
            if (col != null)
                col.isTrigger = true;
        }

        private void OnEnable()
        {
            despawnTimer = zoneLifetime;
        }

        private void Update()
        {
            if (IsSpawned && !IsServer)
                return;

            despawnTimer -= Time.deltaTime;
            if (despawnTimer <= 0f)
            {
                if (IsSpawned && IsServer)
                {
                    NetworkObject netObj = GetComponent<NetworkObject>();
                    if (netObj != null && netObj.IsSpawned)
                        netObj.Despawn(true);
                    else
                        Destroy(gameObject);
                }
                else
                {
                    Destroy(gameObject);
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (IsSpawned && !IsServer)
                return;

            if (affectEnemies)
            {
                EnemyBase enemy = other.GetComponentInParent<EnemyBase>();
                if (enemy != null)
                {
                    int id = enemy.GetInstanceID();
                    if (CanAffect(id))
                    {
                        nextTriggerTime[id] = Time.time + perTargetCooldown;
                        enemy.ApplyStun(slipDuration);
                        PlaySlipFeedback(enemy.transform.position);
                    }
                    return;
                }
            }

            if (affectPlayers)
            {
                PlayerMovementController player = other.GetComponentInParent<PlayerMovementController>();
                if (player != null)
                {
                    int id = player.GetInstanceID();
                    if (CanAffect(id))
                    {
                        nextTriggerTime[id] = Time.time + perTargetCooldown;
                        player.ApplyStun(slipDuration);
                        PlaySlipFeedback(player.transform.position);
                    }
                }
            }
        }

        private bool CanAffect(int instanceId)
        {
            return !nextTriggerTime.TryGetValue(instanceId, out float readyAt) || Time.time >= readyAt;
        }

        private void PlaySlipFeedback(Vector3 pos)
        {
            if (IsSpawned && IsServer)
                PlaySlipClientRpc(pos);
            else if (slipSound != null)
                EnemyBase.PlayClipAtPoint3D(slipSound, pos, 1f, minDistance: 3f, maxDistance: 22f);
        }

        [ClientRpc]
        private void PlaySlipClientRpc(Vector3 pos)
        {
            if (slipSound != null)
                EnemyBase.PlayClipAtPoint3D(slipSound, pos, 1f, minDistance: 3f, maxDistance: 22f);
        }
    }
}

