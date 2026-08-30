using UnityEngine;
using Photon.Pun;

namespace TER.Gameplay
{
    public class GameManager : MonoBehaviour
    {
        [Tooltip("Điểm sinh ra nhân vật")]
        public Transform spawnPoint;

        void Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;

            if (PhotonNetwork.IsConnectedAndReady)
            {
                Vector3 pos = spawnPoint != null ? spawnPoint.position : new Vector3(0, 2f, 0);

                PhotonNetwork.Instantiate("Player", pos, Quaternion.identity);
            }
        }
    }
}