using UnityEngine;
using TER.Flags;
using TER.TDKHOA.SaveSystem;

public class LiveOrDieExitTrigger : MonoBehaviour
{
    private bool hasTriggered = false;

    private void OnTriggerEnter(Collider other)
    {
        if (!hasTriggered && other.CompareTag("Player"))
        {
            hasTriggered = true;
            Debug.Log("<color=green>MINIGAME CLEARED: Returning to the original world...</color>");

            // Stop LiveOrDie's InventoryPresistence from overwriting PlayerPrefs during scene fade-out.
            InventoryPresistence minigamePersistence = other.GetComponentInParent<InventoryPresistence>();
            if (minigamePersistence == null)
            {
                minigamePersistence = other.GetComponentInChildren<InventoryPresistence>(true);
            }
            if (minigamePersistence != null)
            {
                minigamePersistence.enabled = false;
            }

            // Restore the pre-minigame inventory snapshot so InventoryPresistence loads the exact items on return.
            if (TER.SaveSystem.SaveAccountScope.HasKey(SinkholeController.MinigameInventoryBackupKey))
            {
                string savedInventoryJson = TER.SaveSystem.SaveAccountScope.GetString(SinkholeController.MinigameInventoryBackupKey, string.Empty);
                if (!string.IsNullOrWhiteSpace(savedInventoryJson))
                {
                    TER.SaveSystem.SaveAccountScope.SetString(SinkholeController.InventoryPersistenceKey, savedInventoryJson);
                }
                TER.SaveSystem.SaveAccountScope.DeleteKey(SinkholeController.MinigameInventoryBackupKey);
            }

            // Set the transition flag to notify Level 0 of the player's return
            GameLiveOrDieManager.ClearRuleIntroSkipFlag();
            GameFlagStore flagStore = GameFlagStore.FindActiveStore();
            if (flagStore != null)
                flagStore.Set("Sinkhole_Cleared");

            PlayerPrefs.SetInt("IsReturningFromMinigame", 1);
            PlayerPrefs.SetInt("Sinkhole_Cleared", 1);
            PlayerPrefs.Save();

            // Restore saved inventory on return without overriding the return spawn position
            LocalSaveSystem.IsLoadingFromSave = true;
            LocalSaveSystem.LoadInventoryOnly = true;

            string sceneToLoad = PlayerPrefs.GetString("ReturnScene", "Level_0");
            GameSceneManager.Load(sceneToLoad);
        }
    }
}
