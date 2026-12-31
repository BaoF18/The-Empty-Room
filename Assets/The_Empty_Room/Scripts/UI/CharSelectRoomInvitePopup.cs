using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.UI
{
    /// <summary>
    /// Attached to CanvasMain/PanelBottomCenter in CharSelect.
    /// Hands off the scene's artist-designed Popup template to the persistent RoomInvitePopupUI overlay
    /// so the exact same design renders seamlessly across CanvasMain, CanvasChar, LobbyPanel, and CreateRoomPanel
    /// without duplicate popups or Inspector/scene layout modifications.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharSelectRoomInvitePopup : MonoBehaviour
    {
        [Header("Scene Navigation")]
        [SerializeField] private string multiplayerSceneName = "Multiplayer 1";

        [Header("Optional Explicit References (Auto-Resolved From Child Popup)")]
        [SerializeField] private GameObject popupRoot;
        [SerializeField] private TMP_Text playerNameText;
        [SerializeField] private Image timeBarImage;

        private void Awake()
        {
            ResolvePopupHierarchy();

            if (popupRoot != null)
            {
                popupRoot.SetActive(false);
                RoomInvitePopupUI.Instance?.AdoptCharSelectPopupTemplate(
                    transform,
                    popupRoot,
                    playerNameText,
                    timeBarImage,
                    multiplayerSceneName);
            }
        }

        private void ResolvePopupHierarchy()
        {
            if (popupRoot == null)
            {
                Transform popupTf = transform.Find("Popup");
                if (popupTf != null)
                {
                    popupRoot = popupTf.gameObject;
                }
            }

            if (popupRoot == null)
            {
                return;
            }

            Transform root = popupRoot.transform;
            if (playerNameText == null)
            {
                Transform nameTf = root.Find("PlayerName");
                if (nameTf != null)
                {
                    playerNameText = nameTf.GetComponent<TMP_Text>();
                }
            }

            if (timeBarImage == null)
            {
                Transform barTf = root.Find("TimeBar");
                if (barTf != null)
                {
                    timeBarImage = barTf.GetComponent<Image>();
                }
            }
        }
    }
}
