using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TER.Flags;
using TER.Items;
using TER.TDKHOA.SaveSystem;

public class PlayerReturnHandler : MonoBehaviour
{
    private IEnumerator Start()
    {
        // 1. Verify the travel pass from the hard drive
        if (PlayerPrefs.GetInt("IsReturningFromMinigame", 0) == 1)
        {
            // Delay to allow map generation to finish placing the player at the default spawn
            yield return new WaitForSeconds(0.5f);

            // Retrieve the ReturnSpawnPoint coordinates
            float x = PlayerPrefs.GetFloat("ReturnPosX");
            float y = PlayerPrefs.GetFloat("ReturnPosY");
            float z = PlayerPrefs.GetFloat("ReturnPosZ");

            // Bend physics to allow instant teleportation
            CharacterController cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            transform.position = new Vector3(x, y, z);

            if (cc != null) cc.enabled = true;

            // 2. Consume the travel pass
            PlayerPrefs.SetInt("IsReturningFromMinigame", 0);
            PlayerPrefs.Save();

            // 3. Permanently engrave the cleared flag into Kiệt's GameFlagStore
            GameFlagStore flagStore = GameFlagStore.FindActiveStore();
            if (flagStore != null)
            {
                flagStore.Set("Sinkhole_Cleared");
                Debug.Log("<color=yellow>FLAG SET: Sinkhole_Cleared</color>");
            }

            // 4. Wait for LocalSaveSystem (if present) so it does not overwrite items restored from cache
            float waitElapsed = 0f;
            while (LocalSaveSystem.IsLoadingFromSave && waitElapsed < 3f)
            {
                waitElapsed += Time.deltaTime;
                yield return null;
            }

            RestoreCachedMinigameInventory();
        }
    }

    /// <summary>
    /// Restores any pre-minigame items cached by SinkholeController that were not already
    /// restored by LocalSaveSystem (e.g., items absent from InventoryCatalog or missed due to load order).
    /// </summary>
    private void RestoreCachedMinigameInventory()
    {
        if (SinkholeController.CachedPreMinigameItems.Count == 0)
            return;

        TER.TDKHOA.Items.Inventory tdkhoaInv = GetComponent<TER.TDKHOA.Items.Inventory>();
        if (tdkhoaInv == null)
            tdkhoaInv = GetComponentInChildren<TER.TDKHOA.Items.Inventory>(true);

        if (tdkhoaInv == null)
            return;

        Dictionary<ItemDefinition, int> targetCounts = new Dictionary<ItemDefinition, int>();
        List<ItemDefinition> orderedItems = new List<ItemDefinition>();

        for (int i = 0; i < SinkholeController.CachedPreMinigameItems.Count; i++)
        {
            ItemDefinition item = SinkholeController.CachedPreMinigameItems[i];
            if (item == null) continue;

            if (!targetCounts.ContainsKey(item))
            {
                targetCounts[item] = 0;
                orderedItems.Add(item);
            }
            targetCounts[item]++;
        }

        Dictionary<ItemDefinition, int> currentCounts = new Dictionary<ItemDefinition, int>();
        for (int i = 0; i < tdkhoaInv.Items.Count; i++)
        {
            ItemDefinition existing = tdkhoaInv.Items[i];
            if (existing == null) continue;

            if (!currentCounts.ContainsKey(existing))
                currentCounts[existing] = 0;
            currentCounts[existing]++;
        }

        int restoredCount = 0;
        for (int i = 0; i < orderedItems.Count; i++)
        {
            ItemDefinition item = orderedItems[i];
            int have = currentCounts.TryGetValue(item, out int count) ? count : 0;
            int missing = targetCounts[item] - have;

            for (int k = 0; k < missing && !tdkhoaInv.IsFull; k++)
            {
                if (tdkhoaInv.TryAdd(item))
                {
                    restoredCount++;
                }
            }
        }

        SinkholeController.CachedPreMinigameItems.Clear();

        if (restoredCount > 0)
        {
            Debug.Log($"<color=green>[PlayerReturnHandler] Restored {restoredCount} cached pre-minigame item(s).</color>");
        }
    }
}