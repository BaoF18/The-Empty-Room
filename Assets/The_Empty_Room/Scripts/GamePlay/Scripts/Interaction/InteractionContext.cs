using TER.Flags;
using TER.Items;
using UnityEngine;

namespace TER.Interaction
{
    public class InteractionContext
    {
        public GameObject Player { get; }
        public Inventory Inventory { get; }
        public GameFlagStore Flags { get; }

        public InteractionContext(
            GameObject player,
            Inventory inventory,
            GameFlagStore flags)
        {
            Player = player;
            Inventory = inventory;
            Flags = flags;
        }
    }
}
