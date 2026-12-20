using UnityEngine;
using TMPro;
using TER.SaveSystem;

public class MainMenuUI : MonoBehaviour
{
    [Header("Scene Settings")]
    [SerializeField] private string firstLevelName = "Level_01";

    [Header("Game Save & Progress")]
    [Tooltip("Tự động xóa tiến trình cũ (ParkingTV, SafeKeypad...) khi bấm Play ván mới")]
    [SerializeField] private bool resetProgressOnPlay = true;

    [Header("Optional Visual Effects")]
    [SerializeField] private TMP_Text targetText;
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color hoverColor = Color.yellow;

    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip hoverSound;
    [SerializeField] private AudioClip clickSound;

    private void Awake()
    {
        if (targetText == null)
        {
            targetText = GetComponent<TMP_Text>();
        }
    }

    // =========================================================
    // HÀM CHUYỂN SCENE CHÍNH
    // =========================================================
    public void OnClickPlayButton()
    {
        Debug.Log(" Executing Play Button Click!");

        // Tự động reset tiến trình minigame để người chơi chơi ván mới
        if (resetProgressOnPlay)
        {
            SaveManager.ResetAllGameProgress();
        }
        else
        {
            TER.TDKHOA.SaveSystem.LocalSaveSystem.ResetPendingLoadState();
        }

        if (audioSource != null && clickSound != null)
        {
            audioSource.PlayOneShot(clickSound);
        }

        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (GameSceneManager.Instance != null)
        {
            GameSceneManager.Instance.LoadScene(firstLevelName);
        }
        else
        {
            UnityEngine.SceneManagement.SceneManager.LoadScene(firstLevelName);
        }
    }

    // =========================================================
    // CƠ CHẾ 1: TƯƠNG THÍCH VỚI ELEVATOR MENU CONTROLLER
    // (Cho phép Controller gọi giống như ElevatorMenuOption)
    // =========================================================
    public void HoverEnter()
    {
        OnMouseEnter();
    }

    public void HoverExit()
    {
        OnMouseExit();
    }

    public void Click()
    {
        OnClickPlayButton();
    }

    // =========================================================
    // CƠ CHẾ 2: CLICK / HOVER 3D TRỰC TIẾP QUA BOX COLLIDER
    // (Hoạt động độc lập không cần EventSystem)
    // =========================================================
    private void OnMouseDown()
    {
        Debug.Log(" Clicked Text Object via OnMouseDown: " + gameObject.name);
        OnClickPlayButton();
    }

    private void OnMouseEnter()
    {
        if (targetText != null)
        {
            targetText.color = hoverColor;
        }

        if (audioSource != null && hoverSound != null)
        {
            audioSource.PlayOneShot(hoverSound);
        }
    }

    private void OnMouseExit()
    {
        if (targetText != null)
        {
            targetText.color = normalColor;
        }
    }
}