using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Wires the lobby/character-select VolumeSection UI (mute toggle, song details panel,
/// previous/next track buttons, and current song title) to AudioManager and BGMPlaylistController.
/// </summary>
public class BGMVolumeSectionUI : MonoBehaviour
{
    private const string SavedBgmVolumeKey = "Vol_BGM_BeforeMute";
    private const float DefaultRestoreVolume = 0.8f;

    [Header("Detail Panel")]
    [SerializeField] private GameObject detailSongPanel;
    [SerializeField] private TMP_Text songNameText;
    [SerializeField] private Button previousButton;
    [SerializeField] private Button nextButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private Button showMoreButton;

    [Header("Mute Toggle Icons")]
    [SerializeField] private Button volumeButton;
    [SerializeField] private Button muteButton;

    [Header("Playback Settings")]
    [Tooltip("Optional playlist to start automatically if no BGM is playing when entering this scene.")]
    [SerializeField] private BGMPlaylistSO fallbackPlaylist;
    [SerializeField, Min(0f)] private float manualSwitchFadeDuration = 0.4f;
    [SerializeField] private string emptyTrackLabel = "...";

    private BGMPlaylistController bgmController;
    private bool listenersBound;

    private void Awake()
    {
        BindButtonListeners();
    }

    private void OnEnable()
    {
        AudioManager.OnVolumeChanged += HandleVolumeChanged;
        SubscribeToBgmController();
        RefreshAllUI();
    }

    private void Start()
    {
        AudioManager.EnsureInstance();
        SubscribeToBgmController();

        if (fallbackPlaylist != null && bgmController != null)
        {
            // Continues seamlessly if the same playlist is already playing from a previous scene.
            bgmController.PlayPlaylist(fallbackPlaylist, restartIfSame: false);
        }

        if (detailSongPanel != null)
            detailSongPanel.SetActive(false);
        if (showMoreButton != null)
            showMoreButton.gameObject.SetActive(true);

        RefreshAllUI();
    }

    private void OnDisable()
    {
        AudioManager.OnVolumeChanged -= HandleVolumeChanged;
        UnsubscribeFromBgmController();
    }

    private void OnDestroy()
    {
        UnbindButtonListeners();
    }

    private void BindButtonListeners()
    {
        if (listenersBound)
            return;

        if (previousButton != null)
            previousButton.onClick.AddListener(HandlePreviousClicked);
        if (nextButton != null)
            nextButton.onClick.AddListener(HandleNextClicked);
        if (closeButton != null)
            closeButton.onClick.AddListener(HandleCloseDetailClicked);
        if (showMoreButton != null)
            showMoreButton.onClick.AddListener(HandleShowMoreClicked);
        if (volumeButton != null)
            volumeButton.onClick.AddListener(HandleMuteClicked);
        if (muteButton != null)
            muteButton.onClick.AddListener(HandleUnmuteClicked);

        listenersBound = true;
    }

    private void UnbindButtonListeners()
    {
        if (!listenersBound)
            return;

        if (previousButton != null)
            previousButton.onClick.RemoveListener(HandlePreviousClicked);
        if (nextButton != null)
            nextButton.onClick.RemoveListener(HandleNextClicked);
        if (closeButton != null)
            closeButton.onClick.RemoveListener(HandleCloseDetailClicked);
        if (showMoreButton != null)
            showMoreButton.onClick.RemoveListener(HandleShowMoreClicked);
        if (volumeButton != null)
            volumeButton.onClick.RemoveListener(HandleMuteClicked);
        if (muteButton != null)
            muteButton.onClick.RemoveListener(HandleUnmuteClicked);

        listenersBound = false;
    }

    private void SubscribeToBgmController()
    {
        BGMPlaylistController instance = BGMPlaylistController.EnsureInstance();
        if (instance == bgmController)
            return;

        UnsubscribeFromBgmController();
        bgmController = instance;

        if (bgmController != null)
        {
            bgmController.OnTrackChanged += HandleTrackChanged;
            bgmController.OnPlaylistChanged += HandlePlaylistChanged;
        }
    }

    private void UnsubscribeFromBgmController()
    {
        if (bgmController == null)
            return;

        bgmController.OnTrackChanged -= HandleTrackChanged;
        bgmController.OnPlaylistChanged -= HandlePlaylistChanged;
        bgmController = null;
    }

    private void HandlePreviousClicked()
    {
        EnsurePlaylistReady();
        bgmController?.PreviousTrack(manualSwitchFadeDuration);
    }

    private void HandleNextClicked()
    {
        EnsurePlaylistReady();
        bgmController?.NextTrack(manualSwitchFadeDuration);
    }

    private void HandleShowMoreClicked()
    {
        if (detailSongPanel != null)
            detailSongPanel.SetActive(true);
        if (showMoreButton != null)
            showMoreButton.gameObject.SetActive(false);

        RefreshSongName();
    }

    private void HandleCloseDetailClicked()
    {
        if (detailSongPanel != null)
            detailSongPanel.SetActive(false);
        if (showMoreButton != null)
            showMoreButton.gameObject.SetActive(true);
    }

    private void HandleMuteClicked()
    {
        AudioManager manager = AudioManager.EnsureInstance();
        if (manager == null)
            return;

        float currentBgmVol = manager.GetVolume(AudioType.BGM);
        if (currentBgmVol > 0.001f)
        {
            PlayerPrefs.SetFloat(SavedBgmVolumeKey, currentBgmVol);
            PlayerPrefs.Save();
        }

        manager.SetVolume(AudioType.BGM, 0f);
        RefreshMuteIcons();
    }

    private void HandleUnmuteClicked()
    {
        AudioManager manager = AudioManager.EnsureInstance();
        if (manager == null)
            return;

        float restoredVol = PlayerPrefs.GetFloat(SavedBgmVolumeKey, DefaultRestoreVolume);
        if (restoredVol <= 0.01f)
            restoredVol = DefaultRestoreVolume;

        if (manager.GetVolume(AudioType.Master) <= 0.001f)
            manager.SetVolume(AudioType.Master, 1f);

        manager.SetVolume(AudioType.BGM, Mathf.Clamp01(restoredVol));
        RefreshMuteIcons();
    }

    private void HandleTrackChanged(BGMTrackEntry track)
    {
        RefreshSongName();
    }

    private void HandlePlaylistChanged(BGMPlaylistSO playlist)
    {
        RefreshSongName();
    }

    private void HandleVolumeChanged()
    {
        RefreshMuteIcons();
    }

    private void EnsurePlaylistReady()
    {
        SubscribeToBgmController();
        if (bgmController != null && bgmController.CurrentPlaylist == null && fallbackPlaylist != null)
        {
            bgmController.PlayPlaylist(fallbackPlaylist, manualSwitchFadeDuration, restartIfSame: false);
        }
    }

    private void RefreshAllUI()
    {
        RefreshSongName();
        RefreshMuteIcons();
    }

    private void RefreshSongName()
    {
        if (songNameText == null)
            return;

        string trackName = bgmController != null ? bgmController.CurrentTrackName : string.Empty;
        songNameText.text = string.IsNullOrEmpty(trackName) ? emptyTrackLabel : trackName;
    }

    private void RefreshMuteIcons()
    {
        bool isMuted = AudioManager.GetChannelVolume(AudioType.BGM) <= 0.001f;

        if (volumeButton != null)
            volumeButton.gameObject.SetActive(!isMuted);
        if (muteButton != null)
            muteButton.gameObject.SetActive(isMuted);
    }
}
