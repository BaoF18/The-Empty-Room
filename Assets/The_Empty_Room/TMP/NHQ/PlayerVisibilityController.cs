using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace TER.Player.Visibility
{
    public class PlayerVisibilityController : NetworkBehaviour
    {
        [Header("Cấu hình Hiển thị (Kéo các mesh muốn GIẤU vào đây)")]
        [SerializeField] private List<Renderer> bodyPartsToHide = new List<Renderer>();

        [Header("Thành phần cần tắt của người chơi khác")]
        [SerializeField] private Camera playerCamera;
        [SerializeField] private AudioListener audioListener;

        [Header("Các Script điều khiển (Tắt ở Sảnh & Tắt ở máy người khác)")]
        [Tooltip("Kéo PlayerInputReader, PlayerMovementController, PlayerCameraController, PlayerAnimationController vào đây")]
        [SerializeField] private List<MonoBehaviour> controlScripts = new List<MonoBehaviour>();

        [Header("Trạng thái Game")]
        public bool isInLobby = false;

        private void Start()
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            {
                ApplyVisibility();
            }
        }

        public override void OnNetworkSpawn()
        {
            isInLobby = true;
            ApplyVisibility();

            if (isInLobby)
            {
                int maxPlayers = 4;
                int playerIndex = (int)(OwnerClientId % (ulong)maxPlayers);
                float spacing = 2f;
                float xPos = (playerIndex * spacing) - ((maxPlayers - 1) * spacing / 2f);

                var cc = GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;

                transform.position = new Vector3(xPos, 0f, 0f);
                transform.rotation = Quaternion.Euler(0, 180, 0);

                if (cc != null) cc.enabled = true;
            }
        }

        public void SetLobbyState(bool inLobby)
        {
            isInLobby = inLobby;
            ApplyVisibility();
        }

        public void ApplyVisibility()
        {
            bool isLocal = true;
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && IsSpawned)
            {
                isLocal = IsOwner;
            }

            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>(true);
            if (audioListener == null) audioListener = GetComponentInChildren<AudioListener>(true);

            // 1. XỬ LÝ BODY MESH
            foreach (Renderer part in bodyPartsToHide)
            {
                if (part != null)
                {
                    if (isInLobby) part.enabled = true;
                    else part.enabled = !isLocal;
                }
            }

            // 2. XỬ LÝ CAMERA & AUDIO
            if (isInLobby)
            {
                if (playerCamera != null)
                {
                    playerCamera.enabled = false;
                    playerCamera.gameObject.SetActive(false);
                }
                if (audioListener != null) audioListener.enabled = false;
            }
            else
            {
                if (playerCamera != null)
                {
                    if (isLocal) playerCamera.gameObject.SetActive(true);
                    playerCamera.enabled = isLocal;
                }
                if (audioListener != null) audioListener.enabled = isLocal;
            }

            // 3. XỬ LÝ SCRIPT ĐIỀU KHIỂN & CHARACTER CONTROLLER
            // Chỉ bật điều khiển khi: ĐÃ VÀO MAP (!isInLobby) VÀ LÀ NHÂN VẬT CỦA MÌNH (isLocal)
            bool canControl = !isInLobby && isLocal;

            foreach (MonoBehaviour script in controlScripts)
            {
                if (script != null)
                {
                    script.enabled = canControl;
                }
            }

            var cc = GetComponent<CharacterController>();
            if (cc != null)
            {
                // Ở sảnh vẫn bật CC để đứng trên sàn, vào Map chỉ bật cho nhân vật của mình
                cc.enabled = isInLobby || isLocal;
            }

            // 4. XỬ LÝ CON TRỎ CHUỘT (CHỈ ÁP DỤNG CHO MÁY CỦA MÌNH)
            if (isLocal)
            {
                if (isInLobby)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                else
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }
    }
}