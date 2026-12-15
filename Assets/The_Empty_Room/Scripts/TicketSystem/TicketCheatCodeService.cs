using System;
using TER.Cheats;
using Unity.Netcode;
using UnityEngine;

namespace TER.TicketSystem
{
    /// <summary>
    /// Automatically registers the Gift Ticket demo cheat code with the project's central
    /// <see cref="CheatCodes"/> system so typing the configured code spawns a grounded ticket
    /// directly in front of the player without modifying any scene hierarchy.
    /// </summary>
    public static class TicketCheatCodeService
    {
        private const float DefaultForwardSpawnDistance = 1.5f;
        private const float WallClearanceOffset = 0.25f;
        private const float PlayerEyeHeight = 1.4f;
        private const float GroundRaycastMaxDistance = 5.0f;
        private const float GroundClearance = 0.1f;

        private static IDisposable _activeRegistration;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            DisposeCurrentRegistration();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterConfiguredTicketCheat()
        {
            DisposeCurrentRegistration();

            TicketSystemSettings settings = TicketSystemSettings.LoadDefault();
            if (settings == null || !settings.EnableTicketCheatCode)
                return;

            string configuredCode = settings.CheatSpawnTicketCode;
            if (string.IsNullOrWhiteSpace(configuredCode))
                return;

            _activeRegistration = CheatCodes.Register(configuredCode, HandleTicketCheatMatched);
        }

        private static void HandleTicketCheatMatched()
        {
            TicketSystemSettings settings = TicketSystemSettings.LoadDefault();
            if (settings == null || !settings.EnableTicketCheatCode)
                return;

            if (!IsServerOrOffline())
                return;

            GameObject ticketPrefab = settings.CheatTicketPrefab;
            if (ticketPrefab == null)
            {
                Debug.LogWarning("[TicketCheatCode] CheatTicketPrefab is not assigned in TicketSystemSettings.");
                return;
            }

            Transform playerTransform = ResolveActivePlayerTransform();
            if (playerTransform == null)
            {
                Debug.Log("[TicketCheatCode] No active Player found in this scene; skipping ticket spawn.");
                return;
            }

            Vector3 spawnPosition = CalculateGroundedPositionInFrontOfPlayer(playerTransform);
            SpawnWorldTicket(ticketPrefab, spawnPosition);
        }

        private static Transform ResolveActivePlayerTransform()
        {
            GameObject taggedPlayer = GameObject.FindGameObjectWithTag("Player");
            if (taggedPlayer != null)
                return taggedPlayer.transform;

            return Camera.main != null ? Camera.main.transform : null;
        }

        private static Vector3 CalculateGroundedPositionInFrontOfPlayer(Transform playerTransform)
        {
            Vector3 horizontalForward = playerTransform.forward;
            horizontalForward.y = 0f;
            if (horizontalForward.sqrMagnitude < 0.001f)
            {
                horizontalForward = Vector3.forward;
            }
            horizontalForward.Normalize();

            Vector3 chestOrigin = playerTransform.position + Vector3.up * PlayerEyeHeight;
            float safeForwardDistance = DefaultForwardSpawnDistance;

            // Clamp forward distance if the player is facing a wall so the ticket never spawns behind geometry.
            if (Physics.Raycast(
                    chestOrigin,
                    horizontalForward,
                    out RaycastHit wallHit,
                    DefaultForwardSpawnDistance,
                    Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
            {
                if (!wallHit.transform.IsChildOf(playerTransform) && wallHit.transform != playerTransform)
                {
                    safeForwardDistance = Mathf.Max(0.4f, wallHit.distance - WallClearanceOffset);
                }
            }

            Vector3 dropRayOrigin = chestOrigin + horizontalForward * safeForwardDistance;
            if (Physics.Raycast(
                    dropRayOrigin,
                    Vector3.down,
                    out RaycastHit groundHit,
                    GroundRaycastMaxDistance,
                    Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
            {
                return groundHit.point + Vector3.up * GroundClearance;
            }

            return playerTransform.position + horizontalForward * safeForwardDistance + Vector3.up * GroundClearance;
        }

        private static void SpawnWorldTicket(GameObject ticketPrefab, Vector3 spawnPosition)
        {
            GameObject spawnedTicket = UnityEngine.Object.Instantiate(
                ticketPrefab,
                spawnPosition,
                ticketPrefab.transform.rotation);

            NetworkObject networkObject = spawnedTicket.GetComponent<NetworkObject>();
            if (networkObject != null && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                networkObject.Spawn(true);
            }

            Debug.Log($"[TicketCheatCode] Spawned Gift Ticket at {spawnPosition} via cheat code.");
        }

        private static bool IsServerOrOffline()
        {
            return NetworkManager.Singleton == null ||
                   !NetworkManager.Singleton.IsListening ||
                   NetworkManager.Singleton.IsServer;
        }

        private static void DisposeCurrentRegistration()
        {
            _activeRegistration?.Dispose();
            _activeRegistration = null;
        }
    }
}
