using System;
using UnityEngine;

public class AudioGameSettingsManager : MonoBehaviour
{
    public static AudioGameSettingsManager Instance { get; private set; }

    // Event Trigger báo tín hiệu khi Settings âm thanh được lưu/thay đổi
    public static event Action OnAudioSettingsChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    // =========================================================
    // HÀM NÀY SẼ ĐƯỢC GỌI KHI NGƯỜI CHƠI NHẤN NÚT "SAVE" TRÊN UI
    // =========================================================
    public void SaveAudioSettings(AudioType type, float newVolume)
    {
        // 1. Lưu volume mới vào AudioManager
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.SetVolume(type, newVolume);
        }

        // 2. Kích hoạt Trigger thông báo cho tất cả Ambient / SFX đang chạy cập nhật Volume
        OnAudioSettingsChanged?.Invoke();

        Debug.Log("[GameSettingsManager] Đã lưu Settings và phát Event cập nhật Volume!");
    }
}