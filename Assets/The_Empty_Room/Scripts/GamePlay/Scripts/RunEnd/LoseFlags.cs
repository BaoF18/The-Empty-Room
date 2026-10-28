using System.Collections.Generic;
using TER.Flags;
using UnityEngine;

namespace TER.RunEnd
{
    public static class LoseFlags
    {
        public static void ClearFromPlayer()
        {
            HashSet<string> ids = new HashSet<string>();
            SignalRunEndTrigger[] triggers = Object.FindObjectsByType<SignalRunEndTrigger>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            for (int i = 0; i < triggers.Length; i++)
            {
                if (triggers[i] != null)
                    triggers[i].CollectSignalIds(ids);
            }

            if (ids.Count == 0)
                return;

            GameObject[] players = GameObject.FindGameObjectsWithTag("Player");
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] == null)
                    continue;

                GameFlagStore store = players[i].GetComponent<GameFlagStore>();
                if (store == null)
                    continue;

                foreach (string id in ids)
                    store.Clear(id);
            }
        }
    }
}
