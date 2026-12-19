using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    public static event Action OnVolumeChanged;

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

    // [TÍNH NĂNG MỚI]: HỆ THỐNG POOLING CHO SFX (CHỐNG GIẬT LAG)
    [Header("SFX Pooling (Chuẩn AAA)")]
    [Tooltip("Kéo Prefab AudioSource dùng để phát SFX vào đây")]
    [SerializeField] private GameObject sfxPrefab;
    [Tooltip("Số lượng loa tạo sẵn lúc mới vào game")]
    [SerializeField] private int initialPoolSize = 20;

    private struct ManagedSourceEntry
    {
        public AudioType type;
        public float baseVolume;
    }

    private static readonly Dictionary<AudioSource, ManagedSourceEntry> managedSources =
        new Dictionary<AudioSource, ManagedSourceEntry>();
    private static readonly List<AudioSource> staleManagedSources = new List<AudioSource>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetManagedAudioState()
    {
        managedSources.Clear();
        staleManagedSources.Clear();
    }

    private Queue<AudioSource> sfxPool = new Queue<AudioSource>();
    private AudioSource currentVoiceSource;
    private Coroutine currentVoiceCoroutine;
    private BGMPlaylistController bgmController;

    /// <summary>
    /// Persistent background music playlist controller attached to this AudioManager instance.
    /// </summary>
    public BGMPlaylistController BGM
    {
        get
        {
            if (bgmController == null)
            {
                bgmController = GetComponent<BGMPlaylistController>();
                if (bgmController == null)
                    bgmController = gameObject.AddComponent<BGMPlaylistController>();
            }
            return bgmController;
        }
    }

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
        InitializeSFXPool();
    }

    private void InitVolumes()
    {
        foreach (var setting in defaultVolumes)
        {
            float savedVol = PlayerPrefs.GetFloat("Vol_" + setting.type.ToString(), setting.volume);
            volumeDict[setting.type] = savedVol;
        }

        ApplyVolumeToManagedSources();
    }

    // =========================================================
    // KHỞI TẠO HỒ CHỨA ÂM THANH (POOLING)
    // =========================================================
    private void InitializeSFXPool()
    {
        for (int i = 0; i < initialPoolSize; i++)
        {
            AudioSource source = CreateNewAudioSource();
            if (source != null)
                sfxPool.Enqueue(source);
        }
    }

    private AudioSource CreateNewAudioSource()
    {
        GameObject sfxObj;
        AudioSource source;
        if (sfxPrefab != null)
        {
            sfxObj = Instantiate(sfxPrefab, transform);
            source = sfxObj.GetComponent<AudioSource>();
            if (source == null)
                source = sfxObj.AddComponent<AudioSource>();
        }
        else
        {
            sfxObj = new GameObject("PooledSFX");
            sfxObj.transform.SetParent(transform, false);
            source = sfxObj.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = 25f;
            source.dopplerLevel = 0f;
        }

        sfxObj.SetActive(false);
        return source;
    }

    /// <summary>
    /// Phát âm thanh 3D tại một tọa độ cụ thể (Dùng cho Footstep, Mở cửa...)
    /// </summary>
    public void PlaySFX_3D(AudioClip clip, Vector3 position, float pitch = 1f, AudioType type = AudioType.SFX)
    {
        if (clip == null) return;

        AudioSource source = GetAvailableSource();
        source.transform.position = position;
        source.spatialBlend = 1f; 

        PlaySource(source, clip, pitch, type);
    }

    /// <summary>
    /// Phát âm thanh 2D rót thẳng vào tai (Dùng cho Click UI, Báo lỗi, Nhặt đồ vào túi...)
    /// </summary>
    public void PlaySFX_2D(AudioClip clip, float pitch = 1f, AudioType type = AudioType.UI)
    {
        if (clip == null) return;

        AudioSource source = GetAvailableSource();
        source.spatialBlend = 0f; 

        PlaySource(source, clip, pitch, type);
    }

    private void PlaySource(AudioSource source, AudioClip clip, float pitch, AudioType type)
    {
        source.gameObject.SetActive(true);
        source.clip = clip;
        source.pitch = pitch;
        SetManagedSourceVolume(source, 1f, type);
        source.Play();

        Coroutine coroutine = StartCoroutine(ReturnToPool(source, clip.length));

        if (type == AudioType.Voice)
        {
            currentVoiceSource = source;
            currentVoiceCoroutine = coroutine;
        }
    }

    private AudioSource GetAvailableSource()
    {
        if (sfxPool.Count == 0)
        {
            return CreateNewAudioSource();
        }
        return sfxPool.Dequeue();
    }

    private IEnumerator ReturnToPool(AudioSource source, float delay)
    {
        yield return new WaitForSeconds(delay);
        source.Stop();
        source.gameObject.SetActive(false);

        if (!sfxPool.Contains(source))
        {
            sfxPool.Enqueue(source);
        }

        if (source == currentVoiceSource)
        {
            currentVoiceSource = null;
            currentVoiceCoroutine = null;
        }
    }

    // =========================================================
    // HÀM TẮT RIÊNG GIỌNG NÓI (DÙNG CHO VIỆC SKIP HỘI THOẠI)
    // =========================================================
    public void StopVoice()
    {
        if (currentVoiceSource != null)
        {
            currentVoiceSource.Stop();
            currentVoiceSource.gameObject.SetActive(false);

            if (currentVoiceCoroutine != null)
            {
                StopCoroutine(currentVoiceCoroutine);
                currentVoiceCoroutine = null;
            }

            if (!sfxPool.Contains(currentVoiceSource))
            {
                sfxPool.Enqueue(currentVoiceSource);
            }

            currentVoiceSource = null;
        }
    }

    // =========================================================
    // HÀM LẤY ÂM LƯỢNG TỔNG HỢP (Master Volume * Channel Volume)
    // =========================================================
    public float GetFinalVolume(AudioType type)
    {
        float master = volumeDict.ContainsKey(AudioType.Master) ? volumeDict[AudioType.Master] : 1f;
        if (type == AudioType.Master) return master;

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

        ApplyVolumeToManagedSources();
        OnVolumeChanged?.Invoke();
    }

    public float GetVolume(AudioType type)
    {
        return volumeDict.ContainsKey(type) ? volumeDict[type] : 1f;
    }

    /// <summary>
    /// Ensures an active AudioManager singleton exists (auto-creating a DontDestroyOnLoad fallback
    /// when launching directly into a gameplay/test scene without passing through the main menu).
    /// </summary>
    public static AudioManager EnsureInstance()
    {
        if (Instance != null)
            return Instance;

        AudioManager existing = FindFirstObjectByType<AudioManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject go = new GameObject("AudioManager");
        AudioManager created = go.AddComponent<AudioManager>();
        return created;
    }

    /// <summary>
    /// Returns the effective Master * Channel volume even if AudioManager has not initialized yet.
    /// </summary>
    public static float GetChannelVolume(AudioType type)
    {
        if (Instance != null)
            return Instance.GetFinalVolume(type);

        float master = Mathf.Clamp01(PlayerPrefs.GetFloat("Vol_" + AudioType.Master, 1f));
        if (type == AudioType.Master)
            return master;

        float defaultChannel = type == AudioType.BGM ? 0.8f : (type == AudioType.Ambient ? 0.7f : 1f);
        float channel = Mathf.Clamp01(PlayerPrefs.GetFloat("Vol_" + type, defaultChannel));
        return master * channel;
    }

    /// <summary>
    /// Returns true if the given AudioSource is already registered with AudioManager.
    /// </summary>
    public static bool IsManagedSource(AudioSource source)
    {
        return source != null && managedSources.ContainsKey(source);
    }

    /// <summary>
    /// Registers an external AudioSource so UI Settings sliders automatically scale its volume in real time.
    /// Preserves the AudioSource's initial Inspector volume as its baseVolume when baseVolumeOverride is omitted.
    /// </summary>
    public static void RegisterManagedSource(AudioSource source, AudioType type = AudioType.SFX, float? baseVolumeOverride = null)
    {
        if (source == null)
            return;

        if (managedSources.TryGetValue(source, out ManagedSourceEntry entry))
        {
            entry.type = type;
            if (baseVolumeOverride.HasValue)
                entry.baseVolume = Mathf.Clamp01(baseVolumeOverride.Value);
            managedSources[source] = entry;
            source.volume = entry.baseVolume * GetChannelVolume(type);
            return;
        }

        float baseVolume = Mathf.Clamp01(baseVolumeOverride ?? source.volume);
        managedSources[source] = new ManagedSourceEntry
        {
            type = type,
            baseVolume = baseVolume
        };
        source.volume = baseVolume * GetChannelVolume(type);
    }

    /// <summary>
    /// Updates a managed AudioSource's raw (pre-settings) volume and immediately applies the active channel multiplier.
    /// Use this for dynamic fades or proximity volume curves so UI Settings changes never get overwritten.
    /// </summary>
    public static void SetManagedSourceVolume(AudioSource source, float baseVolume, AudioType type = AudioType.SFX)
    {
        if (source == null)
            return;

        float clampedBase = Mathf.Clamp01(baseVolume);
        managedSources[source] = new ManagedSourceEntry
        {
            type = type,
            baseVolume = clampedBase
        };
        source.volume = clampedBase * GetChannelVolume(type);
    }

    /// <summary>
    /// Reapplies current Master * Channel multipliers to all registered live AudioSources and prunes destroyed ones.
    /// </summary>
    public static void ApplyVolumeToManagedSources()
    {
        if (managedSources.Count == 0)
            return;

        staleManagedSources.Clear();
        foreach (KeyValuePair<AudioSource, ManagedSourceEntry> kvp in managedSources)
        {
            if (kvp.Key == null)
            {
                staleManagedSources.Add(kvp.Key);
                continue;
            }

            kvp.Key.volume = kvp.Value.baseVolume * GetChannelVolume(kvp.Value.type);
        }

        for (int i = 0; i < staleManagedSources.Count; i++)
        {
            managedSources.Remove(staleManagedSources[i]);
        }
        staleManagedSources.Clear();
    }
}