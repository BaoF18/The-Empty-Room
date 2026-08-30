using Photon.Pun;
using TMPro;
using UnityEngine;

namespace TER.Player.Core
{
    public class PlayerNetworkSync : MonoBehaviourPun, IPunObservable
    {
        [Header("Smooth Sync Settings")]
        public float positionLerpRate = 15f;
        public float rotationLerpRate = 15f;
        public float snapDistance = 3f;
        
        [Header("UI Name Tag")]
        public TextMeshProUGUI nameText;

        private Vector3 networkPosition;
        private Quaternion networkRotation;
        private CharacterController cc;

        private bool firstPacketReceived = false;

        void Awake()
        {
            if (!photonView.IsMine)
            {
                cc = GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
            }
        }

        void Start()
        {
            if (nameText != null && photonView.Owner != null)
            {
                nameText.text = photonView.Owner.NickName;

                if (photonView.IsMine)
                {
                    nameText.text = $"<color=#00FF00>{nameText.text} (Bạn)</color>";
                }
            }
        }

        void Update()
        {
            // CHỈ DI CHUYỂN KHI ĐÃ CÓ TỌA ĐỘ TỪ MẠNG TRẢ VỀ
            if (!photonView.IsMine && firstPacketReceived)
            {
                float distance = Vector3.Distance(transform.position, networkPosition);

                if (distance > snapDistance)
                {
                    transform.position = networkPosition;
                    transform.rotation = networkRotation;
                }
                else if (distance > 0.01f) 
                {
                    float speed = Mathf.Max(positionLerpRate, distance * 5f);

                    transform.position = Vector3.MoveTowards(transform.position, networkPosition, Time.deltaTime * speed);
                    transform.rotation = Quaternion.Lerp(transform.rotation, networkRotation, Time.deltaTime * rotationLerpRate);
                }
            }
        }

        void LateUpdate()
        {
            // 2. HIỆU ỨNG BILLBOARD
            if (nameText != null && Camera.main != null)
            {
                nameText.transform.parent.rotation = Camera.main.transform.rotation;
            }
        }

        public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
        {
            if (stream.IsWriting)
            {
                stream.SendNext(transform.position);
                stream.SendNext(transform.rotation);
            }
            else
            {
                networkPosition = (Vector3)stream.ReceiveNext();
                networkRotation = (Quaternion)stream.ReceiveNext();

                if (!firstPacketReceived)
                {
                    transform.position = networkPosition;
                    transform.rotation = networkRotation;
                    firstPacketReceived = true;
                }
            }
        }
    }
}