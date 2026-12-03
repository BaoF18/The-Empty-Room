using UnityEngine;
using UnityEngine.UI; 

namespace TER.TDKHOA.UI.Settings
{
    public class AudioSettingsUI : MonoBehaviour
    {
        [Header("Gắn các thanh Slider UI vào đây")]
        [SerializeField] private Slider masterSlider;
        [SerializeField] private Slider bgmSlider;
        [SerializeField] private Slider sfxSlider;
        [SerializeField] private Slider ambientSlider;
        [SerializeField] private Slider voiceSlider;

        private bool slidersInitialized;

        private void Start()
        {
            InitializeSlidersIfNeeded();
            SyncSlidersFromAudioManager();
        }

        private void OnEnable()
        {
            // Keep sliders synchronized with saved AudioManager volumes whenever the Audio panel reopens.
            if (slidersInitialized)
            {
                SyncSlidersFromAudioManager();
            }
        }

        private void InitializeSlidersIfNeeded()
        {
            if (slidersInitialized) return;

            if (AudioManager.Instance == null)
            {
                Debug.LogWarning("[AudioSettingsUI] Không tìm thấy AudioManager! Hãy chắc chắn bạn đã đi từ màn hình có AudioManager.");
                return;
            }

            InitializeSlider(masterSlider, AudioType.Master);
            InitializeSlider(bgmSlider, AudioType.BGM);
            InitializeSlider(sfxSlider, AudioType.SFX);
            InitializeSlider(ambientSlider, AudioType.Ambient);
            InitializeSlider(voiceSlider, AudioType.Voice);
            slidersInitialized = true;
        }

        private void SyncSlidersFromAudioManager()
        {
            if (AudioManager.Instance == null) return;

            masterSlider?.SetValueWithoutNotify(AudioManager.Instance.GetVolume(AudioType.Master));
            bgmSlider?.SetValueWithoutNotify(AudioManager.Instance.GetVolume(AudioType.BGM));
            sfxSlider?.SetValueWithoutNotify(AudioManager.Instance.GetVolume(AudioType.SFX));
            ambientSlider?.SetValueWithoutNotify(AudioManager.Instance.GetVolume(AudioType.Ambient));
            voiceSlider?.SetValueWithoutNotify(AudioManager.Instance.GetVolume(AudioType.Voice));
        }

        private void InitializeSlider(Slider slider, AudioType type)
        {
            if (slider == null) return;

            slider.SetValueWithoutNotify(AudioManager.Instance.GetVolume(type));

            slider.onValueChanged.AddListener((val) =>
            {
                AudioManager.Instance.SetVolume(type, val);
            });
        }

        private void OnDestroy()
        {
            // [CHUẨN AAA]: Khi panel UI này bị xóa hoặc tắt đi, phải tháo hết tai nghe ra để chống rò rỉ bộ nhớ (Memory Leak)
            if (masterSlider != null) masterSlider.onValueChanged.RemoveAllListeners();
            if (bgmSlider != null) bgmSlider.onValueChanged.RemoveAllListeners();
            if (sfxSlider != null) sfxSlider.onValueChanged.RemoveAllListeners();
            if (ambientSlider != null) ambientSlider.onValueChanged.RemoveAllListeners();
            if (voiceSlider != null) voiceSlider.onValueChanged.RemoveAllListeners();
        }
    }
}