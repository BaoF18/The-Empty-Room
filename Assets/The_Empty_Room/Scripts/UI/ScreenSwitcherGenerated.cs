using System;
using System.Collections.Generic;
using TER.Radar;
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

    private RadarScreenState screenState;

    private void OnEnable()
    {
        MigrateLegacyKeys();
        BindState();
        ApplyCurrent();
    }

    private void OnDisable()
    {
        if (screenState != null)
            screenState.Changed -= ApplyScreen;
        screenState = null;
    }

    private void OnValidate()
    {
        MigrateLegacyKeys();
    }

    private void BindState()
    {
        RadarScreenState found = GetComponentInParent<RadarScreenState>();
        if (found == screenState)
            return;

        if (screenState != null)
            screenState.Changed -= ApplyScreen;

        screenState = found;
        if (screenState != null)
            screenState.Changed += ApplyScreen;
    }

    private void ApplyCurrent()
    {
        if (screenState == null)
            return;

        ApplyScreen(screenState.Current);
    }

    private void ApplyScreen(RadarScreen screen)
    {
        if (screenMappings == null)
            return;

        Key wanted = KeyFor(screen);
        for (int i = 0; i < screenMappings.Count; i++)
        {
            ScreenMapping mapping = screenMappings[i];
            if (ResolveKey(mapping) != wanted)
                continue;

            ExecuteScreenSwitch(mapping);
            return;
        }
    }

    private static Key KeyFor(RadarScreen screen)
    {
        switch (screen)
        {
            case RadarScreen.Distance:
                return Key.Digit0;
            case RadarScreen.Map:
                return Key.Digit9;
            default:
                return Key.Tab;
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
