using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TER.Cheats
{
    public static class CheatCodes
    {
        const int BufferLimit = 32;

        static readonly List<Registration> entries = new List<Registration>();
        static readonly List<Registration> matched = new List<Registration>();
        static CheatCodeRunner runner;
        static string buffer = string.Empty;

        public static IDisposable Register(string code, Action matched)
        {
            string normalized = Normalize(code);
            if (normalized == null || matched == null)
                return Registration.Empty;

            Registration entry = new Registration(normalized, matched);
            entries.Add(entry);
            EnsureRunner();
            return entry;
        }

        public static void Poll()
        {
            if (entries.Count == 0)
                return;

            if (TypingInField())
                return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            for (Key key = Key.A; key <= Key.Z; key++)
            {
                if (keyboard[key].wasPressedThisFrame)
                    Push((char)('a' + (key - Key.A)));
            }

            for (Key key = Key.Digit1; key <= Key.Digit9; key++)
            {
                if (keyboard[key].wasPressedThisFrame)
                    Push((char)('1' + (key - Key.Digit1)));
            }

            if (keyboard[Key.Digit0].wasPressedThisFrame)
                Push('0');
        }

        static void Push(char symbol)
        {
            buffer += symbol;
            if (buffer.Length > BufferLimit)
                buffer = buffer.Substring(buffer.Length - BufferLimit);

            int best = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                Registration entry = entries[i];
                if (entry.Code.Length > best && buffer.EndsWith(entry.Code, StringComparison.Ordinal))
                    best = entry.Code.Length;
            }

            if (best == 0)
                return;

            matched.Clear();
            for (int i = 0; i < entries.Count; i++)
            {
                Registration entry = entries[i];
                if (entry.Code.Length == best && buffer.EndsWith(entry.Code, StringComparison.Ordinal))
                    matched.Add(entry);
            }

            buffer = string.Empty;
            for (int i = 0; i < matched.Count; i++)
                matched[i].Invoke();
        }

        static bool TypingInField()
        {
            EventSystem system = EventSystem.current;
            if (system == null || system.currentSelectedGameObject == null)
                return false;

            GameObject selected = system.currentSelectedGameObject;
            return selected.GetComponent<InputField>() != null
                || selected.GetComponent<TMPro.TMP_InputField>() != null;
        }

        static string Normalize(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return null;

            string trimmed = code.Trim().ToLowerInvariant();
            for (int i = 0; i < trimmed.Length; i++)
            {
                char symbol = trimmed[i];
                bool letter = symbol >= 'a' && symbol <= 'z';
                bool digit = symbol >= '0' && symbol <= '9';
                if (!letter && !digit)
                    return null;
            }

            return trimmed.Length == 0 ? null : trimmed;
        }

        static void EnsureRunner()
        {
            if (runner != null)
                return;

            GameObject host = new GameObject(nameof(CheatCodeRunner));
            host.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(host);
            runner = host.AddComponent<CheatCodeRunner>();
        }

        static void Remove(Registration entry)
        {
            entries.Remove(entry);
            if (entries.Count == 0)
                buffer = string.Empty;
        }

        sealed class Registration : IDisposable
        {
            public static readonly IDisposable Empty = new Registration(string.Empty, null);

            public readonly string Code;
            readonly Action callback;
            bool alive;

            public Registration(string code, Action callback)
            {
                Code = code;
                this.callback = callback;
                alive = callback != null;
            }

            public void Invoke()
            {
                if (alive)
                    callback();
            }

            public void Dispose()
            {
                if (!alive)
                    return;

                alive = false;
                Remove(this);
            }
        }

        sealed class CheatCodeRunner : MonoBehaviour
        {
            void Update()
            {
                Poll();
            }
        }
    }
}
