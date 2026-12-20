using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace TER.SaveSystem
{
    [Serializable]
    public class MultiplayerSeatSaveData
    {
        public int SeatIndex;
        public string OriginalPlayerName;
        public int SelectedSlot = -1;
        public float Health;
        public float FlashlightCharge;
        public List<string> InventoryItemIds = new List<string>();
    }

    [Serializable]
    public class MultiplayerSaveData
    {
        public const int CurrentVersion = 2;

        public int SaveVersion = CurrentVersion;
        public string ownerUserId;
        public int SlotIndex;
        public string RoomName;
        public string SceneName;
        public int MapSeed;
        public int FloorIndex;
        public int Difficulty;
        public int RoundCount = 3;
        public int SingleFloorIndex;
        public int RunTotalKills;
        public float RunTotalTime;
        public int RunTeamCoins;
        public string SavedAtUtc;
        public int PlayerCount;
        public int TotalItemCount;
        public List<MultiplayerSeatSaveData> Seats = new List<MultiplayerSeatSaveData>();
        public string PayloadChecksum;
    }

    public readonly struct MultiplayerSaveSlotSummary
    {
        public int SlotIndex { get; }
        public bool Exists { get; }
        public MultiplayerSaveData Data { get; }

        public MultiplayerSaveSlotSummary(int slotIndex, bool exists, MultiplayerSaveData data)
        {
            SlotIndex = slotIndex;
            Exists = exists && data != null;
            Data = Exists ? data : null;
        }
    }

    /// <summary>
    /// Host-local AES-256 + SHA-256 + Atomic-Write 4-slot save storage for Multiplayer Co-op runs.
    /// Stores up to 4 files under Application.persistentDataPath/MultiSaves/slot_1..4.ter.
    /// Seat items (Seat 0 = Host, Seats 1..3 = Clients) are unbound from UserId/ClientId so any joining player can inherit them.
    /// </summary>
    public static class MultiplayerLocalSaveSystem
    {
        public const int MaxMultiSaveSlots = 4;

        // Dedicated 256-bit AES key/IV separate from authsession.ter and Singleplayer gamesave.ter.
        private static readonly byte[] AesKey = new byte[]
        {
            61, 14, 92, 33, 77, 19, 108, 45, 84, 29, 63, 117, 52, 88, 11, 73,
            95, 41, 17, 68, 123, 36, 59, 82, 24, 101, 47, 13, 90, 66, 38, 119
        };

        private static readonly byte[] AesIv = new byte[]
        {
            19, 44, 72, 91, 15, 63, 88, 27, 54, 109, 31, 77, 42, 85, 61, 12
        };

        public static bool HasPendingLoad =>
            PendingSaveData != null &&
            !string.IsNullOrWhiteSpace(PendingSaveData.ownerUserId) &&
            string.Equals(PendingSaveData.ownerUserId, SaveAccountScope.GetCurrentAccountKey(), StringComparison.Ordinal);

        public static int PendingSlotIndex { get; private set; } = -1;
        public static MultiplayerSaveData PendingSaveData { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ClearPendingLoad();
        }

        public static string SaveDirectoryPath => SaveAccountScope.GetMultiSaveDirectory();

        public static string GetSlotFilePath(int slotIndex)
        {
            ValidateSlotIndex(slotIndex);
            return SaveAccountScope.GetMultiSaveSlotPath(slotIndex);
        }

        /// <summary>
        /// Sets a validated local save slot as the active pending multiplayer load before transitioning to Multiplayer 1.
        /// </summary>
        public static bool SetPendingLoad(int slotIndex)
        {
            if (!TryLoadSlot(slotIndex, out MultiplayerSaveData data))
            {
                ClearPendingLoad();
                return false;
            }

            PendingSlotIndex = slotIndex;
            PendingSaveData = data;
            return true;
        }

        /// <summary>
        /// Clears pending load state after restoration or when returning to normal New Game flows.
        /// </summary>
        public static void ClearPendingLoad()
        {
            PendingSlotIndex = -1;
            PendingSaveData = null;
        }

        public static List<MultiplayerSaveSlotSummary> GetAllSlotSummaries()
        {
            var list = new List<MultiplayerSaveSlotSummary>(MaxMultiSaveSlots);
            for (int slot = 1; slot <= MaxMultiSaveSlots; slot++)
            {
                bool ok = TryLoadSlot(slot, out MultiplayerSaveData data);
                list.Add(new MultiplayerSaveSlotSummary(slot, ok, data));
            }

            return list;
        }

        /// <summary>
        /// Returns the first free slot index (1..4), or -1 when all 4 slots are occupied.
        /// </summary>
        public static int FindFirstEmptySlot()
        {
            for (int slot = 1; slot <= MaxMultiSaveSlots; slot++)
            {
                if (!TryLoadSlot(slot, out _))
                {
                    return slot;
                }
            }

            return -1;
        }

        public static bool SaveSlot(int slotIndex, MultiplayerSaveData data, out string error)
        {
            error = string.Empty;
            if (slotIndex < 1 || slotIndex > MaxMultiSaveSlots)
            {
                error = $"Slot không hợp lệ ({slotIndex}). Chỉ hỗ trợ từ 1 đến {MaxMultiSaveSlots}.";
                return false;
            }

            if (data == null || string.IsNullOrWhiteSpace(data.SceneName))
            {
                error = "Dữ liệu màn chơi không hợp lệ.";
                return false;
            }

            try
            {
                data.SaveVersion = MultiplayerSaveData.CurrentVersion;
                data.ownerUserId = SaveAccountScope.GetCurrentAccountKey();
                data.SlotIndex = slotIndex;
                data.RoomName = string.IsNullOrWhiteSpace(data.RoomName) ? $"Phòng {slotIndex}" : data.RoomName.Trim();
                data.SceneName = data.SceneName.Trim();
                data.SavedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

                if (data.Seats == null)
                {
                    data.Seats = new List<MultiplayerSeatSaveData>();
                }

                int totalItems = 0;
                for (int i = 0; i < data.Seats.Count; i++)
                {
                    if (data.Seats[i] == null) continue;
                    if (data.Seats[i].InventoryItemIds == null)
                    {
                        data.Seats[i].InventoryItemIds = new List<string>();
                    }

                    totalItems += data.Seats[i].InventoryItemIds.Count;
                }

                data.PlayerCount = Mathf.Max(1, data.Seats.Count);
                data.TotalItemCount = totalItems;
                data.PayloadChecksum = ComputeChecksum(data);

                string json = JsonUtility.ToJson(data);
                byte[] encrypted = EncryptAes(json);
                WriteBytesAtomically(GetSlotFilePath(slotIndex), encrypted);

                Debug.Log($"[MultiSave] Saved slot {slotIndex} ('{data.RoomName}', scene='{data.SceneName}', seats={data.Seats.Count}, items={data.TotalItemCount}) at {GetSlotFilePath(slotIndex)}");
                return true;
            }
            catch (Exception ex)
            {
                error = $"Lỗi lưu file slot {slotIndex}: {ex.Message}";
                Debug.LogError($"[MultiSave] {error}");
                return false;
            }
        }

        public static bool TryLoadSlot(int slotIndex, out MultiplayerSaveData data)
        {
            data = null;
            if (slotIndex < 1 || slotIndex > MaxMultiSaveSlots)
            {
                return false;
            }

            string path = GetSlotFilePath(slotIndex);
            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                byte[] encrypted = File.ReadAllBytes(path);
                if (encrypted == null || encrypted.Length == 0)
                {
                    return false;
                }

                string json = DecryptAes(encrypted);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return false;
                }

                MultiplayerSaveData parsed = JsonUtility.FromJson<MultiplayerSaveData>(json);
                if (parsed == null || string.IsNullOrWhiteSpace(parsed.SceneName))
                {
                    return false;
                }

                string currentOwner = SaveAccountScope.GetCurrentAccountKey();
                if (string.IsNullOrWhiteSpace(parsed.ownerUserId) ||
                    !string.Equals(parsed.ownerUserId, currentOwner, StringComparison.Ordinal))
                {
                    Debug.LogWarning($"[MultiSave] Rejected slot {slotIndex} due to ownerUserId mismatch (expected '{currentOwner}').");
                    return false;
                }

                if (parsed.Seats == null)
                {
                    parsed.Seats = new List<MultiplayerSeatSaveData>();
                }

                if (!string.IsNullOrWhiteSpace(parsed.PayloadChecksum))
                {
                    string expected = ComputeChecksum(parsed);
                    if (!string.Equals(parsed.PayloadChecksum, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        Debug.LogWarning($"[MultiSave] Checksum mismatch in slot {slotIndex}; skipping corrupted file.");
                        return false;
                    }
                }

                parsed.SlotIndex = slotIndex;
                data = parsed;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MultiSave] Failed to read slot {slotIndex}: {ex.Message}");
                return false;
            }
        }

        public static bool DeleteSlot(int slotIndex)
        {
            if (slotIndex < 1 || slotIndex > MaxMultiSaveSlots)
            {
                return false;
            }

            if (PendingSlotIndex == slotIndex)
            {
                ClearPendingLoad();
            }

            string path = GetSlotFilePath(slotIndex);
            string[] candidates = { path, path + ".tmp", path + ".bak" };
            bool deletedAny = false;

            for (int i = 0; i < candidates.Length; i++)
            {
                if (!File.Exists(candidates[i]))
                {
                    continue;
                }

                try
                {
                    File.Delete(candidates[i]);
                    deletedAny = true;
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[MultiSave] Failed to delete '{candidates[i]}': {ex.Message}");
                }
            }

            return deletedAny;
        }

        public static string FormatSceneDisplayLabel(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                return "Màn chơi";
            }

            string trimmed = sceneName.Trim();
            if (string.Equals(trimmed, "Level_0_Net", StringComparison.OrdinalIgnoreCase))
            {
                return "Level 0";
            }

            if (string.Equals(trimmed, "Level_29_Net", StringComparison.OrdinalIgnoreCase))
            {
                return "Level 29";
            }

            return trimmed.Replace("_Net", string.Empty).Replace("_", " ");
        }

        private static void ValidateSlotIndex(int slotIndex)
        {
            if (slotIndex < 1 || slotIndex > MaxMultiSaveSlots)
            {
                throw new ArgumentOutOfRangeException(nameof(slotIndex), $"Slot index must be between 1 and {MaxMultiSaveSlots}.");
            }
        }

        private static string ComputeChecksum(MultiplayerSaveData data)
        {
            var sb = new StringBuilder(512);
            sb.Append(data.SaveVersion).Append('|')
              .Append(data.ownerUserId ?? string.Empty).Append('|')
              .Append(data.SlotIndex).Append('|')
              .Append(data.RoomName ?? string.Empty).Append('|')
              .Append(data.SceneName ?? string.Empty).Append('|')
              .Append(data.MapSeed).Append('|')
              .Append(data.FloorIndex).Append('|')
              .Append(data.Difficulty).Append('|')
              .Append(data.RoundCount).Append('|')
              .Append(data.SingleFloorIndex).Append('|')
              .Append(data.RunTotalKills).Append('|')
              .Append(data.RunTotalTime.ToString("R", CultureInfo.InvariantCulture)).Append('|')
              .Append(data.RunTeamCoins).Append('|')
              .Append(data.PlayerCount).Append('|')
              .Append(data.TotalItemCount).Append('|');

            if (data.Seats != null)
            {
                for (int i = 0; i < data.Seats.Count; i++)
                {
                    MultiplayerSeatSaveData seat = data.Seats[i];
                    if (seat == null) continue;
                    sb.Append(seat.SeatIndex).Append(':')
                      .Append(seat.OriginalPlayerName ?? string.Empty).Append(':')
                      .Append(seat.SelectedSlot).Append(':')
                      .Append(seat.Health.ToString("R", CultureInfo.InvariantCulture)).Append(':')
                      .Append(seat.FlashlightCharge.ToString("R", CultureInfo.InvariantCulture)).Append(':');

                    if (seat.InventoryItemIds != null)
                    {
                        for (int j = 0; j < seat.InventoryItemIds.Count; j++)
                        {
                            sb.Append(seat.InventoryItemIds[j] ?? string.Empty).Append(',');
                        }
                    }

                    sb.Append(';');
                }
            }

            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                var hex = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    hex.Append(hash[i].ToString("x2"));
                }

                return hex.ToString();
            }
        }

        private static byte[] EncryptAes(string plainText)
        {
            using (Aes aes = Aes.Create())
            {
                aes.Key = AesKey;
                aes.IV = AesIv;
                using (ICryptoTransform encryptor = aes.CreateEncryptor(aes.Key, aes.IV))
                using (var ms = new MemoryStream())
                {
                    using (var cs = new CryptoStream(ms, encryptor, CryptoStreamMode.Write))
                    using (var sw = new StreamWriter(cs, Encoding.UTF8))
                    {
                        sw.Write(plainText);
                    }

                    return ms.ToArray();
                }
            }
        }

        private static string DecryptAes(byte[] cipherText)
        {
            using (Aes aes = Aes.Create())
            {
                aes.Key = AesKey;
                aes.IV = AesIv;
                using (ICryptoTransform decryptor = aes.CreateDecryptor(aes.Key, aes.IV))
                using (var ms = new MemoryStream(cipherText))
                using (var cs = new CryptoStream(ms, decryptor, CryptoStreamMode.Read))
                using (var sr = new StreamReader(cs, Encoding.UTF8))
                {
                    return sr.ReadToEnd();
                }
            }
        }

        private static void WriteBytesAtomically(string targetPath, byte[] bytes)
        {
            string dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tempPath = targetPath + ".tmp";
            string backupPath = targetPath + ".bak";

            try
            {
                using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(flushToDisk: true);
                }

                if (File.Exists(targetPath))
                {
                    try
                    {
                        File.Replace(tempPath, targetPath, backupPath, ignoreMetadataErrors: true);
                        if (File.Exists(backupPath))
                        {
                            File.Delete(backupPath);
                        }
                    }
                    catch
                    {
                        File.Copy(tempPath, targetPath, overwrite: true);
                        File.Delete(tempPath);
                    }
                }
                else
                {
                    File.Move(tempPath, targetPath);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                }
                catch
                {
                    // Ignore cleanup error.
                }

                throw;
            }
        }
    }
}

