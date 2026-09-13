using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [System.Serializable]
    public struct VolumeSetting
    {
        public AudioType type;
        [Range(0f, 1f)] public float volume;
    }

    [Header("Volume Configuration")]
    [SerializeField]
    private List<VolumeSetting> defaultVolumes = new List<VolumeSetting>
    {
        new VolumeSetting { type = AudioType.Master, volume = 1.0f },
        new VolumeSetting { type = AudioType.BGM, volume = 0.8f },
        new VolumeSetting { type = AudioType.SFX, volume = 1.0f },
        new VolumeSetting { type = AudioType.UI, volume = 1.0f },
        new VolumeSetting { type = AudioType.Ambient, volume = 0.7f },
        new VolumeSetting { type = AudioType.Voice, volume = 1.0f }
    };

    // Dictionary để tra cứu nhanh Volume theo AudioType
    private Dictionary<AudioType, float> volumeDict = new Dictionary<AudioType, float>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        InitVolumes();
    }

    private void InitVolumes()
    {
        foreach (var setting in defaultVolumes)
        {
            float savedVol = PlayerPrefs.GetFloat("Vol_" + setting.type.ToString(), setting.volume);
            volumeDict[setting.type] = savedVol;
        }
    }

    // =========================================================
    // HÀM LẤY ÂM LƯỢNG TỔNG HỢP (Master Volume * Channel Volume)
    // =========================================================
    public float GetFinalVolume(AudioType type)
    {
        float master = volumeDict.ContainsKey(AudioType.Master) ? volumeDict[AudioType.Master] : 1f;
        float channel = volumeDict.ContainsKey(type) ? volumeDict[type] : 1f;

        return master * channel;
    }

    // =========================================================
    // CẬP NHẬT VOLUME TỪ MENU SETTINGS
    // =========================================================
    public void SetVolume(AudioType type, float value)
    {
        value = Mathf.Clamp01(value);
        volumeDict[type] = value;
        PlayerPrefs.SetFloat("Vol_" + type.ToString(), value);
        PlayerPrefs.Save();
    }

    public float GetVolume(AudioType type)
    {
        return volumeDict.ContainsKey(type) ? volumeDict[type] : 1f;
    }
}