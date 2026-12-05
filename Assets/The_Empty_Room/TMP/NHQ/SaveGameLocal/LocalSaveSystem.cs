using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.SceneManagement;

using TER.Items;
using TER.Generator;
using PlayerInventory = TER.TDKHOA.Items.Inventory;

namespace TER.TDKHOA.SaveSystem
{
    [Serializable]
    public class LocalSaveData
    {
        public string SceneName;
        public int MapSeed;
        public Vector3 PlayerPosition;
        public List<string> InventoryItemIDs = new List<string>();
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

        private string SaveFilePath => Path.Combine(Application.persistentDataPath, saveFileName);

        private readonly byte[] aesKey = new byte[] { 83, 71, 26, 58, 14, 99, 103, 11, 42, 67, 89, 45, 12, 44, 99, 78, 22, 56, 19, 87, 5, 23, 88, 44, 11, 22, 33, 44, 55, 66, 77, 88 };
        private readonly byte[] aesIV = new byte[] { 11, 22, 33, 44, 55, 66, 77, 88, 99, 10, 11, 12, 13, 14, 15, 16 };

        public static bool IsLoadingFromSave = false;
        public static LocalSaveData PendingSaveData = null;
        public static bool LoadInventoryOnly = false;

        // ==========================================
        // LẮNG NGHE SỰ KIỆN KHI PLAYER ĐƯỢC SPAWN RA
        // ==========================================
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
            playerTransform = reader.transform;
            playerInventory = reader.GetComponent<PlayerInventory>();
            inventoryCatalog = reader.GetComponent<InventoryCatalog>();
        }
        // ==========================================

        private void Start()
        {
            // Quét tìm ngay từ đầu cho các scene Offline (nhân vật đặt sẵn)
            AutoFindPlayerIfNeeded();

            // Nếu có cờ chuyển scene từ thang máy hoặc load game
            if (IsLoadingFromSave)
            {
                if (PendingSaveData == null && File.Exists(SaveFilePath))
                {
                    try
                    {
                        byte[] encryptedData = File.ReadAllBytes(SaveFilePath);
                        string json = DecryptAES(encryptedData);
                        PendingSaveData = JsonUtility.FromJson<LocalSaveData>(json);
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"[LOCAL SAVE] Lỗi đọc file save ngầm khi đổi scene: {e.Message}");
                    }
                }

                if (PendingSaveData != null)
                {
                    StartCoroutine(ApplySaveDataWithDelay());
                }
            }
        }

        private IEnumerator ApplySaveDataWithDelay()
        {
            if (worldGenerator != null)
            {
                while (worldGenerator.World == null)
                {
                    yield return null;
                }
                yield return null;
            }
            else
            {
                yield return new WaitForSeconds(0.5f);
            }

            ApplyDataToPlayer(PendingSaveData, LoadInventoryOnly);

            IsLoadingFromSave = false;
            LoadInventoryOnly = false;
            PendingSaveData = null;

            Debug.Log("<color=cyan>[LOCAL SAVE] Đã áp dụng dữ liệu Load Game thành công vào Scene mới!</color>");
        }

        public bool HasValidSaveFile()
        {
            if (!File.Exists(SaveFilePath))
                return false;

            try
            {
                byte[] encryptedData = File.ReadAllBytes(SaveFilePath);
                if (encryptedData == null || encryptedData.Length == 0)
                    return false;

                string json = DecryptAES(encryptedData);
                LocalSaveData data = JsonUtility.FromJson<LocalSaveData>(json);
                return data != null
                    && !string.IsNullOrWhiteSpace(data.SceneName)
                    && !string.Equals(data.SceneName, "TestUI", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public void DeleteSaveFile()
        {
            IsLoadingFromSave = false;
            LoadInventoryOnly = false;
            PendingSaveData = null;

            if (File.Exists(SaveFilePath))
            {
                try
                {
                    File.Delete(SaveFilePath);
                    Debug.Log("<color=yellow>[LOCAL SAVE] Deleted completed-run save file.</color>");
                }
                catch (Exception e)
                {
                    Debug.LogError($"[LOCAL SAVE] Failed to delete save file: {e.Message}");
                }
            }
        }

        public static void ClearCompletedRunSave(string fileName = "gamesave.ter")
        {
            IsLoadingFromSave = false;
            LoadInventoryOnly = false;
            PendingSaveData = null;

            string path = Path.Combine(Application.persistentDataPath, fileName);
            if (File.Exists(path))
            {
                try
                {
                    File.Delete(path);
                    Debug.Log("<color=yellow>[LOCAL SAVE] Cleared completed-run save file.</color>");
                }
                catch (Exception e)
                {
                    Debug.LogError($"[LOCAL SAVE] Failed to clear completed-run save file: {e.Message}");
                }
            }
        }

        public void UIButton_LoadGameFromMenu()
        {
            if (!File.Exists(SaveFilePath)) return;

            try
            {
                byte[] encryptedData = File.ReadAllBytes(SaveFilePath);
                string json = DecryptAES(encryptedData);

                PendingSaveData = JsonUtility.FromJson<LocalSaveData>(json);
                IsLoadingFromSave = true;

                PlayerPrefs.SetInt("GameSeed", PendingSaveData.MapSeed);
                GameSceneManager.Load(PendingSaveData.SceneName);
            }
            catch (Exception e)
            {
                Debug.LogError($"[LOCAL SAVE] Lỗi đọc file save từ Menu: {e.Message}");
            }
        }

        public void UIButton_SaveGame()
        {
            AutoFindPlayerIfNeeded();
            if (playerTransform == null || playerInventory == null) return;

            int currentSeed = (worldGenerator != null && worldGenerator.World != null)
                ? worldGenerator.World.Seed
                : PlayerPrefs.GetInt("GameSeed", 123456);

            LocalSaveData data = new LocalSaveData
            {
                SceneName = SceneManager.GetActiveScene().name,
                MapSeed = currentSeed,
                PlayerPosition = playerTransform.position
            };

            foreach (var item in playerInventory.Items)
            {
                if (item != null) data.InventoryItemIDs.Add(item.Id);
            }

            string json = JsonUtility.ToJson(data);
            byte[] encryptedData = EncryptAES(json);
            File.WriteAllBytes(SaveFilePath, encryptedData);

            Debug.Log($"<color=green>[LOCAL SAVE] Đã lưu game tại: {SaveFilePath}</color>");
        }

        public void UIButton_QuickLoadInGame()
        {
            if (!File.Exists(SaveFilePath)) return;

            try
            {
                byte[] encryptedData = File.ReadAllBytes(SaveFilePath);
                string json = DecryptAES(encryptedData);

                PendingSaveData = JsonUtility.FromJson<LocalSaveData>(json);
                IsLoadingFromSave = true;

                PlayerPrefs.SetInt("GameSeed", PendingSaveData.MapSeed);

                GameSceneManager.Load(SceneManager.GetActiveScene().name);
            }
            catch (Exception e)
            {
                Debug.LogError($"[LOCAL SAVE] Lỗi Quick Load: {e.Message}");
            }
        }

        private void ApplyDataToPlayer(LocalSaveData data, bool loadInventoryOnly = false)
        {
            // NẾU CHỈ LOAD TÚI ĐỒ (ĐI THANG MÁY), BỎ QUA VIỆC ĐÈ VỊ TRÍ PLAYER
            if (!loadInventoryOnly && playerTransform != null)
            {
                CharacterController cc = playerTransform.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                playerTransform.position = data.PlayerPosition;
                if (cc != null) cc.enabled = true;
            }
            else
            {
                Debug.Log("<color=cyan>[LOCAL SAVE] Giữ nguyên vị trí mặc định của Scene mới, tiến hành load túi đồ...</color>");
            }

            // LUÔN LUÔN NẠP LẠI TÚI ĐỒ (INVENTORY)
            if (playerInventory != null && inventoryCatalog != null)
            {
                playerInventory.ClearInventory();
                foreach (string itemId in data.InventoryItemIDs)
                {
                    ItemDefinition itemDef = inventoryCatalog.Find(itemId);
                    if (itemDef != null) playerInventory.TryAdd(itemDef);
                }
                var heldItemCtrl = playerInventory.GetComponent<TER.TDKHOA.Items.HeldItemController>();
                if (heldItemCtrl != null) heldItemCtrl.PlayPickupAnimation();
            }

            CleanupDuplicateWorldItems(data.InventoryItemIDs);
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

        private void AutoFindPlayerIfNeeded()
        {
            // Nếu đã gán sẵn rồi thì không cần tìm lại
            if (playerTransform != null && playerInventory != null) return;

            // Quét tất cả các túi đồ (Inventory) đang có trong Scene
            var inventories = FindObjectsByType<PlayerInventory>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (var inv in inventories)
            {
                var netObj = inv.GetComponent<Unity.Netcode.NetworkObject>();

                // Chấp nhận nếu chơi Offline (không có NetworkObject) HOẶC chơi Online và đây là nhân vật của mình (IsOwner)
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