using Photon.Pun;
using TMPro;
using UnityEngine;

namespace TER.TDKHOA.Multiplayer
{
    public class PlayerNetworkSync : MonoBehaviourPun, IPunObservable
    {
        public float positionLerpRate = 15f;
        public float rotationLerpRate = 15f;
        public float snapDistance = 3f;
        public TextMeshProUGUI nameText;

        private Vector3 networkPosition;
        private Quaternion networkRotation;
        private bool firstPacketReceived;

        private void Awake()
        {
            if (!photonView.IsMine && TryGetComponent(out CharacterController controller))
                controller.enabled = false;
        }

        private void Start()
        {
            if (nameText == null || photonView.Owner == null)
                return;
            nameText.text = photonView.IsMine
                ? $"<color=#00FF00>{photonView.Owner.NickName} (Bạn)</color>"
                : photonView.Owner.NickName;
        }

        private void Update()
        {
            if (photonView.IsMine || !firstPacketReceived)
                return;

            float distance = Vector3.Distance(transform.position, networkPosition);
            if (distance > snapDistance)
            {
                transform.SetPositionAndRotation(networkPosition, networkRotation);
                return;
            }

            float speed = Mathf.Max(positionLerpRate, distance * 5f);
            transform.position = Vector3.MoveTowards(transform.position, networkPosition, Time.deltaTime * speed);
            transform.rotation = Quaternion.Lerp(transform.rotation, networkRotation, Time.deltaTime * rotationLerpRate);
        }

        private void LateUpdate()
        {
            if (nameText != null && Camera.main != null)
                nameText.transform.parent.rotation = Camera.main.transform.rotation;
        }

        public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
        {
            if (stream.IsWriting)
            {
                stream.SendNext(transform.position);
                stream.SendNext(transform.rotation);
                return;
            }

            networkPosition = (Vector3)stream.ReceiveNext();
            networkRotation = (Quaternion)stream.ReceiveNext();
            if (!firstPacketReceived)
            {
                transform.SetPositionAndRotation(networkPosition, networkRotation);
                firstPacketReceived = true;
            }
        }
    }
}
