using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

using TER.Flashlight;
using TER.Generator;
using TER.Items;
using TER.SaveSystem;
using PlayerInventory = TER.TDKHOA.Items.Inventory;

namespace TER.TDKHOA.SaveSystem
{
    [Serializable]
    public class LocalSaveData
    {
        public const int CurrentVersion = 3;

        // Core v1 fields (preserved for backward compatibility and NUnit tests).
        public string SceneName;
        public int MapSeed;
        public Vector3 PlayerPosition;
        public List<string> InventoryItemIDs = new List<string>();

        // Account ownership lock (Layer 2 anti-tamper / anti-copy across accounts).
        public string ownerUserId;

        // Extended v2/v3 metadata.
        public int SaveVersion = CurrentVersion;
        public float PlayerRotationY;
        public bool HasPlayerRotation;
        public float Health;
        public bool HasHealth;
        public float FlashlightCharge;
        public bool HasFlashlightCharge;
        public int SelectedSlot = -1;
        public string SavedAtUtc;
        public string PayloadChecksum;

        // Singleplayer Pangea quiz anti-duplication session metadata.
        public string SingleplayerPlaySessionId;
        public List<string> UsedQuizQuestionIds = new List<string>();
    }

    public class LocalSaveSystem : MonoBehaviour
    {
        [Header("Save Settings")]
        [SerializeField] private string saveFileName = "gamesave.ter";

        [Header("In-Game References (Bỏ trống nếu ở Main Menu)")]
        [SerializeField] private Transform playerTransform;
        [SerializeField] private PlayerInventory playerInventory;
        [SerializeField] private InventoryCatalog inventoryCatalog;
        [SerializeField] private WorldGenerator worldGenerator;

        private string SaveFilePath => SaveAccountScope.GetSingleSaveFilePath(saveFileName);

        private readonly byte[] aesKey = new byte[] { 83, 71, 26, 58, 14, 99, 103, 11, 42, 67, 89, 45, 12, 44, 99, 78, 22, 56, 19, 87, 5, 23, 88, 44, 11, 22, 33, 44, 55, 66, 77, 88 };
        private readonly byte[] aesIV = new byte[] { 11, 22, 33, 44, 55, 66, 77, 88, 99, 10, 11, 12, 13, 14, 15, 16 };

        public static bool IsLoadingFromSave = false;
        public static LocalSaveData PendingSaveData = null;
        public static bool LoadInventoryOnly = false;

        /// <summary>
        /// Clears all static pending-load flags so starting a New Game never leaks LoadInventoryOnly or stale save data.
        /// </summary>
        public static void ResetPendingLoadState()
        {
            IsLoadingFromSave = false;
            LoadInventoryOnly = false;
            PendingSaveData = null;
        }

        private void OnEnable()
        {
            TER.Player.Input.PlayerInputReader.OnLocalPlayerReady += BindLocalPlayer;
        }

        private void OnDisable()
        {
            TER.Player.Input.PlayerInputReader.OnLocalPlayerReady -= BindLocalPlayer;
        }

        private void BindLocalPlayer(TER.Player.Input.PlayerInputReader reader)
        {
            if (reader == null)
            {
                return;
            }

            playerTransform = reader.transform;
            playerInventory = reader.GetComponent<PlayerInventory>();
            inventoryCatalog = reader.GetComponent<InventoryCatalog>();
        }

        private void Start()
        {
            AutoFindPlayerIfNeeded();

            if (IsLoadingFromSave)
            {
                if (PendingSaveData == null && TryReadAndValidateSave(out LocalSaveData loadedData))
                {
                    PendingSaveData = loadedData;
                }

                if (PendingSaveData != null)
                {
                    StartCoroutine(ApplySaveDataWithDelay());
                }
                else
                {
                    ResetPendingLoadState();
                }
            }
        }

        private IEnumerator ApplySaveDataWithDelay()
        {
            if (worldGenerator != null)
            {
                float waited = 0f;
                while (worldGenerator.World == null && waited < 10f)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }

                yield return null;
            }
            else
            {
                yield return new WaitForSeconds(0.5f);
            }

            AutoFindPlayerIfNeeded();

            LocalSaveData dataToApply = PendingSaveData;
            bool inventoryOnly = LoadInventoryOnly;
            ResetPendingLoadState();

            if (dataToApply != null)
            {
                ApplyDataToPlayer(dataToApply, inventoryOnly);
                Debug.Log("<color=cyan>[LOCAL SAVE] Đã áp dụng dữ liệu Load Game thành công vào Scene mới!</color>");
            }
        }

        public bool HasValidSaveFile()
        {
            return TryReadAndValidateSave(out _);
        }

        public void DeleteSaveFile()
        {
            ResetPendingLoadState();
            DeleteFileWithTmp(SaveFilePath);
        }

        public static void ClearCompletedRunSave(string fileName = "gamesave.ter")
        {
            ResetPendingLoadState();
            string path = SaveAccountScope.GetSingleSaveFilePath(fileName);
            DeleteFileWithTmp(path);
        }

        public void UIButton_LoadGameFromMenu()
        {
            if (!TryReadAndValidateSave(out LocalSaveData data))
            {
                Debug.LogWarning("[LOCAL SAVE] Không tìm thấy file save hợp lệ cho tài khoản hiện tại để Load từ Menu.");
                return;
            }

            PendingSaveData = data;
            IsLoadingFromSave = true;
            LoadInventoryOnly = false;

            SaveAccountScope.SetInt("GameSeed", PendingSaveData.MapSeed);
            PlayerPrefs.Save();
            GameSceneManager.Load(PendingSaveData.SceneName);
        }

        public void UIButton_SaveGame()
        {
            AutoFindPlayerIfNeeded();
            if (playerTransform == null || playerInventory == null)
            {
                return;
            }

            int currentSeed = (worldGenerator != null && worldGenerator.World != null)
                ? worldGenerator.World.Seed
                : SaveAccountScope.GetInt("GameSeed", 123456);

            string currentOwner = SaveAccountScope.GetCurrentAccountKey();

            var data = new LocalSaveData
            {
                SaveVersion = LocalSaveData.CurrentVersion,
                ownerUserId = currentOwner,
                SceneName = SceneManager.GetActiveScene().name,
                MapSeed = currentSeed,
                PlayerPosition = playerTransform.position,
                PlayerRotationY = playerTransform.eulerAngles.y,
                HasPlayerRotation = true,
                SelectedSlot = playerInventory.SelectedSlot,
                SavedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                SingleplayerPlaySessionId = TER.TDKHOA.PangeaTrade.SingleplayerQuizSession.PlaySessionId,
                UsedQuizQuestionIds = TER.TDKHOA.PangeaTrade.SingleplayerQuizSession.GetUsedQuestionIdsSnapshot()
            };

            HealthComponent health = playerTransform.GetComponent<HealthComponent>();
            if (health != null && !health.IsDead && health.CurrentHealth > 0f)
            {
                data.Health = health.CurrentHealth;
                data.HasHealth = true;
            }

            FlashlightController flashlight = playerTransform.GetComponent<FlashlightController>();
            if (flashlight != null)
            {
                data.FlashlightCharge = flashlight.Charge;
                data.HasFlashlightCharge = true;
            }

            foreach (ItemDefinition item in playerInventory.Items)
            {
                if (item != null && !string.IsNullOrWhiteSpace(item.Id))
                {
                    data.InventoryItemIDs.Add(item.Id.Trim());
                }
            }

            data.PayloadChecksum = ComputeChecksum(data);

            try
            {
                string json = JsonUtility.ToJson(data);
                byte[] encryptedData = EncryptAES(json);
                WriteBytesAtomically(SaveFilePath, encryptedData);
                Debug.Log($"<color=green>[LOCAL SAVE] Đã lưu game (atomic AES) tại: {SaveFilePath}</color>");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LOCAL SAVE] Lỗi lưu game: {ex.Message}");
            }
        }

        public void UIButton_QuickLoadInGame()
        {
            if (!TryReadAndValidateSave(out LocalSaveData data))
            {
                return;
            }

            PendingSaveData = data;
            IsLoadingFromSave = true;
            LoadInventoryOnly = false;

            SaveAccountScope.SetInt("GameSeed", PendingSaveData.MapSeed);
            PlayerPrefs.Save();
            GameSceneManager.Load(SceneManager.GetActiveScene().name);
        }

        /// <summary>
        /// Writes a Singleplayer save payload directly for the active account scope (used by tests and programmatic saves).
        /// </summary>
        public bool SaveDataForCurrentAccount(LocalSaveData data)
        {
            if (data == null || string.IsNullOrWhiteSpace(data.SceneName))
            {
                return false;
            }

            try
            {
                data.SaveVersion = LocalSaveData.CurrentVersion;
                data.ownerUserId = SaveAccountScope.GetCurrentAccountKey();
                if (data.InventoryItemIDs == null)
                {
                    data.InventoryItemIDs = new List<string>();
                }

                data.SavedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                data.PayloadChecksum = ComputeChecksum(data);

                string json = JsonUtility.ToJson(data);
                byte[] encryptedData = EncryptAES(json);
                WriteBytesAtomically(SaveFilePath, encryptedData);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LOCAL SAVE] Failed to write account-scoped save: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Attempts to read and validate the active account's Singleplayer save file.
        /// Rejects legacy files without ownerUserId and files belonging to any other account.
        /// </summary>
        public bool TryLoadValidatedSave(out LocalSaveData data)
        {
            return TryReadAndValidateSave(out data);
        }

        private bool TryReadAndValidateSave(out LocalSaveData data)
        {
            data = null;
            if (!File.Exists(SaveFilePath))
            {
                return false;
            }

            try
            {
                byte[] encryptedData = File.ReadAllBytes(SaveFilePath);
                if (encryptedData == null || encryptedData.Length == 0)
                {
                    return false;
                }

                string json = DecryptAES(encryptedData);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return false;
                }

                LocalSaveData parsed = JsonUtility.FromJson<LocalSaveData>(json);
                if (parsed == null ||
                    string.IsNullOrWhiteSpace(parsed.SceneName) ||
                    string.Equals(parsed.SceneName, "TestUI", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(parsed.SceneName, "CharSelect", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                string currentOwner = SaveAccountScope.GetCurrentAccountKey();
                if (string.IsNullOrWhiteSpace(parsed.ownerUserId) ||
                    !string.Equals(parsed.ownerUserId, currentOwner, StringComparison.Ordinal))
                {
                    Debug.LogWarning($"[LOCAL SAVE] Rejected save file due to ownerUserId mismatch (expected '{currentOwner}').");
                    return false;
                }

                if (parsed.InventoryItemIDs == null)
                {
                    parsed.InventoryItemIDs = new List<string>();
                }

                if (!string.IsNullOrWhiteSpace(parsed.PayloadChecksum))
                {
                    string expected = ComputeChecksum(parsed);
                    if (!string.Equals(parsed.PayloadChecksum, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        Debug.LogWarning("[LOCAL SAVE] Checksum mismatch on local save file; ignoring corrupted save.");
                        return false;
                    }
                }

                data = parsed;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void ApplyDataToPlayer(LocalSaveData data, bool loadInventoryOnly = false)
        {
            if (data == null)
            {
                return;
            }

            if (!loadInventoryOnly && playerTransform != null)
            {
                CharacterController cc = playerTransform.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;

                playerTransform.position = data.PlayerPosition;
                if (data.HasPlayerRotation)
                {
                    Vector3 euler = playerTransform.eulerAngles;
                    euler.y = data.PlayerRotationY;
                    playerTransform.eulerAngles = euler;
                }

                Physics.SyncTransforms();
                if (cc != null) cc.enabled = true;

                if (data.HasHealth && data.Health > 0f)
                {
                    HealthComponent health = playerTransform.GetComponent<HealthComponent>();
                    if (health != null)
                    {
                        health.ApplyNetworkHealth(data.Health);
                    }
                }

                if (data.HasFlashlightCharge)
                {
                    FlashlightController flashlight = playerTransform.GetComponent<FlashlightController>();
                    if (flashlight != null)
                    {
                        flashlight.SetCharge(data.FlashlightCharge);
                    }
                }
            }
            else
            {
                Debug.Log("<color=cyan>[LOCAL SAVE] Giữ nguyên vị trí mặc định của Scene mới, tiến hành load túi đồ...</color>");
            }

            if (playerInventory != null)
            {
                playerInventory.ClearInventory();
                if (data.InventoryItemIDs != null)
                {
                    for (int i = 0; i < data.InventoryItemIDs.Count; i++)
                    {
                        ItemDefinition itemDef = ResolveItemDefinition(data.InventoryItemIDs[i]);
                        if (itemDef != null)
                        {
                            playerInventory.TryAdd(itemDef);
                        }
                    }
                }

                if (data.SelectedSlot >= 0 && data.SelectedSlot < playerInventory.Items.Count)
                {
                    playerInventory.SelectSlot(data.SelectedSlot);
                }

                var heldItemCtrl = playerInventory.GetComponent<TER.TDKHOA.Items.HeldItemController>();
                if (heldItemCtrl != null) heldItemCtrl.PlayPickupAnimation();
            }

            if (data.InventoryItemIDs != null)
            {
                CleanupDuplicateWorldItems(data.InventoryItemIDs);
            }

            if (!string.IsNullOrWhiteSpace(data.SingleplayerPlaySessionId) ||
                (data.UsedQuizQuestionIds != null && data.UsedQuizQuestionIds.Count > 0))
            {
                TER.TDKHOA.PangeaTrade.SingleplayerQuizSession.RestoreFromSave(
                    data.SingleplayerPlaySessionId,
                    data.UsedQuizQuestionIds);
            }
        }

        private ItemDefinition ResolveItemDefinition(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                return null;
            }

            string normalized = itemId.Trim();
            if (inventoryCatalog != null)
            {
                ItemDefinition fromCatalog = inventoryCatalog.Find(normalized);
                if (fromCatalog != null)
                {
                    return fromCatalog;
                }
            }

            // Fallback lookup across loaded ItemDefinitions if an item was omitted from InventoryCatalog.
            ItemDefinition[] allDefs = Resources.FindObjectsOfTypeAll<ItemDefinition>();
            for (int i = 0; i < allDefs.Length; i++)
            {
                if (allDefs[i] != null && string.Equals(allDefs[i].Id, normalized, StringComparison.Ordinal))
                {
                    return allDefs[i];
                }
            }

            return null;
        }

        private void CleanupDuplicateWorldItems(List<string> savedInventoryIds)
        {
            List<string> itemsToDestroy = new List<string>(savedInventoryIds);
            TER.TDKHOA.Items.HeldItemController heldItemCtrl = playerInventory != null
                ? playerInventory.GetComponent<TER.TDKHOA.Items.HeldItemController>()
                : (playerTransform != null ? playerTransform.GetComponentInChildren<TER.TDKHOA.Items.HeldItemController>(true) : null);

            TER.Items.ItemPickup[] itemsOnGround = FindObjectsByType<TER.Items.ItemPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (var groundItem in itemsOnGround)
            {
                if (playerTransform != null && groundItem.transform.IsChildOf(playerTransform))
                {
                    continue;
                }

                if (groundItem.Item != null && itemsToDestroy.Contains(groundItem.Item.Id))
                {
                    // Cache the scene-scaled held visual template before destroying the duplicate ground pickup.
                    heldItemCtrl?.RegisterTemplate(groundItem);
                    itemsToDestroy.Remove(groundItem.Item.Id);
                    Destroy(groundItem.gameObject);
                }
            }
        }

        private byte[] EncryptAES(string plainText)
        {
            using (Aes aesAlg = Aes.Create())
            {
                aesAlg.Key = aesKey;
                aesAlg.IV = aesIV;
                ICryptoTransform encryptor = aesAlg.CreateEncryptor(aesAlg.Key, aesAlg.IV);
                using (MemoryStream msEncrypt = new MemoryStream())
                {
                    using (CryptoStream csEncrypt = new CryptoStream(msEncrypt, encryptor, CryptoStreamMode.Write))
                    {
                        using (StreamWriter swEncrypt = new StreamWriter(csEncrypt))
                        {
                            swEncrypt.Write(plainText);
                        }
                        return msEncrypt.ToArray();
                    }
                }
            }
        }

        private string DecryptAES(byte[] cipherText)
        {
            using (Aes aesAlg = Aes.Create())
            {
                aesAlg.Key = aesKey;
                aesAlg.IV = aesIV;
                ICryptoTransform decryptor = aesAlg.CreateDecryptor(aesAlg.Key, aesAlg.IV);
                using (MemoryStream msDecrypt = new MemoryStream(cipherText))
                {
                    using (CryptoStream csDecrypt = new CryptoStream(msDecrypt, decryptor, CryptoStreamMode.Read))
                    {
                        using (StreamReader srDecrypt = new StreamReader(csDecrypt))
                        {
                            return srDecrypt.ReadToEnd();
                        }
                    }
                }
            }
        }

        private static string ComputeChecksum(LocalSaveData data)
        {
            if (data == null)
            {
                return string.Empty;
            }

            var sb = new StringBuilder(256);
            sb.Append(data.SaveVersion).Append('|')
              .Append(data.ownerUserId ?? string.Empty).Append('|')
              .Append(data.SceneName ?? string.Empty).Append('|')
              .Append(data.MapSeed).Append('|')
              .Append(data.PlayerPosition.x.ToString("R", CultureInfo.InvariantCulture)).Append(',')
              .Append(data.PlayerPosition.y.ToString("R", CultureInfo.InvariantCulture)).Append(',')
              .Append(data.PlayerPosition.z.ToString("R", CultureInfo.InvariantCulture)).Append('|')
              .Append(data.PlayerRotationY.ToString("R", CultureInfo.InvariantCulture)).Append('|')
              .Append(data.HasPlayerRotation).Append('|')
              .Append(data.Health.ToString("R", CultureInfo.InvariantCulture)).Append('|')
              .Append(data.HasHealth).Append('|')
              .Append(data.FlashlightCharge.ToString("R", CultureInfo.InvariantCulture)).Append('|')
              .Append(data.HasFlashlightCharge).Append('|')
              .Append(data.SelectedSlot).Append('|');

            if (data.InventoryItemIDs != null)
            {
                for (int i = 0; i < data.InventoryItemIDs.Count; i++)
                {
                    sb.Append(data.InventoryItemIDs[i] ?? string.Empty).Append(';');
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

        private static void WriteBytesAtomically(string targetPath, byte[] bytes)
        {
            string directory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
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
                    // Ignore cleanup failure.
                }

                throw;
            }
        }

        private static void DeleteFileWithTmp(string targetPath)
        {
            string[] candidates = { targetPath, targetPath + ".tmp", targetPath + ".bak" };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (!File.Exists(candidates[i]))
                {
                    continue;
                }

                try
                {
                    File.Delete(candidates[i]);
                }
                catch (Exception e)
                {
                    Debug.LogError($"[LOCAL SAVE] Failed to delete file '{candidates[i]}': {e.Message}");
                }
            }
        }

        private void AutoFindPlayerIfNeeded()
        {
            if (playerTransform != null && playerInventory != null)
            {
                return;
            }

            var inventories = FindObjectsByType<PlayerInventory>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (var inv in inventories)
            {
                var netObj = inv.GetComponent<Unity.Netcode.NetworkObject>();

                if (netObj == null || (netObj.IsSpawned && netObj.IsOwner))
                {
                    playerTransform = inv.transform;
                    playerInventory = inv;
                    inventoryCatalog = inv.GetComponent<InventoryCatalog>();
                    break;
                }
            }
        }
    }
}
