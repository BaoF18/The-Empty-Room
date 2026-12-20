using System;
using System.Collections.Generic;
using TER.Combat;
using TER.Player.Networking;
using TER.SaveSystem;
using TER.Services;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TER.Networking
{
    /// <summary>
    /// Server-authoritative coordinator for Host-only 4-slot Multiplayer Save/Load.
    /// Captures all connected players' inventories into Seat 0..3 and restores them on match start
    /// (allowing strangers to inherit unclaimed seats, and dropping overflow seat items near the Host spawn).
    /// </summary>
    public static class MultiplayerMatchSaveCoordinator
    {
        /// <summary>
        /// Returns true only on the Host during an active, non-ended Multiplayer match.
        /// Clients are never permitted to save Multiplayer rooms.
        /// </summary>
        public static bool CanHostSaveCurrentMatch()
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            {
                return false;
            }

            if (!NetworkManager.Singleton.IsHost || !NetworkManager.Singleton.IsServer)
            {
                return false;
            }

            string activeScene = SceneManager.GetActiveScene().name;
            if (string.IsNullOrWhiteSpace(activeScene) ||
                string.Equals(activeScene, "Multiplayer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(activeScene, "Multiplayer 1", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(activeScene, "CharSelect", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(activeScene, "Home 1", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (CombatFloorDirector.Instance != null && CombatFloorDirector.Instance.IsSpawned)
            {
                CombatPhase phase = CombatFloorDirector.Instance.phase.Value;
                if (phase == CombatPhase.GameOver || phase == CombatPhase.Victory)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Captures the current match state and all connected players' inventories on the Host and writes to slot 1..4.
        /// </summary>
        public static bool SaveCurrentMatchToSlot(int slotIndex, out string statusMessage)
        {
            statusMessage = string.Empty;
            if (!CanHostSaveCurrentMatch())
            {
                statusMessage = "Chỉ Chủ phòng (Host) mới có thể lưu trận đấu.";
                return false;
            }

            if (!Application.isEditor && !SaveAccountScope.HasAuthenticatedAccount())
            {
                statusMessage = "Vui lòng đăng nhập tài khoản hợp lệ trước khi lưu phòng Multiplayer.";
                return false;
            }

            string roomName = $"Phòng {slotIndex}";
            if (SessionManager.Instance != null &&
                SessionManager.Instance.TryGetCurrentRoom(out string liveRoomName, out _) &&
                !string.IsNullOrWhiteSpace(liveRoomName))
            {
                roomName = liveRoomName.Trim();
            }

            var data = new MultiplayerSaveData
            {
                SlotIndex = slotIndex,
                RoomName = roomName,
                SceneName = SceneManager.GetActiveScene().name,
                MapSeed = SessionManager.TargetSeed,
                FloorIndex = SessionManager.FloorIndex,
                Difficulty = (int)SessionManager.SelectedDifficulty,
                RoundCount = SessionManager.RoundCount,
                SingleFloorIndex = SessionManager.SelectedSingleFloorIndex,
                RunTotalKills = SessionManager.RunTotalKills,
                RunTotalTime = SessionManager.RunTotalTime,
                RunTeamCoins = CombatFloorDirector.Instance != null && CombatFloorDirector.Instance.IsSpawned
                    ? CombatFloorDirector.Instance.teamCoins.Value
                    : SessionManager.RunTeamCoins,
                Seats = new List<MultiplayerSeatSaveData>(4)
            };

            // Seat 0 is always the Host; Seats 1..3 are connected Clients in deterministic clientId order.
            ulong hostClientId = NetworkManager.ServerClientId;
            var clientIds = new List<ulong>(NetworkManager.Singleton.ConnectedClientsIds);
            clientIds.Sort();

            int nextSeatIndex = 0;

            if (NetworkManager.Singleton.ConnectedClients.TryGetValue(hostClientId, out NetworkClient hostClient) &&
                hostClient.PlayerObject != null)
            {
                PlayerNetworkSync hostSync = hostClient.PlayerObject.GetComponent<PlayerNetworkSync>();
                if (hostSync != null)
                {
                    data.Seats.Add(BuildSeatData(nextSeatIndex++, hostSync));
                }
            }

            for (int i = 0; i < clientIds.Count && nextSeatIndex < 4; i++)
            {
                ulong cid = clientIds[i];
                if (cid == hostClientId)
                {
                    continue;
                }

                if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(cid, out NetworkClient netClient) ||
                    netClient.PlayerObject == null)
                {
                    continue;
                }

                PlayerNetworkSync sync = netClient.PlayerObject.GetComponent<PlayerNetworkSync>();
                if (sync == null)
                {
                    continue;
                }

                data.Seats.Add(BuildSeatData(nextSeatIndex++, sync));
            }

            if (data.Seats.Count == 0)
            {
                statusMessage = "Không tìm thấy người chơi để lưu.";
                return false;
            }

            if (!MultiplayerLocalSaveSystem.SaveSlot(slotIndex, data, out string saveError))
            {
                statusMessage = saveError;
                return false;
            }

            statusMessage = $"Đã lưu phòng '{data.RoomName}' vào Slot {slotIndex} ({data.Seats.Count} người, {data.TotalItemCount} vật phẩm).";
            return true;
        }

        /// <summary>
        /// Restores a pending saved multiplayer room on the Server once map generation and player spawns are ready.
        /// Host receives Seat 0; joining clients (including strangers) receive Seats 1..3;
        /// any items from unclaimed seats are spawned as pickups around the Host spawn area.
        /// </summary>
        public static void TryRestorePendingSaveOnServer(Vector3 hostSpawnOrigin)
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer || !NetworkManager.Singleton.IsHost)
            {
                return;
            }

            if (!MultiplayerLocalSaveSystem.HasPendingLoad)
            {
                return;
            }

            MultiplayerSaveData save = MultiplayerLocalSaveSystem.PendingSaveData;
            MultiplayerLocalSaveSystem.ClearPendingLoad();

            if (save == null || save.Seats == null || save.Seats.Count == 0)
            {
                return;
            }

            ulong hostClientId = NetworkManager.ServerClientId;
            PlayerNetworkSync hostSync = null;
            var remotePlayers = new List<PlayerNetworkSync>(3);

            var connectedIds = new List<ulong>(NetworkManager.Singleton.ConnectedClientsIds);
            connectedIds.Sort();

            for (int i = 0; i < connectedIds.Count; i++)
            {
                ulong cid = connectedIds[i];
                if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(cid, out NetworkClient client) ||
                    client.PlayerObject == null)
                {
                    continue;
                }

                PlayerNetworkSync sync = client.PlayerObject.GetComponent<PlayerNetworkSync>();
                if (sync == null)
                {
                    continue;
                }

                if (cid == hostClientId)
                {
                    hostSync = sync;
                }
                else
                {
                    remotePlayers.Add(sync);
                }
            }

            var claimedSeats = new HashSet<int>();

            // 1. Host always receives Seat 0.
            MultiplayerSeatSaveData hostSeat = FindSeatByIndex(save.Seats, 0) ?? save.Seats[0];
            if (hostSync != null && hostSeat != null)
            {
                ApplySeatToPlayer(hostSync, hostSeat);
                claimedSeats.Add(hostSeat.SeatIndex);
            }

            // Build pool of remaining saved seats (Seats 1..3).
            var remainingSeats = new List<MultiplayerSeatSaveData>();
            for (int i = 0; i < save.Seats.Count; i++)
            {
                MultiplayerSeatSaveData seat = save.Seats[i];
                if (seat == null || claimedSeats.Contains(seat.SeatIndex))
                {
                    continue;
                }

                remainingSeats.Add(seat);
            }

            var assignedRemotes = new HashSet<PlayerNetworkSync>();

            // 2. First pass: prefer matching returning players by original display name (optional convenience, never locked).
            for (int i = 0; i < remotePlayers.Count; i++)
            {
                PlayerNetworkSync remote = remotePlayers[i];
                string liveName = remote.GetDisplayNameForSave();
                if (string.IsNullOrWhiteSpace(liveName))
                {
                    continue;
                }

                for (int s = 0; s < remainingSeats.Count; s++)
                {
                    MultiplayerSeatSaveData seat = remainingSeats[s];
                    if (claimedSeats.Contains(seat.SeatIndex))
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(seat.OriginalPlayerName) &&
                        string.Equals(seat.OriginalPlayerName.Trim(), liveName.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        ApplySeatToPlayer(remote, seat);
                        claimedSeats.Add(seat.SeatIndex);
                        assignedRemotes.Add(remote);
                        break;
                    }
                }
            }

            // 3. Second pass: assign any remaining unclaimed seats directly to remaining connected clients (including strangers).
            int seatCursor = 0;
            for (int i = 0; i < remotePlayers.Count; i++)
            {
                PlayerNetworkSync remote = remotePlayers[i];
                if (assignedRemotes.Contains(remote))
                {
                    continue;
                }

                while (seatCursor < remainingSeats.Count && claimedSeats.Contains(remainingSeats[seatCursor].SeatIndex))
                {
                    seatCursor++;
                }

                if (seatCursor >= remainingSeats.Count)
                {
                    // More players joined than were saved: extra players keep clean default inventories.
                    break;
                }

                MultiplayerSeatSaveData seat = remainingSeats[seatCursor++];
                ApplySeatToPlayer(remote, seat);
                claimedSeats.Add(seat.SeatIndex);
                assignedRemotes.Add(remote);
            }

            // 4. Overflow recovery: if fewer players loaded than were saved, drop all unclaimed seat items near the Host spawn.
            var overflowItems = new List<string>();
            for (int i = 0; i < save.Seats.Count; i++)
            {
                MultiplayerSeatSaveData seat = save.Seats[i];
                if (seat == null || claimedSeats.Contains(seat.SeatIndex) || seat.InventoryItemIds == null)
                {
                    continue;
                }

                for (int j = 0; j < seat.InventoryItemIds.Count; j++)
                {
                    if (!string.IsNullOrWhiteSpace(seat.InventoryItemIds[j]))
                    {
                        overflowItems.Add(seat.InventoryItemIds[j].Trim());
                    }
                }
            }

            if (overflowItems.Count > 0 && hostSync != null)
            {
                Vector3 center = hostSpawnOrigin;
                if (center == Vector3.zero)
                {
                    center = hostSync.transform.position;
                }

                float radius = 1.6f;
                for (int i = 0; i < overflowItems.Count; i++)
                {
                    float angle = (Mathf.PI * 2f * i) / Mathf.Max(1, overflowItems.Count);
                    Vector3 offset = new Vector3(Mathf.Cos(angle) * radius, 0.45f, Mathf.Sin(angle) * radius);
                    hostSync.TrySpawnSavedPickupOnServer(overflowItems[i], center + offset);
                }

                Debug.Log($"[MultiSave] Spawned {overflowItems.Count} overflow item(s) from absent seats around Host spawn.");
            }

            Debug.Log($"[MultiSave] Restored saved room '{save.RoomName}' (scene='{save.SceneName}', seatsClaimed={claimedSeats.Count}/{save.Seats.Count}, overflowDropped={overflowItems.Count}).");
        }

        private static MultiplayerSeatSaveData BuildSeatData(int seatIndex, PlayerNetworkSync sync)
        {
            return new MultiplayerSeatSaveData
            {
                SeatIndex = seatIndex,
                OriginalPlayerName = sync.GetDisplayNameForSave(),
                SelectedSlot = sync.GetSyncedSelectedSlot(),
                Health = sync.GetSyncedHealth(),
                FlashlightCharge = sync.GetSyncedFlashlightCharge(),
                InventoryItemIds = sync.GetSyncedInventoryItemIds()
            };
        }

        private static MultiplayerSeatSaveData FindSeatByIndex(List<MultiplayerSeatSaveData> seats, int seatIndex)
        {
            for (int i = 0; i < seats.Count; i++)
            {
                if (seats[i] != null && seats[i].SeatIndex == seatIndex)
                {
                    return seats[i];
                }
            }

            return null;
        }

        private static void ApplySeatToPlayer(PlayerNetworkSync target, MultiplayerSeatSaveData seat)
        {
            if (target == null || seat == null)
            {
                return;
            }

            string csv = seat.InventoryItemIds != null && seat.InventoryItemIds.Count > 0
                ? string.Join("|", seat.InventoryItemIds)
                : string.Empty;

            target.ApplySavedInventoryOwnerRpc(
                new FixedString512Bytes(csv),
                seat.SelectedSlot,
                seat.FlashlightCharge,
                seat.FlashlightCharge > 0f);

            if (seat.Health > 0f)
            {
                HealthComponent health = target.GetComponent<HealthComponent>();
                if (health != null)
                {
                    health.ApplyNetworkHealth(seat.Health);
                }
            }
        }
    }
}
