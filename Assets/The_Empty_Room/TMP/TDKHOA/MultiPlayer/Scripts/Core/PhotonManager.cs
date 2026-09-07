using Photon.Pun;
using Photon.Realtime;
using TER.Auth;
using UnityEngine;

namespace TER.TDKHOA.Multiplayer
{
    public class PhotonManager : MonoBehaviourPunCallbacks
    {
        private void Start()
        {
            PhotonNetwork.SendRate = 30;
            PhotonNetwork.SerializationRate = 30;
            PhotonNetwork.AutomaticallySyncScene = true;

            if (AuthManager.Instance != null)
                PhotonNetwork.NickName = AuthManager.Instance.Username;

            PhotonNetwork.GameVersion = "1.0.0";

            if (!PhotonNetwork.IsConnected)
                PhotonNetwork.ConnectUsingSettings();
            else if (PhotonNetwork.IsConnectedAndReady && !PhotonNetwork.InLobby && !PhotonNetwork.InRoom)
                JoinMainLobby();
        }

        public override void OnConnectedToMaster()
        {
            if (!PhotonNetwork.InLobby && !PhotonNetwork.InRoom)
                JoinMainLobby();
        }

        private static void JoinMainLobby()
        {
            PhotonNetwork.JoinLobby(new TypedLobby("MainLobby", LobbyType.Default));
        }
    }
}
