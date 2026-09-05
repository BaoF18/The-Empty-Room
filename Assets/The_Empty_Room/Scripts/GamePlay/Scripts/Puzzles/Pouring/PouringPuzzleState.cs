using System.Collections.Generic;

namespace TER.Puzzles.Pouring
{
    public class PouringPuzzleState
    {
        private readonly Dictionary<string, int> amounts = new Dictionary<string, int>();

        public IReadOnlyDictionary<string, int> Amounts => amounts;

        public void ResetFrom(PouringPuzzleDefinition definition)
        {
            amounts.Clear();
            if (definition == null || definition.Vessels == null)
                return;

            for (int i = 0; i < definition.Vessels.Length; i++)
            {
                PouringVesselConfig vessel = definition.Vessels[i];
                if (vessel == null || string.IsNullOrEmpty(vessel.Id))
                    continue;

                int start = vessel.StartAmount;
                if (start < 0)
                    start = 0;
                if (start > vessel.Capacity)
                    start = vessel.Capacity;

                amounts[vessel.Id] = start;
            }
        }

        public int GetAmount(string id)
        {
            if (string.IsNullOrEmpty(id) || !amounts.TryGetValue(id, out int amount))
                return 0;

            return amount;
        }

        public int GetFreeSpace(PouringPuzzleDefinition definition, string id)
        {
            if (definition == null)
                return 0;

            int capacity = definition.GetCapacity(id);
            int amount = GetAmount(id);
            int free = capacity - amount;
            return free < 0 ? 0 : free;
        }

        public bool CanPump(PouringPuzzleDefinition definition, string fromId, string toId)
        {
            if (definition == null || fromId == toId)
                return false;

            if (definition.GetVessel(fromId) == null || definition.GetVessel(toId) == null)
                return false;

            return GetAmount(fromId) > 0 && GetFreeSpace(definition, toId) > 0;
        }

        public int Pump(PouringPuzzleDefinition definition, string fromId, string toId)
        {
            if (!CanPump(definition, fromId, toId))
                return 0;

            int pour = GetAmount(fromId);
            int free = GetFreeSpace(definition, toId);
            if (pour > free)
                pour = free;

            amounts[fromId] = GetAmount(fromId) - pour;
            amounts[toId] = GetAmount(toId) + pour;
            return pour;
        }

        public bool IsWin(PouringPuzzleDefinition definition)
        {
            if (definition == null || definition.WinRules == null || definition.WinRules.Length == 0)
                return false;

            for (int i = 0; i < definition.WinRules.Length; i++)
            {
                PouringWinRule rule = definition.WinRules[i];
                if (rule == null || string.IsNullOrEmpty(rule.VesselId))
                    return false;

                if (GetAmount(rule.VesselId) != rule.Amount)
                    return false;
            }

            return true;
        }
    }
}
