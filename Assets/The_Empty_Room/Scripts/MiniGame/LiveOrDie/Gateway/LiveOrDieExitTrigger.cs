using UnityEngine;
using TER.Flags;
using TER.TDKHOA.SaveSystem;

public class LiveOrDieExitTrigger : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            Debug.Log("<color=green>MINIGAME CLEARED: Returning to the original world...</color>");

            // Set the transition flag to notify Level 0 of the player's return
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
