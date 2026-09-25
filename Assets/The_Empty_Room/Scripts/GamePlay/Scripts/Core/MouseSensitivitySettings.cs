using UnityEngine;

namespace TER.Player.Core
{
    public static class MouseSensitivitySettings
    {
        public const string PrefsKey = "MouseSensitivity";
        public const float Min = 1f;
        public const float Max = 50f;
        public const float DefaultValue = 10f;

        private static float current = -1f;

        public static float Current
        {
            get
            {
                if (current < 0f)
                    current = Mathf.Clamp(PlayerPrefs.GetFloat(PrefsKey, DefaultValue), Min, Max);
                return current;
            }
        }

        public static void Set(float value)
        {
            current = Mathf.Clamp(value, Min, Max);
            PlayerPrefs.SetFloat(PrefsKey, current);
            PlayerPrefs.Save();
        }
    }
}
