using System.Collections.Generic;
using UnityEngine;

namespace TER.Flags
{
    public class GameFlagStore : MonoBehaviour
    {
        private readonly HashSet<string> flags = new HashSet<string>();

        public bool Has(string flag)
        {
            if (string.IsNullOrEmpty(flag))
                return false;

            return flags.Contains(flag);
        }

        public void Set(string flag)
        {
            if (string.IsNullOrEmpty(flag))
                return;

            flags.Add(flag);
        }

        public void Clear(string flag)
        {
            flags.Remove(flag);
        }
    }
}
