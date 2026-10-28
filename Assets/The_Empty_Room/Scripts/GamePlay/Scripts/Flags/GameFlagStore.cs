using System;
using System.Collections.Generic;
using UnityEngine;

namespace TER.Flags
{
    public class GameFlagStore : MonoBehaviour
    {
        public static event Action<string> FlagSet;
        public static event Action<string> FlagCleared;

        private readonly HashSet<string> flags = new HashSet<string>();

        public IReadOnlyCollection<string> Flags => flags;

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
            if (string.IsNullOrEmpty(flag))
                return;

            if (flags.Remove(flag))
                FlagCleared?.Invoke(flag);
        }

        public static GameFlagStore FindActiveStore(GameFlagStore cached = null)
        {
            if (cached != null)
                return cached;

            return FindFirstObjectByType<GameFlagStore>();
        }
    }
}
