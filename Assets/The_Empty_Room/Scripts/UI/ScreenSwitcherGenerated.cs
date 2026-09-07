using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

public class MultiScreenSwitcher : MonoBehaviour
{
    [Serializable]
    public struct ScreenMapping
    {
        [Tooltip("Keyboard key that triggers this mapping.")]
        public Key key;

        [HideInInspector]
        [FormerlySerializedAs("keyBinding")]
        public string keyBinding;

        public List<GameObject> panelsToEnable;

        public List<GameObject> panelsToDisable;

        public bool requireHeldRadar;

        public string requiredItemId;
    }

    public List<ScreenMapping> screenMappings = new List<ScreenMapping>();

    private void OnEnable()
    {
        MigrateLegacyKeys();
    }

    private void OnValidate()
    {
        MigrateLegacyKeys();
    }

    private void Update()
    {
        if (screenMappings == null)
            return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            for (int i = 0; i < screenMappings.Count; i++)
            {
                ScreenMapping mapping = screenMappings[i];
                Key key = ResolveKey(mapping);
                if (key == Key.None)
                    continue;

                if (!keyboard[key].wasPressedThisFrame)
                    continue;

                if (mapping.requireHeldRadar &&
                    !TER.Radar.RadarHoldGate.IsHoldingRadar(mapping.requiredItemId))
                {
                    Debug.Log("Radar locked: hold the radar device to open this screen.");
                    break;
                }

                ExecuteScreenSwitch(mapping);
                break;
            }
        }

        for (int i = 0; i < screenMappings.Count; i++)
        {
            ScreenMapping mapping = screenMappings[i];
            if (!mapping.requireHeldRadar)
                continue;

            if (TER.Radar.RadarHoldGate.IsHoldingRadar(mapping.requiredItemId))
                continue;

            if (mapping.panelsToEnable == null)
                continue;

            for (int p = 0; p < mapping.panelsToEnable.Count; p++)
            {
                GameObject panel = mapping.panelsToEnable[p];
                if (panel != null && panel.activeSelf)
                    panel.SetActive(false);
            }
        }
    }

    private void ExecuteScreenSwitch(ScreenMapping mapping)
    {
        if (mapping.panelsToDisable != null)
        {
            foreach (var panel in mapping.panelsToDisable)
            {
                if (panel != null)
                    panel.SetActive(false);
            }
        }

        if (mapping.panelsToEnable != null)
        {
            foreach (var panel in mapping.panelsToEnable)
            {
                if (panel != null)
                    panel.SetActive(true);
            }
        }
    }

    private void MigrateLegacyKeys()
    {
        if (screenMappings == null)
            return;

        for (int i = 0; i < screenMappings.Count; i++)
        {
            ScreenMapping mapping = screenMappings[i];
            if (mapping.key != Key.None)
                continue;

            Key parsed = ParseLegacyKey(mapping.keyBinding);
            if (parsed == Key.None)
                continue;

            mapping.key = parsed;
            screenMappings[i] = mapping;
        }
    }

    private static Key ResolveKey(ScreenMapping mapping)
    {
        if (mapping.key != Key.None)
            return mapping.key;

        return ParseLegacyKey(mapping.keyBinding);
    }

    private static Key ParseLegacyKey(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return Key.None;

        string trimmed = raw.Trim();
        if (trimmed.Length == 1 && char.IsDigit(trimmed[0]))
        {
            int digit = trimmed[0] - '0';
            return digit == 0 ? Key.Digit0 : Key.Digit1 + (digit - 1);
        }

        if (Enum.TryParse(trimmed, true, out Key parsed))
            return parsed;

        return Key.None;
    }
}
