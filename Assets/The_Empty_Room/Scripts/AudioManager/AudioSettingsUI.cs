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

        private void Start()
        {
            // Kiểm tra xem trái tim AudioManager đã đập chưa
            if (AudioManager.Instance == null)
            {
                Debug.LogWarning("[AudioSettingsUI] Không tìm thấy AudioManager! Hãy chắc chắn bạn đã đi từ màn hình có AudioManager.");
                return;
            }

            // 1. Cập nhật vị trí thanh kéo khớp với Data đã lưu trong máy
            // 2. Móc nối sự kiện kéo Slider -> Gửi lệnh sang AudioManager
            InitializeSlider(masterSlider, AudioType.Master);
            InitializeSlider(bgmSlider, AudioType.BGM);
            InitializeSlider(sfxSlider, AudioType.SFX);
            InitializeSlider(ambientSlider, AudioType.Ambient);
            InitializeSlider(voiceSlider, AudioType.Voice);
        }

        private void InitializeSlider(Slider slider, AudioType type)
        {
            if (slider == null) return;

            // Set giá trị Value của Slider bằng với Volume đang lưu
            slider.value = AudioManager.Instance.GetVolume(type);

            // Gắn "Tai nghe": Mỗi lần ông kéo chuột làm thay đổi số, nó sẽ bắn hàm SetVolume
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