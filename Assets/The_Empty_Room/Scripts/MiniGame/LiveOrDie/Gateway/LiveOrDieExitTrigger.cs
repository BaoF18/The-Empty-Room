using UnityEngine;
using UnityEngine.SceneManagement;
using TER.Flags;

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
            {
                PlayerPrefs.SetInt("IsReturningFromMinigame", 1);
                PlayerPrefs.Save();
            }

            string sceneToLoad = PlayerPrefs.GetString("ReturnScene", "Level_0");
            SceneManager.LoadScene(sceneToLoad);
        }
    }
}