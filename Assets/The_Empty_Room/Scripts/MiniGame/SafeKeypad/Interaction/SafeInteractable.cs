using System;
using System.Collections;
using UnityEngine;
using TER.Interaction;
using TER.Player.Core;
using TER.Player.Input;
using TER.Player.Audio;
using TER.Player.Animation;
using TER.MiniGame.SafeKeypad.UI;
using TER.MiniGame.SafeKeypad.Audio;

namespace TER.MiniGame.SafeKeypad.Interaction
{
    /// <summary>
    /// Gắn trực tiếp lên Két Sắt 3D.
    /// Kế thừa interface IInteractable:
    /// - Khi người chơi nhìn vào két sắt và nhấn E -> Khóa Player & bật giao diện UI Keypad
    /// - Khi nhập đúng 4 số mật khẩu -> Xoay mở cánh cửa két sắt (doorTransform) và spawn chìa khóa (keyPrefab)
    /// - Sau khi mở thành công, két sắt lưu trạng thái (PlayerPrefs) để không mở lại lần nữa
    /// </summary>
    public class SafeInteractable : MonoBehaviour, IInteractable
    {
        [Header("Cấu hình Mật Khẩu & Lưu Trữ")]
        [Tooltip("Mật khẩu 4 số để mở két (mặc định 3482 khớp với vé xe TV)")]
        [SerializeField] private string correctPassword = "3482";

        [Tooltip("Key lưu vào PlayerPrefs để ghi nhớ két sắt đã mở")]
        [SerializeField] private string saveKey = "Safe_Box_Unlocked";

        [Header("Giao diện UI Keypad")]
        [Tooltip("Kéo Prefab hoặc GameObject CanvasSafeKeypad vào đây")]
        [SerializeField] private SafeKeypadUI keypadUI;

        [Header("Cửa Két Sắt (Door Transform)")]
        [Tooltip("Kéo Object Cánh Cửa của két sắt vào đây để script tự động xoay mở")]
        [SerializeField] private Transform doorTransform;

        [Tooltip("Góc xoay mở cửa (Local Euler Angles so với vị trí đóng ban đầu)")]
        [SerializeField] private Vector3 openRotationOffset = new Vector3(0f, -95f, 0f);

        [Tooltip("Thời gian mở cửa (giây)")]
        [SerializeField] private float openDuration = 1.2f;

        [Header("Vật Phẩm Chìa Khóa (Key Item)")]
        [Tooltip("Kéo Prefab Chìa khóa vào đây (vd: Key2.prefab) để spawn ra sau khi mở két")]
        [SerializeField] private GameObject keyPrefab;

        [Tooltip("Vị trí spawn chìa khóa bên trong két sắt")]
        [SerializeField] private Transform keySpawnPoint;

        [Tooltip("Nếu bạn đã đặt sẵn GameObject chìa khóa trong két ở Scene, kéo vào đây (script sẽ kích hoạt SetActive true)")]
        [SerializeField] private GameObject preplacedKeyObject;

        [Header("Âm thanh 3D Két Sắt")]
        [SerializeField] private AudioSource safe3DAudio;
        [SerializeField] private AudioClip doorOpenSound;

        [Header("Nhắc lệnh tương tác (Prompt)")]
        [SerializeField] private string lockedPrompt = "Nhấn E — Nhập Mật Mã Két Sắt";
        [SerializeField] private string openedPrompt = "Két sắt [Đã Mở]";

        [Header("Cheat Codes (Phím tắt Test)")]
        [Tooltip("Cho phép bấm phím '=' 5 lần liên tục để khóa két lại và reset tiến trình")]
        [SerializeField] private bool enableCheatReset = true;

        // Trạng thái runtime
        private bool isUnlocked = false;
        private Quaternion closedLocalRotation;
        private Quaternion targetOpenLocalRotation;
        private GameObject activePlayer;
        private GameObject spawnedKeyInstance;

        // Bộ đếm phím Cheat '='
        private int equalCount = 0;
        private float equalTimer = 0f;

        // Cache player components để khóa/mở khóa an toàn tuyệt đối
        private CharacterController playerCC;
        private PlayerMovementController playerMove;
        private PlayerAnimationController playerAnim;
        private PlayerInputReader playerInput;
        private PlayerAudioController playerAudio;
        private Animator playerAnimator;

        public bool IsUnlocked => isUnlocked;
        public string CorrectPassword => correctPassword;

        public string Prompt
        {
            get
            {
                if (isUnlocked)
                {
                    return openedPrompt;
                }
                return lockedPrompt;
            }
        }

        private void Awake()
        {
            // Kiểm tra trạng thái đã lưu
            if (TER.SaveSystem.SaveAccountScope.GetInt(saveKey, 0) == 1)
            {
                isUnlocked = true;
            }

            // Lưu góc ban đầu của cánh cửa
            if (doorTransform != null)
            {
                closedLocalRotation = doorTransform.localRotation;
                targetOpenLocalRotation = closedLocalRotation * Quaternion.Euler(openRotationOffset);

                // Nếu đã mở từ trước trong game session cũ, giữ nguyên trạng thái mở
                if (isUnlocked)
                {
                    doorTransform.localRotation = targetOpenLocalRotation;
                    if (preplacedKeyObject != null)
                    {
                        preplacedKeyObject.SetActive(true);
                    }
                }
            }

            SetupAudio();
            SetupKeypadUI();

            // Cảnh báo nếu két sắt chưa có Collider để Raycast nhận diện
            if (GetComponent<Collider>() == null && GetComponentInChildren<Collider>() == null)
            {
                Debug.LogWarning($"<color=yellow>[SafeInteractable] '{gameObject.name}' chưa có Collider! Hãy gắn BoxCollider để người chơi có thể nhấn E tương tác.</color>");
            }
        }

        private void Update()
        {
            if (!enableCheatReset) return;

            // Đếm ngược thời gian chờ bấm phím cheat
            if (equalTimer > 0f)
            {
                equalTimer -= Time.unscaledDeltaTime;
                if (equalTimer <= 0f)
                {
                    equalCount = 0;
                }
            }

            // Nhận phím dấu bằng '=' 5 lần (Hỗ trợ cả phím '=' hàng phím chính và Keypad)
            if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadEquals) || (Input.inputString != null && Input.inputString.Contains("=")))
            {
                equalCount++;
                equalTimer = 2.0f; // Reset sau 2 giây nếu không bấm tiếp

                if (equalCount >= 5)
                {
                    equalCount = 0;
                    equalTimer = 0f;
                    CheatResetSafe();
                }
            }
        }

        private void SetupAudio()
        {
            if (safe3DAudio == null)
            {
                safe3DAudio = GetComponent<AudioSource>();
                if (safe3DAudio == null)
                {
                    safe3DAudio = gameObject.AddComponent<AudioSource>();
                }
            }

            safe3DAudio.playOnAwake = false;
            safe3DAudio.spatialBlend = 1f; // Âm thanh 3D định hướng trong phòng
            safe3DAudio.minDistance = 1.5f;
            safe3DAudio.maxDistance = 8f;

            doorOpenSound = SafeAudioSynthesizer.GetSafeUnlockClick(doorOpenSound);
        }

        private void SetupKeypadUI()
        {
            if (keypadUI == null)
            {
                keypadUI = FindObjectOfType<SafeKeypadUI>(true);
            }

            if (keypadUI != null)
            {
                keypadUI.OnVerifyCode += VerifyCode;
                keypadUI.OnCloseRequested += HandleKeypadClosed;
                keypadUI.HideKeypad();
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            // Nếu đã mở thì không cần bật lại keypad
            if (isUnlocked) return false;

            return keypadUI != null && !keypadUI.IsOpen;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context)) return;

            if (context != null && context.Player != null)
            {
                activePlayer = context.Player;
            }

            OpenKeypad();
        }

        public void OpenKeypad()
        {
            if (keypadUI == null)
            {
                Debug.LogWarning("[SafeInteractable] Chưa gán SafeKeypadUI cho Két sắt!");
                return;
            }

            PlayerInteractionLock.OnForceInterrupt -= HandleForceInterrupt;
            PlayerInteractionLock.OnForceInterrupt += HandleForceInterrupt;
            LockPlayer(true);
            keypadUI.ShowKeypad();
        }

        private bool VerifyCode(string enteredCode)
        {
            if (enteredCode == correctPassword)
            {
                // Mật khẩu ĐÚNG -> Bắt đầu mở két sắt!
                UnlockSafe();
                return true;
            }

            return false;
        }

        private void UnlockSafe()
        {
            isUnlocked = true;

            // 1. Lưu lại vào PlayerPrefs
            TER.SaveSystem.SaveAccountScope.SetInt(saveKey, 1);
            PlayerPrefs.Save();

            // 2. Phát âm thanh cơ khí mở chốt két sắt 3D
            if (safe3DAudio != null && doorOpenSound != null)
            {
                safe3DAudio.PlayOneShot(doorOpenSound, 0.9f);
            }

            // 3. Xoay mở cánh cửa két sắt
            if (doorTransform != null)
            {
                StopAllCoroutines();
                StartCoroutine(OpenDoorRoutine());
            }

            // 4. Spawn chìa khóa bên trong két
            SpawnKeyItem();

            Debug.Log($"<color=green><b>[KÉT SẮT]</b> ĐÃ MỞ THÀNH CÔNG VỚI MÃ {correctPassword}! CHÌA KHÓA ĐÃ XUẤT HIỆN.</color>");
        }

        private IEnumerator OpenDoorRoutine()
        {
            Quaternion startRot = doorTransform.localRotation;
            float elapsed = 0f;
            float duration = Mathf.Max(0.1f, openDuration);

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);

                // SmoothStep để mở mượt mà có quán tính
                float smoothT = Mathf.SmoothStep(0f, 1f, t);
                doorTransform.localRotation = Quaternion.Slerp(startRot, targetOpenLocalRotation, smoothT);
                yield return null;
            }

            doorTransform.localRotation = targetOpenLocalRotation;
        }

        private void SpawnKeyItem()
        {
            // Trường hợp 1: Có vật thể đặt sẵn trong Scene
            if (preplacedKeyObject != null)
            {
                preplacedKeyObject.SetActive(true);
                return;
            }

            // Trường hợp 2: Spawn từ Prefab
            if (keyPrefab != null)
            {
                Vector3 spawnPos = (keySpawnPoint != null) ? keySpawnPoint.position : transform.position + transform.forward * 0.3f;
                Quaternion spawnRot = (keySpawnPoint != null) ? keySpawnPoint.rotation : Quaternion.identity;

                spawnedKeyInstance = Instantiate(keyPrefab, spawnPos, spawnRot);
                spawnedKeyInstance.SetActive(true);

                Debug.Log($"<color=cyan>[SafeInteractable] Đã spawn chìa khóa tại {spawnPos}</color>");
            }
        }

        private void HandleForceInterrupt()
        {
            PlayerInteractionLock.OnForceInterrupt -= HandleForceInterrupt;
            if (keypadUI != null && keypadUI.IsOpen)
            {
                keypadUI.HideKeypad();
            }
            LockPlayer(false);
        }

        private void OnDisable()
        {
            PlayerInteractionLock.OnForceInterrupt -= HandleForceInterrupt;
        }

        private void HandleKeypadClosed()
        {
            PlayerInteractionLock.OnForceInterrupt -= HandleForceInterrupt;
            LockPlayer(false);
        }

        /// <summary>
        /// Khóa di chuyển, hoạt ảnh và âm thanh nhân vật an toàn tuyệt đối
        /// </summary>
        private void LockPlayer(bool lockState)
        {
            PlayerInteractionLock.SetBusy(lockState);

            if (activePlayer == null)
            {
                activePlayer = GameObject.FindWithTag("Player");
            }

            if (activePlayer != null)
            {
                if (playerCC == null) playerCC = activePlayer.GetComponent<CharacterController>();
                if (playerMove == null) playerMove = activePlayer.GetComponent<PlayerMovementController>();
                if (playerAnim == null) playerAnim = activePlayer.GetComponent<PlayerAnimationController>();
                if (playerInput == null) playerInput = activePlayer.GetComponentInChildren<PlayerInputReader>();
                if (playerAudio == null) playerAudio = activePlayer.GetComponentInChildren<PlayerAudioController>();
                if (playerAnimator == null) playerAnimator = activePlayer.GetComponentInChildren<Animator>();

                if (lockState)
                {
                    if (playerCC != null) playerCC.enabled = false;

                    if (playerMove != null)
                    {
                        playerMove.ClearFallVelocity();
                        playerMove.enabled = false;
                    }

                    if (playerAnim != null) playerAnim.enabled = false;
                    if (playerInput != null) playerInput.enabled = false;
                    if (playerAudio != null) playerAudio.enabled = false;

                    AudioSource[] audios = activePlayer.GetComponentsInChildren<AudioSource>();
                    for (int i = 0; i < audios.Length; i++)
                    {
                        if (audios[i] != null && audios[i].isPlaying) audios[i].Stop();
                    }

                    if (playerAnimator != null)
                    {
                        playerAnimator.SetFloat("Speed", 0f);
                        playerAnimator.SetBool("IsCrouching", false);
                        playerAnimator.SetBool("IsMovingBackward", false);
                        playerAnimator.Play("Locomotion", 0, 0f);
                        playerAnimator.Update(0f);
                    }
                }
                else
                {
                    if (playerCC != null) playerCC.enabled = true;
                    if (playerMove != null) playerMove.enabled = true;
                    if (playerAnim != null) playerAnim.enabled = true;
                    if (playerInput != null) playerInput.enabled = true;
                    if (playerAudio != null) playerAudio.enabled = true;
                }
            }

            if (lockState)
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

        /// <summary>
        /// Cho phép thiết lập mật khẩu động từ code khác
        /// </summary>
        public void SetCorrectPassword(string newPassword)
        {
            if (!string.IsNullOrEmpty(newPassword))
            {
                correctPassword = newPassword;
            }
        }

        /// <summary>
        /// Cheat: Bấm '=' 5 lần liên tục để reset két sắt, đóng cửa lại và yêu cầu nhập mật khẩu lại
        /// </summary>
        [ContextMenu("Cheat Reset Safe (=====)")]
        public void CheatResetSafe()
        {
            // 1. Xóa trạng thái trong PlayerPrefs
            TER.SaveSystem.SaveAccountScope.DeleteKey(saveKey);
            PlayerPrefs.Save();
            isUnlocked = false;

            // 2. Đóng cửa két sắt mượt mà
            if (doorTransform != null)
            {
                StopAllCoroutines();
                StartCoroutine(CloseDoorRoutine());
            }

            // 3. Ẩn hoặc hủy chìa khóa đã spawn
            if (preplacedKeyObject != null)
            {
                preplacedKeyObject.SetActive(false);
            }

            if (spawnedKeyInstance != null)
            {
                Destroy(spawnedKeyInstance);
                spawnedKeyInstance = null;
            }

            // 4. Nếu UI Keypad đang mở thì đóng lại và mở khóa chuột
            if (keypadUI != null && keypadUI.IsOpen)
            {
                keypadUI.HideKeypad();
                LockPlayer(false);
            }

            // 5. Phát âm thanh chốt khóa
            if (safe3DAudio != null && doorOpenSound != null)
            {
                safe3DAudio.PlayOneShot(doorOpenSound, 0.7f);
            }

            Debug.Log("<color=yellow><b>[CHEAT ===== KÍCH HOẠT]</b> ĐÃ KHÓA LẠI KÉT SẮT & RESET TIẾN TRÌNH! BẠN CẦN NHẬP LẠI MẬT MÃ ĐỂ MỞ.</color>");
        }

        private IEnumerator CloseDoorRoutine()
        {
            Quaternion startRot = doorTransform.localRotation;
            float elapsed = 0f;
            float duration = Mathf.Max(0.1f, openDuration * 0.7f);

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float smoothT = Mathf.SmoothStep(0f, 1f, t);
                doorTransform.localRotation = Quaternion.Slerp(startRot, closedLocalRotation, smoothT);
                yield return null;
            }

            doorTransform.localRotation = closedLocalRotation;
        }

        /// <summary>
        /// Reset két sắt về trạng thái đóng (cho test/debug)
        /// </summary>
        [ContextMenu("Reset Safe Progress")]
        public void ResetSafeProgress()
        {
            TER.SaveSystem.SaveAccountScope.DeleteKey(saveKey);
            PlayerPrefs.Save();
            isUnlocked = false;
            if (doorTransform != null)
            {
                doorTransform.localRotation = closedLocalRotation;
            }
            Debug.Log("<color=yellow>[SafeInteractable] Đã Reset tiến trình két sắt về ban đầu.</color>");
        }

        [ContextMenu("Test Open Safe Door (Preview)")]
        public void TestOpenSafeDoor()
        {
            if (doorTransform != null)
            {
                if (closedLocalRotation == default) closedLocalRotation = doorTransform.localRotation;
                doorTransform.localRotation = closedLocalRotation * Quaternion.Euler(openRotationOffset);
            }
        }

        [ContextMenu("Test Close Safe Door (Preview)")]
        public void TestCloseSafeDoor()
        {
            if (doorTransform != null)
            {
                if (closedLocalRotation == default) closedLocalRotation = doorTransform.localRotation;
                doorTransform.localRotation = closedLocalRotation;
            }
        }
    }
}
