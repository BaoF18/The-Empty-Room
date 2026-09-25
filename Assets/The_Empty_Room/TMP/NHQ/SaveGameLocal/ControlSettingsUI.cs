using TER.Player.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.TDKHOA.UI
{
    public class ControlSettingsUI : MonoBehaviour
    {
        [SerializeField] private Slider sensitivitySlider;
        [SerializeField] private TMP_Text valueLabel;

        private void OnEnable()
        {
            if (sensitivitySlider == null) return;

            sensitivitySlider.minValue = MouseSensitivitySettings.Min;
            sensitivitySlider.maxValue = MouseSensitivitySettings.Max;
            sensitivitySlider.wholeNumbers = true;
            sensitivitySlider.SetValueWithoutNotify(MouseSensitivitySettings.Current);
            sensitivitySlider.onValueChanged.AddListener(OnSensitivityChanged);
            RefreshLabel(MouseSensitivitySettings.Current);
        }

        private void OnDisable()
        {
            if (sensitivitySlider != null)
                sensitivitySlider.onValueChanged.RemoveListener(OnSensitivityChanged);
        }

        private void Update()
        {
            if (sensitivitySlider == null) return;
            if (Mathf.Approximately(sensitivitySlider.value, MouseSensitivitySettings.Current)) return;

            sensitivitySlider.SetValueWithoutNotify(MouseSensitivitySettings.Current);
            RefreshLabel(MouseSensitivitySettings.Current);
        }

        private void OnSensitivityChanged(float value)
        {
            MouseSensitivitySettings.Set(value);
            RefreshLabel(value);
        }

        private void RefreshLabel(float value)
        {
            if (valueLabel != null)
                valueLabel.text = Mathf.RoundToInt(value).ToString();
        }
    }
}
