using System.Collections;
using UnityEngine;
using TER.Items;
using TER.Flags;

public class RewardPlayerLiveOrDie : MonoBehaviour
{
    [Header("Rewards")]
    [Tooltip("Assign the ItemDefinition for Key 3 to award it upon returning.")]
    public ItemDefinition rewardKey3;

    private IEnumerator Start()
    {
        GameFlagStore flagStore = GameFlagStore.FindActiveStore();

        // Validate if the player is actively returning from the minigame transition
        if (flagStore != null && flagStore.Has("IsReturningFromMinigame"))
        {
            // Delay execution to allow the Map Generator to finalize default spawning operations
            yield return new WaitForSeconds(0.5f);

            float x = PlayerPrefs.GetFloat("ReturnPosX");
            float y = PlayerPrefs.GetFloat("ReturnPosY");
            float z = PlayerPrefs.GetFloat("ReturnPosZ");

            // Temporarily disable the CharacterController physics to allow instant teleportation
            CharacterController cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            transform.position = new Vector3(x, y, z);

            if (cc != null) cc.enabled = true;

            // Automatically grant the survival reward key
            if (rewardKey3 != null)
            {
                Inventory inv = GetComponent<Inventory>();
                if (inv != null)
                {
                    inv.Add(rewardKey3);
                    Debug.Log("<color=yellow>REWARD: Key 3 acquired!</color>");
                }
            }

            // Remove the temporary transition flag and engrave the permanent milestone flag
            flagStore.Clear("IsReturningFromMinigame");
            flagStore.Set("Sinkhole_Cleared");
        }
    }
}
