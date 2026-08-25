using UnityEngine;
using TMPro;
using Photon.Realtime;
using UnityEngine.UI;
using TER.Networking.Lobby;

namespace TER.Networking.UI
{
    public class RoomItemUI : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI roomNameText;
        [SerializeField] private Button joinButton;

        private string myRoomID;
        private string myRoomPassword;

        public void Setup(RoomInfo info)
        {
            myRoomID = info.Name; 

            string displayName = "Phòng Trống";
            if (info.CustomProperties.ContainsKey("DisplayName"))
            {
                displayName = (string)info.CustomProperties["DisplayName"];
            }

            myRoomPassword = "";
            if (info.CustomProperties.ContainsKey("Password"))
            {
                myRoomPassword = (string)info.CustomProperties["Password"];
            }

            bool hasPass = info.CustomProperties.ContainsKey("Password") && !string.IsNullOrEmpty((string)info.CustomProperties["Password"]);
            string passMark = hasPass ? "[Khóa] " : "";

            roomNameText.text = $"{passMark}{displayName} - {info.PlayerCount}/{info.MaxPlayers}";

            joinButton.interactable = info.PlayerCount < info.MaxPlayers;
            joinButton.onClick.RemoveAllListeners();
            joinButton.onClick.AddListener(OnJoinButtonClicked);
        }

        private void OnJoinButtonClicked()
        {
            if (!string.IsNullOrEmpty(myRoomPassword))
            {
                LobbyUIManager.Instance.PromptPasswordForRoom(myRoomID, myRoomPassword);
            }
            else
            {
                LobbyManager.Instance.JoinRoom(myRoomID);
            }
        }
    }
}