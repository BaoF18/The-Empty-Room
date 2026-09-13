using UnityEngine;
using TMPro;
using UnityEngine.UI;
using Photon.Pun;
using Photon.Realtime;
using System.Collections.Generic;
using TER.Networking.Lobby;

namespace TER.Networking.UI
{
    public class LobbyUIManager : MonoBehaviour
    {
        public static LobbyUIManager Instance { get; private set; }

        [Header("Panels Setup")]
        public GameObject lobbyPanel;
        public GameObject createRoomPanel;
        public GameObject insideRoomPanel;

        [Header("Lobby - Sảnh Chờ")]
        public Transform roomListContent;
        public GameObject roomItemPrefab;
        public TMP_InputField joinRoomInput;
        public Button manualJoinBtn;
        public Button openCreatePanelBtn;
        public TMP_InputField searchInputField;

        [Header("Create Room - Tạo Phòng")]
        public TMP_InputField roomNameInput;
        public TMP_InputField passwordInput;
        public Button confirmCreateBtn;
        public Button backToLobbyBtn;

        [Header("Inside Room - Trong Phòng")]
        public TextMeshProUGUI insideRoomNameText;
        public Button leaveRoomBtn;
        public Button startGameBtn;

        [Header("Password Popup - Bảng Nhập Pass")]
        public GameObject passwordPopupPanel;
        public TMP_InputField passwordPopupInput;
        public Button confirmPasswordBtn;
        public Button cancelPasswordBtn;

        [Header("3D Lobby Setup")]
        public string playerPrefabName = "Player";
        private GameObject my3DAvatar;
        public GameObject lobbyFloor;

        private Dictionary<string, RoomInfo> cachedRoomList = new Dictionary<string, RoomInfo>();

        private string pendingJoinRoomID;
        private string pendingRoomPassword;

        void Awake()
        {
            if (Instance == null) Instance = this;
        }

        void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            SwitchPanel(lobbyPanel);

            if (passwordPopupPanel != null) passwordPopupPanel.SetActive(false);

            openCreatePanelBtn.onClick.AddListener(() => SwitchPanel(createRoomPanel));
            manualJoinBtn.onClick.AddListener(OnManualJoinClicked);

            backToLobbyBtn.onClick.AddListener(() => SwitchPanel(lobbyPanel));
            confirmCreateBtn.onClick.AddListener(OnConfirmCreateClicked);

            leaveRoomBtn.onClick.AddListener(() =>
            {
                if (my3DAvatar != null)
                {
                    PhotonNetwork.Destroy(my3DAvatar);
                }

                LobbyManager.Instance.LeaveRoom();
                SwitchPanel(lobbyPanel);
            });

            startGameBtn.onClick.AddListener(() =>
            {
                if (PhotonNetwork.IsMasterClient)
                {
                    PhotonNetwork.LoadLevel("Level_0_net");
                }
            });

            cancelPasswordBtn.onClick.AddListener(() => passwordPopupPanel.SetActive(false));
            confirmPasswordBtn.onClick.AddListener(OnConfirmPasswordClicked);

            searchInputField.onValueChanged.AddListener(delegate { RenderRoomList(searchInputField.text); });

            LobbyManager.Instance.OnRoomListUpdatedAction += UpdateRoomListUI;
            LobbyManager.Instance.OnPlayerListUpdatedAction += UpdatePlayerListUI;

            LobbyManager.Instance.OnJoinedRoomAction += () =>
            {
                SwitchPanel(insideRoomPanel);

                string roomID = PhotonNetwork.CurrentRoom.Name;
                string dName = "Phòng Chưa Đặt Tên";
                if (PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey("DisplayName"))
                {
                    dName = (string)PhotonNetwork.CurrentRoom.CustomProperties["DisplayName"];
                }
                int maxP = PhotonNetwork.CurrentRoom.MaxPlayers;

                insideRoomNameText.text = $"PHÒNG: {dName}\n<size=70%><color=#A0A0A0>ID: {roomID} | Tối đa: {maxP} người</color></size>";

                Vector3 spawnPos = new Vector3((PhotonNetwork.CurrentRoom.PlayerCount - 1) * 1.5f, 0f, 0);
                my3DAvatar = PhotonNetwork.Instantiate(playerPrefabName, spawnPos, Quaternion.Euler(0, 180, 0));
            };
        }

        public void PromptPasswordForRoom(string roomID, string correctPassword)
        {
            pendingJoinRoomID = roomID;
            pendingRoomPassword = correctPassword;

            passwordPopupInput.text = "";
            passwordPopupPanel.SetActive(true);
        }

        private void OnConfirmPasswordClicked()
        {
            if (passwordPopupInput.text == pendingRoomPassword)
            {
                passwordPopupPanel.SetActive(false);
                LobbyManager.Instance.JoinRoom(pendingJoinRoomID);
            }
            else
            {
                Debug.LogWarning("SAI MẬT KHẨU!");
                passwordPopupInput.text = "";
            }
        }

        private void OnManualJoinClicked()
        {
            string targetID = joinRoomInput.text;

            if (cachedRoomList.TryGetValue(targetID, out RoomInfo room))
            {
                string pass = "";
                if (room.CustomProperties.ContainsKey("Password")) pass = (string)room.CustomProperties["Password"];

                if (!string.IsNullOrEmpty(pass))
                    PromptPasswordForRoom(targetID, pass);
                else
                    LobbyManager.Instance.JoinRoom(targetID);
            }
            else
            {
                LobbyManager.Instance.JoinRoom(targetID);
            }
        }

        private void SwitchPanel(GameObject targetPanel)
        {
            lobbyPanel.SetActive(targetPanel == lobbyPanel);
            createRoomPanel.SetActive(targetPanel == createRoomPanel);
            insideRoomPanel.SetActive(targetPanel == insideRoomPanel);

            if (lobbyFloor != null)
            {
                lobbyFloor.SetActive(targetPanel == insideRoomPanel);
            }
        }

        private void OnConfirmCreateClicked()
        {
            string rName = string.IsNullOrEmpty(roomNameInput.text) ? "Room_" + UnityEngine.Random.Range(1, 999) : roomNameInput.text;
            LobbyManager.Instance.CreateRoom(rName, passwordInput.text);

            roomNameInput.text = "";
            passwordInput.text = "";
        }

        private void UpdateRoomListUI(List<RoomInfo> roomList)
        {
            if (roomList == null || roomList.Count == 0) return;

            foreach (RoomInfo info in roomList)
            {
                if (info.RemovedFromList || !info.IsOpen || !info.IsVisible)
                {
                    if (cachedRoomList.ContainsKey(info.Name))
                    {
                        cachedRoomList.Remove(info.Name);
                    }
                }
                else
                {
                    cachedRoomList[info.Name] = info;
                }
            }

            RenderRoomList(searchInputField.text);
        }

        private void RenderRoomList(string filter)
        {
            foreach (Transform child in roomListContent) Destroy(child.gameObject);

            foreach (KeyValuePair<string, RoomInfo> entry in cachedRoomList)
            {
                string displayName = "Phòng Trống";
                if (entry.Value.CustomProperties.ContainsKey("DisplayName"))
                {
                    displayName = (string)entry.Value.CustomProperties["DisplayName"];
                }

                bool isMatch = string.IsNullOrEmpty(filter) ||
                               displayName.ToLower().Contains(filter.ToLower()) ||
                               entry.Value.Name.ToLower().Contains(filter.ToLower());

                if (isMatch)
                {
                    GameObject newRoomItem = Instantiate(roomItemPrefab, roomListContent);
                    newRoomItem.GetComponent<RoomItemUI>().Setup(entry.Value);
                }
            }
        }

        private void UpdatePlayerListUI()
        {
            if (PhotonNetwork.CurrentRoom == null) return;

            if (startGameBtn != null)
            {
                startGameBtn.gameObject.SetActive(PhotonNetwork.IsMasterClient);
            }
        }
    }
}