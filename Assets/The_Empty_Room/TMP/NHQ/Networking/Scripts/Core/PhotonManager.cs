using Photon.Pun;
using Photon.Realtime;
using TER.Auth;
using UnityEngine;

namespace TER.Networking.Core
{
    public class PhotonManager : MonoBehaviourPunCallbacks
    {
        public static PhotonManager Instance { get; private set; }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void Start()
        {
            PhotonNetwork.SendRate = 30;
            PhotonNetwork.SerializationRate = 30;

            PhotonNetwork.NickName = AuthManager.Instance.Username;

            PhotonNetwork.GameVersion = "1.0.0";

            Debug.Log($"[{PhotonNetwork.NickName}] Đang kết nối tới Server Photon.");

            PhotonNetwork.AutomaticallySyncScene = true;
            PhotonNetwork.ConnectUsingSettings();
        }

        public override void OnConnectedToMaster()
        {
            Debug.Log("Kết nối Server thành công! Đang vào Sảnh.");
            TypedLobby customLobby = new TypedLobby("MainLobby", LobbyType.Default);
            PhotonNetwork.JoinLobby(customLobby);
        }

        public override void OnJoinedLobby()
        {
            Debug.Log("Đã vào Sảnh chờ. Sẵn sàng nhận danh sách phòng.");
        }
    }
}