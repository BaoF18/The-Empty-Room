using System;
using System.Collections.Generic;
using UnityEngine;

namespace TER.Flags
{
    public class GameFlagStore : MonoBehaviour
    {
        public static event Action<string> FlagSet;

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

            if (!flags.Add(flag))
                return;

            FlagSet?.Invoke(flag);
        }

        public void Clear(string flag)
        {
            flags.Remove(flag);
        }
    }
}
