using System.Collections.Generic;
using UnityEngine;

namespace TER.Puzzles.Pouring
{
    [CreateAssetMenu(
        fileName = "PouringPuzzleDefinition",
        menuName = "TER/Puzzles/Pouring Puzzle Definition")]
    public class PouringPuzzleDefinition : ScriptableObject
    {
        public string Id = "pour_default";
        public string DisplayName = "Bơm nước";
        public string UnlockFlag = "pour_done";

        public PouringVesselConfig[] Vessels =
        {
            new PouringVesselConfig { Id = "A", DisplayName = "Bình 8", Capacity = 8, StartAmount = 8 },
            new PouringVesselConfig { Id = "B", DisplayName = "Bình 5", Capacity = 5, StartAmount = 0 },
            new PouringVesselConfig { Id = "C", DisplayName = "Bình 3", Capacity = 3, StartAmount = 0 }
        };

        public PouringWinRule[] WinRules =
        {
            new PouringWinRule { VesselId = "A", Amount = 4 },
            new PouringWinRule { VesselId = "B", Amount = 4 }
        };

        public PouringVesselConfig GetVessel(string id)
        {
            if (Vessels == null || string.IsNullOrEmpty(id))
                return null;

            for (int i = 0; i < Vessels.Length; i++)
            {
                if (Vessels[i] != null && Vessels[i].Id == id)
                    return Vessels[i];
            }

            return null;
        }

        public int GetCapacity(string id)
        {
            PouringVesselConfig vessel = GetVessel(id);
            return vessel != null ? vessel.Capacity : 0;
        }

        public int GetStartAmount(string id)
        {
            PouringVesselConfig vessel = GetVessel(id);
            return vessel != null ? vessel.StartAmount : 0;
        }

        public string GetDisplayName(string id)
        {
            PouringVesselConfig vessel = GetVessel(id);
            if (vessel == null)
                return id;

            return string.IsNullOrEmpty(vessel.DisplayName) ? id : vessel.DisplayName;
        }

        public List<string> GetOtherIds(string fromId)
        {
            List<string> others = new List<string>();
            if (Vessels == null)
                return others;

            for (int i = 0; i < Vessels.Length; i++)
            {
                PouringVesselConfig vessel = Vessels[i];
                if (vessel == null || string.IsNullOrEmpty(vessel.Id))
                    continue;

                if (vessel.Id == fromId)
                    continue;

                others.Add(vessel.Id);
            }

            return others;
        }
    }
}
