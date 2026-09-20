using System.Collections;
using TMPro;
using UnityEngine;

public class ElevatorMenuOption : MonoBehaviour
{
    public enum MenuAction
    {
        Play,
        Settings,
        Quit,

        SinglePlayer,
        Multiplayer,

        Yes,
        No,

        LoadGame,

        Back
    }

    [Header("Option")]
    [SerializeField] private MenuAction action;

    [Header("Highlight")]
    [SerializeField] private TMP_Text highlightLeft;
    [SerializeField] private TMP_Text highlightRight;

    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip hoverSound;
    [SerializeField] private AudioClip clickSound;

    [Header("Blink Settings")]
    [SerializeField] private float blinkOnTime = 0.15f;
    [SerializeField] private float blinkOffTime = 0.15f;

    private bool isHovered;
    private Coroutine blinkCoroutine;

    public MenuAction Action => action;

    private void Awake()
    {
        SetHighlight(false);
    }

    // =========================================================
    // HOVER ENTER
    // =========================================================

    public void HoverEnter()
    {
        if (isHovered)
            return;

        isHovered = true;

        // Nếu coroutine cũ vẫn còn thì dừng nó
        if (blinkCoroutine != null)
        {
            StopCoroutine(blinkCoroutine);
        }

        // Bắt đầu hiệu ứng chớp tắt
        blinkCoroutine = StartCoroutine(BlinkHighlight());

        // Sound hover
        if (audioSource != null && hoverSound != null)
        {
            audioSource.PlayOneShot(hoverSound);
        }
    }

    // =========================================================
    // HIGHLIGHT BLINK
    // =========================================================

    private IEnumerator BlinkHighlight()
    {
        while (isHovered)
        {
            // Hiện
            SetHighlight(true);

            yield return new WaitForSeconds(blinkOnTime);

            // Tắt
            SetHighlight(false);

            yield return new WaitForSeconds(blinkOffTime);
        }

        // Đảm bảo khi thoát hover thì highlight tắt
        SetHighlight(false);
    }

    // =========================================================
    // HOVER EXIT
    // =========================================================

    public void HoverExit()
    {
        if (!isHovered)
            return;

        isHovered = false;

        // Dừng coroutine blink
        if (blinkCoroutine != null)
        {
            StopCoroutine(blinkCoroutine);
            blinkCoroutine = null;
        }

        // Tắt highlight
        SetHighlight(false);
    }

    // =========================================================
    // CLICK
    // =========================================================

    public void Click()
    {
        // Sound click
        if (audioSource != null && clickSound != null)
        {
            audioSource.PlayOneShot(clickSound);
        }

        // Gửi action cho Menu Controller
        if (ElevatorMenuController.Instance != null)
        {
            ElevatorMenuController.Instance.HandleAction(action);
        }
        else
        {
            Debug.LogWarning(
                "ElevatorMenuController.Instance không tồn tại!"
            );
        }
    }

    // =========================================================
    // SET HIGHLIGHT
    // =========================================================

    private void SetHighlight(bool value)
    {
        if (highlightLeft != null)
        {
            highlightLeft.gameObject.SetActive(value);
        }

        if (highlightRight != null)
        {
            highlightRight.gameObject.SetActive(value);
        }
    }
}