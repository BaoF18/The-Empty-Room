using UnityEngine;
using TER.Auth;
using TER.TDKHOA.SaveSystem;

public class ElevatorMenuController : MonoBehaviour
{
    public static ElevatorMenuController Instance { get; private set; }

    [Header("Save System")]
    [SerializeField] private LocalSaveSystem localSaveSystem;

    [Header("Scene Settings")]
    [SerializeField] private string firstLevelName = "ElevatorTest";

    [Header("Main Screen")]
    [SerializeField] private GameObject mainScreen;

    [Header("Secondary Screen")]
    [SerializeField] private GameObject tittle;

    [Header("Panels")]
    [SerializeField] private GameObject playPanel;
    [SerializeField] private GameObject quitPanel;
    [SerializeField] private GameObject settingsPanel;
    [SerializeField] private GameObject loadingPannel;
    [SerializeField] private GameObject playSettings;
    [SerializeField] private GameObject backButton;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        ShowMainScreen();
    }

    private void OnEnable()
    {
        if (AuthManager.Instance != null)
        {
            AuthManager.Instance.OnLoginSuccess -= HandleAuthChanged;
            AuthManager.Instance.OnLoginSuccess += HandleAuthChanged;
            AuthManager.Instance.OnLoggedOut -= HandleAuthLoggedOut;
            AuthManager.Instance.OnLoggedOut += HandleAuthLoggedOut;
        }
    }

    private void OnDisable()
    {
        if (AuthManager.Instance != null)
        {
            AuthManager.Instance.OnLoginSuccess -= HandleAuthChanged;
            AuthManager.Instance.OnLoggedOut -= HandleAuthLoggedOut;
        }
    }

    private void Start()
    {
        RefreshContinueButtonState();
    }

    private void HandleAuthChanged(AuthResponse _)
    {
        RefreshContinueButtonState();
    }

    private void HandleAuthLoggedOut()
    {
        RefreshContinueButtonState();
    }

    private bool CanContinueGame()
    {
        if (localSaveSystem == null)
            localSaveSystem = FindFirstObjectByType<LocalSaveSystem>();

        return localSaveSystem != null && localSaveSystem.HasValidSaveFile();
    }

    public void RefreshContinueButtonState()
    {
        if (settingsPanel != null && mainScreen != null && mainScreen.activeSelf)
        {
            settingsPanel.SetActive(CanContinueGame());
        }
    }

    public void ShowMainScreen()
    {
        if (mainScreen != null) mainScreen.SetActive(true);

        if (tittle != null) tittle.SetActive(true);
        if (loadingPannel != null) loadingPannel.SetActive(false);
        if (playSettings != null) playSettings.SetActive(false);

        if (playPanel != null) playPanel.SetActive(true);
        if (quitPanel != null) quitPanel.SetActive(true);
        if (settingsPanel != null) settingsPanel.SetActive(CanContinueGame());
        //Back button
        if (backButton != null) backButton.SetActive(false);
    }

    public void ShowPlayPanel()
    {
        if (mainScreen != null) mainScreen.SetActive(false);

        if (tittle != null) tittle.SetActive(false);
        if (playSettings != null) playSettings.SetActive(true);
        //loadingPannel.SetActive(true);

        if (playPanel != null) playPanel.SetActive(true);
        if (quitPanel != null) quitPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
        //Back button
        if (backButton != null) backButton.SetActive(true);
    }

    public void ShowQuitPanel()
    {
        if (mainScreen != null) mainScreen.SetActive(true);

        if (tittle != null) tittle.SetActive(true);

        if (playPanel != null) playPanel.SetActive(false);
        if (quitPanel != null) quitPanel.SetActive(true);
        if (settingsPanel != null) settingsPanel.SetActive(false);
    }

    public void ShowLoadGamePanel()
    {
        if (!CanContinueGame())
        {
            ShowMainScreen();
            return;
        }

        localSaveSystem.UIButton_LoadGameFromMenu();
    }

    public void HandleAction(ElevatorMenuOption.MenuAction action)
    {
        switch (action)
        {
            case ElevatorMenuOption.MenuAction.Play:
                ShowPlayPanel();
                break;

            case ElevatorMenuOption.MenuAction.LoadGame:
                ShowLoadGamePanel();
                break;

            case ElevatorMenuOption.MenuAction.Quit:
                QuitGame();
                break;

            //case ElevatorMenuOption.MenuAction.SinglePlayer:
            //    StartSinglePlayer();
            //    break;

            case ElevatorMenuOption.MenuAction.Multiplayer:
                StartMultiplayer();
                break;

            case ElevatorMenuOption.MenuAction.Yes:
                QuitGame();
                break;

            case ElevatorMenuOption.MenuAction.No:
                ShowMainScreen();
                break;

            case ElevatorMenuOption.MenuAction.Back:
                ShowMainScreen();
                break;
        }
    }

    private void StartSinglePlayer()
    {
        Debug.Log("Start Single Player -> Loading Scene: " + firstLevelName);

        // Gọi GameSceneManager để thực hiện chuyển Scene
        if (GameSceneManager.Instance != null)
        {
            GameSceneManager.Instance.LoadScene(firstLevelName);
        }
        else
        {
            Debug.LogError("GameSceneManager Instance không tồn tại!");
        }
    }

    private void StartMultiplayer()
    {
        Debug.Log("Start Multiplayer");
        // Bổ sung logic load scene Multiplayer nếu cần
    }

    private void QuitGame()
    {
        Debug.Log("Quit Game");

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}