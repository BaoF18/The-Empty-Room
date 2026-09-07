using Photon.Pun;
using UnityEngine;

namespace TER.TDKHOA.Multiplayer
{
    public class MultiplayerGameManager : MonoBehaviour
    {
        [SerializeField] private Transform spawnPoint;

        private void Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;

            if (PhotonNetwork.IsConnectedAndReady)
            {
                Vector3 position = spawnPoint != null ? spawnPoint.position : new Vector3(0f, 2f, 0f);
                PhotonNetwork.Instantiate("TDKHOA/Player", position, Quaternion.identity);
            }
        }
    }
}
