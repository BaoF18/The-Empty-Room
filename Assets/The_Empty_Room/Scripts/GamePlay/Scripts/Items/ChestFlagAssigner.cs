using System.Collections.Generic;
using UnityEngine;

namespace TER.Items
{
    public static class ChestFlagAssigner
    {
        public static void AssignUniqueFlags()
        {
            LootDrop[] drops = Object.FindObjectsByType<LootDrop>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var chests = new List<ChestPair>();
            var flagCounts = new Dictionary<string, int>();

            for (int i = 0; i < drops.Length; i++)
            {
                LootDrop drop = drops[i];
                if (drop == null || string.IsNullOrEmpty(drop.RequiredFlag))
                    continue;

                LockpickInteraction lockpick = drop.GetComponent<LockpickInteraction>();
                if (lockpick == null)
                    lockpick = drop.GetComponentInParent<LockpickInteraction>();
                if (lockpick == null)
                    lockpick = drop.GetComponentInChildren<LockpickInteraction>();
                if (lockpick == null)
                    continue;

                chests.Add(new ChestPair(drop, lockpick));
                string flag = drop.RequiredFlag;
                flagCounts.TryGetValue(flag, out int count);
                flagCounts[flag] = count + 1;
            }

            for (int i = 0; i < chests.Count; i++)
            {
                ChestPair chest = chests[i];
                if (!flagCounts.TryGetValue(chest.Drop.RequiredFlag, out int count) || count <= 1)
                    continue;

                Vector3 position = chest.Drop.transform.position;
                string uniqueFlag =
                    "chest_" + Mathf.RoundToInt(position.x * 10f) +
                    "_" + Mathf.RoundToInt(position.y * 10f) +
                    "_" + Mathf.RoundToInt(position.z * 10f);

                chest.Drop.SetRequiredFlag(uniqueFlag);
                chest.Lockpick.SetUnlockFlag(uniqueFlag);
            }
        }

        private readonly struct ChestPair
        {
            public ChestPair(LootDrop drop, LockpickInteraction lockpick)
            {
                Drop = drop;
                Lockpick = lockpick;
            }

            public LootDrop Drop { get; }
            public LockpickInteraction Lockpick { get; }
        }
    }
}
