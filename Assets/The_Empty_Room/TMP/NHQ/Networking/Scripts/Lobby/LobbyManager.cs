using UnityEngine;
using Photon.Pun;
using Photon.Realtime;
using System.Collections.Generic;
using System;

namespace TER.Networking.Lobby
{
    public class LobbyManager : MonoBehaviourPunCallbacks
    {
        public static LobbyManager Instance { get; private set; }

        [Header("Room Settings")]
        [SerializeField] private byte maxPlayersPerRoom = 4;

        public Action<List<RoomInfo>> OnRoomListUpdatedAction;
        public Action OnJoinedRoomAction;
        public Action OnPlayerListUpdatedAction;

        void Awake()
        {
            if (Instance == null) Instance = this;
        }

        // --- HÀM GỌI TỪ UI ---
        public void CreateRoom(string displayRoomName, string password)
        {
            if (!PhotonNetwork.IsConnectedAndReady) return;

            string roomID = UnityEngine.Random.Range(1000, 9999).ToString();

            RoomOptions options = new RoomOptions
            {
                MaxPlayers = maxPlayersPerRoom,
                IsVisible = true,
                IsOpen = true,
                CustomRoomPropertiesForLobby = new string[] { "Password", "DisplayName" }
            };

            ExitGames.Client.Photon.Hashtable roomProps = new ExitGames.Client.Photon.Hashtable();
            roomProps.Add("DisplayName", displayRoomName); 

            if (!string.IsNullOrEmpty(password))
            {
                roomProps.Add("Password", password); 
            }

            options.CustomRoomProperties = roomProps;

            TypedLobby customLobby = new TypedLobby("MainLobby", LobbyType.Default);
            PhotonNetwork.CreateRoom(roomID, options, customLobby);
        }

        public void JoinRoom(string roomName)
        {
            PhotonNetwork.JoinRoom(roomName);
        }

        public void LeaveRoom()
        {
            PhotonNetwork.LeaveRoom();
        }

        // --- CÁC HÀM LẮNG NGHE TỪ PHOTON SERVER ---
        public override void OnRoomListUpdate(List<RoomInfo> roomList)
        {
            OnRoomListUpdatedAction?.Invoke(roomList);
        }

        public override void OnJoinedRoom()
        {
            OnJoinedRoomAction?.Invoke();
            OnPlayerListUpdatedAction?.Invoke();

            if (TER.Voice.VivoxManager.Instance != null)
            {
                TER.Voice.VivoxManager.Instance.JoinPositionalChannel(PhotonNetwork.CurrentRoom.Name);
            }
            else
            {
                Debug.LogWarning("[LobbyManager] Không tìm thấy Vivox!");
            }
        }

        public override void OnPlayerEnteredRoom(Photon.Realtime.Player newPlayer)
        {
            OnPlayerListUpdatedAction?.Invoke(); 
        }

        public override void OnPlayerLeftRoom(Photon.Realtime.Player otherPlayer)
        {
            OnPlayerListUpdatedAction?.Invoke(); 
        }

        public override void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient)
        {
            OnPlayerListUpdatedAction?.Invoke(); 
        }

        public override void OnLeftRoom()
        {
            if (TER.Voice.VivoxManager.Instance != null)
            {
                TER.Voice.VivoxManager.Instance.LeaveCurrentChannel();
            }

            TypedLobby customLobby = new TypedLobby("MainLobby", LobbyType.Default);
            PhotonNetwork.JoinLobby(customLobby);
        }

        public override void OnCreateRoomFailed(short returnCode, string message)
        {
            Debug.LogError($"Lỗi tạo phòng: {message}");
        }

        public override void OnJoinRoomFailed(short returnCode, string message)
        {
            Debug.LogError($"Lỗi vào phòng: {message}");
        }
    }
}