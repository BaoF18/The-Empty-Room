using System.Collections.Generic;
using TER.Flags;
using TER.Items;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TER.Player.Networking
{
    public class ChestNetworkSync : NetworkBehaviour
    {
        private static readonly HashSet<string> openedChestKeys = new HashSet<string>();
        private static int openedChestSceneHandle = int.MinValue;

        /// <summary>
        /// Clears the static cache of opened chests between multiplayer runs.
        /// </summary>
        public static void ClearOpenedChests()
        {
            openedChestKeys.Clear();
        }

        public void NotifyChestOpened(string unlockFlag, Vector3 chestPos)
        {
            if (!IsSpawned || string.IsNullOrEmpty(unlockFlag))
                return;

            ChestOpenedServerRpc(unlockFlag, chestPos);
        }

        [Rpc(SendTo.Server)]
        private void ChestOpenedServerRpc(FixedString64Bytes unlockFlag, Vector3 chestPos)
        {
            var survival = GetComponent<TER.Player.Survival.PlayerSurvivalState>();
            if (survival != null && !survival.IsAlive)
                return;

            // Reset opened-chest tracking whenever a new floor/scene loads so chests on later floors are never blocked.
            int currentSceneHandle = gameObject.scene.handle;
            if (openedChestSceneHandle != currentSceneHandle)
            {
                openedChestSceneHandle = currentSceneHandle;
                openedChestKeys.Clear();
            }

            if (Vector3.Distance(transform.position, chestPos) > 5.0f)
                return;

            string flag = unlockFlag.ToString();
            string key = ChestKey(flag, chestPos);
            if (openedChestKeys.Contains(key))
                return;

            openedChestKeys.Add(key);

            LootDrop chest = FindChest(flag, chestPos);
            int lootIndex = chest != null ? chest.RollLootIndex() : -1;
            ChestOpenedClientRpc(unlockFlag, chestPos, lootIndex);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void ChestOpenedClientRpc(FixedString64Bytes unlockFlag, Vector3 chestPos, int lootIndex)
        {
            string flag = unlockFlag.ToString();
            LootDrop chest = FindChest(flag, chestPos);
            if (chest != null)
            {
                LockpickInteraction lockpick = chest.GetComponent<LockpickInteraction>();
                if (lockpick != null)
                    lockpick.MarkOpened();

                chest.Release(lootIndex);
            }

            GameFlagStore store = FindLocalFlagStore();
            store?.Set(flag);
        }

        private static GameFlagStore FindLocalFlagStore()
        {
            ChestNetworkSync[] players = FindObjectsByType<ChestNetworkSync>(FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] == null || !players[i].IsOwner)
                    continue;

                GameFlagStore owned = players[i].GetComponent<GameFlagStore>();
                if (owned != null)
                    return owned;
            }

            return GameFlagStore.FindActiveStore();
        }

        private static LootDrop FindChest(string flag, Vector3 chestPos)
        {
            LootDrop[] chests = FindObjectsByType<LootDrop>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            LootDrop best = null;
            float closestDist = 2.5f;

            for (int i = 0; i < chests.Length; i++)
            {
                LootDrop chest = chests[i];
                if (chest == null || chest.RequiredFlag != flag)
                    continue;

                float distance = Vector3.Distance(chest.transform.position, chestPos);
                if (distance < closestDist)
                {
                    closestDist = distance;
                    best = chest;
                }
            }

            return best;
        }

        private static string ChestKey(string flag, Vector3 chestPos)
        {
            int x = Mathf.RoundToInt(chestPos.x * 10f);
            int y = Mathf.RoundToInt(chestPos.y * 10f);
            int z = Mathf.RoundToInt(chestPos.z * 10f);
            return flag + ":" + x + ":" + y + ":" + z;
        }
    }
}
