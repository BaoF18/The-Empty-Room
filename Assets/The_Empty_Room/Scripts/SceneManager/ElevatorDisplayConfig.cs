using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Shared ScriptableObject holding the single source of truth for elevator cabin LED styling,
/// layout, text formatting, travel routes (Exit elevators), and arrival labels (Enter elevators).
/// </summary>
[CreateAssetMenu(fileName = "ElevatorDisplayConfig", menuName = "TER/Elevator/Elevator Display Config")]
public sealed class ElevatorDisplayConfig : ScriptableObject
{
    [Serializable]
    public class TravelRouteConfig
    {
        [Tooltip("Text shown on the overhead LED above the door (e.g. 'LEVEL 29 -> 0').")]
        public string headerText = "MOVING DOWN";

        [Tooltip("Direction label shown on the first line of the side panel (e.g. 'DOWN', 'UP').")]
        public string directionLabel = "DOWN";

        [Tooltip("Starting floor number when the elevator departs.")]
        public int startFloor = 10;

        [Tooltip("Ending floor number when the ride completes.")]
        public int endFloor = 0;

        [Tooltip("When true, positive floor numbers use negativeFloorPrefix (e.g. 'FL -04').")]
        public bool useNegativeSign = false;
    }

    [Serializable]
    public class SceneTravelRoute : TravelRouteConfig
    {
        [Tooltip("Case-insensitive substring matched against targetSceneName. Place more specific names first (e.g. 'DUNGTHEHOLE 1' before 'DUNGTHEHOLE').")]
        public string targetSceneMatch;
    }

    [Serializable]
    public class SceneArrivalLabel
    {
        [Tooltip("Case-insensitive substring matched against the active scene name when arriving. Place more specific names first.")]
        public string sceneNameMatch;

        [Tooltip("Label displayed on arrival (e.g. 'LEVEL 0', 'LEVEL 4').")]
        public string label = "LEVEL 0";
    }

    [Serializable]
    public struct DisplaySlotSettings
    {
        public bool enabled;
        public Vector3 localPosition;
        public Vector3 localEulerAngles;
        public Vector3 localScale;
        public Vector2 boxSize;
        public float fontSize;
        public float lineSpacing;
    }

    /// <summary>
    /// Raised in the editor when values change so active cabin displays update live.
    /// </summary>
    public event Action Changed;

    [Header("Font & Visual Style")]
    public TMP_FontAsset ledFont;
    public Color textColor = new Color(1f, 0.96f, 0.88f, 1f);
    [Min(0.05f)]
    public float updateInterval = 0.25f;

    [Header("Overhead LED Layout (Above Door)")]
    public DisplaySlotSettings overheadLayout = new DisplaySlotSettings
    {
        enabled = true,
        localPosition = new Vector3(0.005f, 2.34f, -0.884f),
        localEulerAngles = new Vector3(0f, 180f, 0f),
        localScale = new Vector3(0.055f, 0.055f, 0.055f),
        boxSize = new Vector2(24f, 5f),
        fontSize = 18f,
        lineSpacing = 0f
    };

    [Header("Control Panel LED Layout (Beside Door)")]
    public DisplaySlotSettings panelLayout = new DisplaySlotSettings
    {
        enabled = true,
        localPosition = new Vector3(-0.72f, 1.40f, -0.884f),
        localEulerAngles = new Vector3(0f, 180f, 0f),
        localScale = new Vector3(0.025f, 0.025f, 0.025f),
        boxSize = new Vector2(18f, 12f),
        fontSize = 16f,
        lineSpacing = 8f
    };

    [Header("Text Formatting")]
    [Tooltip("Prefix before normal floor numbers (e.g. 'FL ' -> 'FL 29').")]
    public string floorPrefix = "FL ";
    [Tooltip("Prefix before negative/basement floor numbers (e.g. 'FL -' -> 'FL -04').")]
    public string negativeFloorPrefix = "FL -";
    [Tooltip("Numeric format passed to int.ToString(...) (e.g. '00' -> '04', '0' -> '4').")]
    public string floorNumberFormat = "00";
    [Tooltip("Header line displayed above the level label on the side panel when arriving.")]
    public string arrivedTitle = "ARRIVED";
    [Tooltip("Placeholder displayed on the side panel when the animated dot frame is empty.")]
    public string idleDotsText = "---";

    [Header("Exit Elevators — Travel Routes (Matched by Target Scene Name)")]
    public List<SceneTravelRoute> travelRoutes = new List<SceneTravelRoute>
    {
        new SceneTravelRoute
        {
            targetSceneMatch = "DUNGTHEHOLE 1",
            headerText = "LEVEL 0 -> 4",
            directionLabel = "DOWN",
            startFloor = 0,
            endFloor = 4,
            useNegativeSign = true
        },
        new SceneTravelRoute
        {
            targetSceneMatch = "DUNGTHEHOLE",
            headerText = "LEVEL 29 -> 0",
            directionLabel = "DOWN",
            startFloor = 29,
            endFloor = 0,
            useNegativeSign = false
        },
        new SceneTravelRoute
        {
            targetSceneMatch = "CharSelect",
            headerText = "LEVEL 4 -> EXIT",
            directionLabel = "UP",
            startFloor = 4,
            endFloor = 0,
            useNegativeSign = false
        },
        new SceneTravelRoute
        {
            targetSceneMatch = "Menu",
            headerText = "LEVEL 4 -> EXIT",
            directionLabel = "UP",
            startFloor = 4,
            endFloor = 0,
            useNegativeSign = false
        }
    };

    [Header("Enter Elevators — Arrival Labels (Matched by Current Scene Name)")]
    public List<SceneArrivalLabel> arrivalLabels = new List<SceneArrivalLabel>
    {
        new SceneArrivalLabel { sceneNameMatch = "DUNGTHEHOLE 1", label = "LEVEL 4" },
        new SceneArrivalLabel { sceneNameMatch = "DUNGTHEHOLE", label = "LEVEL 0" },
        new SceneArrivalLabel { sceneNameMatch = "Level_29", label = "LEVEL 29" }
    };

    [Header("Fallback Defaults")]
    public TravelRouteConfig fallbackTravelRoute = new TravelRouteConfig
    {
        headerText = "MOVING DOWN",
        directionLabel = "DOWN",
        startFloor = 10,
        endFloor = 0,
        useNegativeSign = false
    };
    public string fallbackArrivalLabel = "ARRIVED";

    public TravelRouteConfig ResolveTravelRoute(string targetSceneName)
    {
        if (!string.IsNullOrEmpty(targetSceneName) && travelRoutes != null)
        {
            for (int i = 0; i < travelRoutes.Count; i++)
            {
                SceneTravelRoute candidate = travelRoutes[i];
                if (candidate == null || string.IsNullOrWhiteSpace(candidate.targetSceneMatch))
                    continue;

                if (targetSceneName.IndexOf(candidate.targetSceneMatch.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                    return candidate;
            }
        }

        return fallbackTravelRoute ?? new TravelRouteConfig();
    }

    public string ResolveArrivalLabel(string currentSceneName)
    {
        if (!string.IsNullOrEmpty(currentSceneName) && arrivalLabels != null)
        {
            for (int i = 0; i < arrivalLabels.Count; i++)
            {
                SceneArrivalLabel candidate = arrivalLabels[i];
                if (candidate == null || string.IsNullOrWhiteSpace(candidate.sceneNameMatch))
                    continue;

                if (currentSceneName.IndexOf(candidate.sceneNameMatch.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                    return string.IsNullOrWhiteSpace(candidate.label) ? fallbackArrivalLabel : candidate.label.Trim();
            }
        }

        return string.IsNullOrWhiteSpace(fallbackArrivalLabel) ? "ARRIVED" : fallbackArrivalLabel.Trim();
    }

    public string FormatFloor(int floor, bool useNegativeSign)
    {
        string format = string.IsNullOrEmpty(floorNumberFormat) ? "00" : floorNumberFormat;
        string numeric;
        try
        {
            numeric = Mathf.Abs(floor).ToString(format);
        }
        catch (FormatException)
        {
            numeric = Mathf.Abs(floor).ToString("00");
        }

        if (floor < 0 || (useNegativeSign && floor > 0))
            return (negativeFloorPrefix ?? "FL -") + numeric;

        return (floorPrefix ?? "FL ") + numeric;
    }

    private void OnValidate()
    {
        Changed?.Invoke();
    }
}
