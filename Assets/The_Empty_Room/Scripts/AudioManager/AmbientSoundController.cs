using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class AmbientSoundController : MonoBehaviour
{
    [Header("Ambient Sound Configuration")]
    [SerializeField] private AudioClip ambientClip;
    [SerializeField] private AudioType audioType = AudioType.Ambient;

    [Header("Playback Settings")]
    [SerializeField] private bool playOnStart = true;
    [SerializeField] private bool loop = true;
    [Range(0f, 1f)][SerializeField] private float baseVolume = 1.0f;

    private AudioSource audioSource;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        audioSource.playOnAwake = false;
    }

    private void OnEnable()
    {
        // Đăng ký nhận Event Trigger từ AudioGameSettingsManager
        //AudioGameSettingsManager.OnAudioSettingsChanged += UpdateVolumeFromTrigger;
        AudioManager.OnVolumeChanged += UpdateVolumeFromTrigger;
    }

    private void OnDisable()
    {
        // Hủy đăng ký Event để tránh rò rỉ bộ nhớ (Memory Leak)
        //AudioGameSettingsManager.OnAudioSettingsChanged -= UpdateVolumeFromTrigger;
        AudioManager.OnVolumeChanged -= UpdateVolumeFromTrigger;
    }

    private void Start()
    {
        if (playOnStart)
        {
            PlayAmbient();
        }
    }

    public void PlayAmbient()
    {
        if (ambientClip == null) return;

        audioSource.clip = ambientClip;
        audioSource.loop = loop;
        audioSource.volume = GetCalculatedVolume();
        audioSource.Play();
    }

    public void StopAmbient()
    {
        if (audioSource != null && audioSource.isPlaying)
        {
            audioSource.Stop();
        }
    }

    // =========================================================
    // HÀM CHỈ CHẠY 1 LẦN DỰA TRÊN TRIGGER (HOÀN TOÀN TỐI ƯU)
    // =========================================================
    private void UpdateVolumeFromTrigger()
    {
        if (audioSource != null && audioSource.isPlaying)
        {
            audioSource.volume = GetCalculatedVolume();
        }
    }

    private float GetCalculatedVolume()
    {
        if (AudioManager.Instance != null)
        {
            return AudioManager.Instance.GetFinalVolume(audioType) * baseVolume;
        }
        return baseVolume;
    }
}