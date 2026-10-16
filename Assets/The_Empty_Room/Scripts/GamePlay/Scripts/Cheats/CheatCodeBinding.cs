using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace TER.Cheats
{
    public class CheatCodeBinding : MonoBehaviour
    {
        [Serializable]
        public class Entry
        {
            [Tooltip("Chuỗi chữ và số, không dấu cách. Ví dụ win.")]
            public string code;
            public UnityEvent matched;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        readonly List<IDisposable> active = new List<IDisposable>();

        void OnEnable()
        {
            if (entries == null)
                return;

            for (int i = 0; i < entries.Length; i++)
            {
                Entry entry = entries[i];
                if (entry == null || entry.matched == null)
                    continue;

                UnityEvent callback = entry.matched;
                active.Add(CheatCodes.Register(entry.code, callback.Invoke));
            }
        }

        void OnDisable()
        {
            for (int i = 0; i < active.Count; i++)
                active[i].Dispose();

            active.Clear();
        }
    }
}
