using System.Collections;
using UnityEngine;
using TER.Flags;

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
        }
    }
}