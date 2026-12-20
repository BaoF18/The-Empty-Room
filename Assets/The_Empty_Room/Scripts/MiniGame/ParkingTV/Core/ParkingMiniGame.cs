using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using TER.Player.Core;
using TER.Player.Input;
using TER.Player.Audio;
using TER.Player.Animation;
using TER.MiniGame.ParkingTV.Audio;
using TER.MiniGame.ParkingTV.UI;

namespace TER.MiniGame.ParkingTV.Core
{
    /// <summary>
    /// Điều khiển trung tâm Minigame Đỗ Xe trên TV:
    /// - Quản lý Canvas, khóa/mở khóa di chuyển Player (CharacterController & PlayerInteractionLock)
    /// - Nhận phím [Tab] để thoát ra ngoài game
    /// - Hiển thị nhiệm vụ (Task UI) và huy hiệu nút Tab góc trên bên phải
    /// - Kiểm tra trạng thái đã hoàn thành (PlayerPrefs): Nếu đã hoàn thành, nhấn E chỉ hiện Vé đỗ xe chứa Mật khẩu
    /// - Mật khẩu 4 số (mặc định 3482) thiết lập tự do trên Inspector
    /// </summary>
    public class ParkingMiniGame : MonoBehaviour
    {
        [Header("Cấu hình Mật Khẩu & Lưu Trữ")]
        [Tooltip("Mật khẩu 4 chữ số được in trên vé (vd: 3482)")]
        [SerializeField] private string parkingPassword = "3482";

        [Tooltip("Key lưu vào PlayerPrefs để nhớ trạng thái đã đỗ xe xong")]
        [SerializeField] private string saveKey = "TV_Parking_Completed";

        [Header("Cheat Codes (Phím tắt Test)")]
        [Tooltip("Cho phép bấm 0000 để Reset chơi lại, bấm 9999 để Thắng ngay")]
        [SerializeField] private bool enableCheatCodes = true;

        [Header("Vị trí xuất phát của xe")]
        [SerializeField] private Vector2 carStartLocalPos = new Vector2(-260f, -170f);
        [SerializeField] private float carStartAngle = 0f;

        [Header("Tham chiếu các thành phần")]
        [SerializeField] private TopDownCarController carController;
        [SerializeField] private ParkingSlotTrigger parkingSlot;
        [SerializeField] private ParkingTicketUI ticketUI;

        [Header("Giao diện UI")]
        [Tooltip("Panel chứa toàn bộ màn chơi đua xe")]
        [SerializeField] private GameObject gameplayPanel;

        [Tooltip("UI hiển thị Nhiệm vụ (Task Header)")]
        [SerializeField] private GameObject taskBanner;

        [Tooltip("UI huy hiệu phím [TAB] Thoát ở góc trên bên phải")]
        [SerializeField] private GameObject tabExitBadge;
        [SerializeField] private Button tabExitButton;

        [Header("Âm thanh Minigame")]
        [SerializeField] private AudioSource bgmAudioSource;
        [SerializeField] private AudioSource sfxAudioSource;

        [Tooltip("Nhạc nền Arcade (để trống sẽ tự động phát chiptune giả lập)")]
        [SerializeField] private AudioClip arcadeBgmClip;

        [Tooltip("Âm lượng nhạc nền Minigame")]
        [Range(0f, 1f)]
        [SerializeField] private float bgmVolume = 0.5f;

        [Tooltip("Âm thanh chuông khi đỗ xe thành công")]
        [SerializeField] private AudioClip successChimeClip;

        // Trạng thái runtime
        private GameObject activePlayer;
        private CharacterController playerCC;
        private PlayerMovementController playerMove;
        private PlayerAnimationController playerAnim;
        private PlayerInputReader playerInput;
        private PlayerAudioController playerAudio;
        private Animator playerAnimator;
        private bool isGameOpen = false;

        // Bộ đếm phím Cheat
        private int zeroCount = 0;
        private float zeroTimer = 0f;
        private int nineCount = 0;
        private float nineTimer = 0f;

        public bool IsGameOpen => isGameOpen;
        public bool IsCompleted => TER.SaveSystem.SaveAccountScope.GetInt(saveKey, 0) == 1;
        public string ParkingPassword => parkingPassword;

        public event Action OnGameClosed;
        public event Action<string> OnMiniGameCompleted;

        private void Awake()
        {
            // Tách Canvas khỏi cha nếu bị kéo làm con của vật thể 3D để không bị méo góc nhìn
            if (transform.parent != null)
            {
                transform.SetParent(null, false);
            }
            transform.localScale = Vector3.one;
            transform.localRotation = Quaternion.identity;

            Canvas canvas = GetComponent<Canvas>();
            if (canvas != null)
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                if (canvas.sortingOrder < 150)
                {
                    canvas.sortingOrder = 160;
                }
            }

            if (tabExitButton != null)
            {
                tabExitButton.onClick.AddListener(CloseGame);
            }

            if (parkingSlot != null)
            {
                parkingSlot.OnParkingSuccess += HandleParkingSuccess;
            }

            SetupAudio();
        }

        private void SetupAudio()
        {
            if (bgmAudioSource == null)
            {
                bgmAudioSource = gameObject.AddComponent<AudioSource>();
            }
            bgmAudioSource.playOnAwake = false;
            bgmAudioSource.loop = true; // Luôn bật Loop lặp lại liên tục cho nhạc nền
            bgmAudioSource.spatialBlend = 0f; // 2D âm thanh nổi UI

            if (sfxAudioSource == null)
            {
                sfxAudioSource = gameObject.AddComponent<AudioSource>();
            }
            sfxAudioSource.playOnAwake = false;
            sfxAudioSource.loop = false;
            sfxAudioSource.spatialBlend = 0f;

            // Nếu người chơi kéo bài hát vào AudioSource của Canvas mà quên kéo vào ô Arcade Bgm Clip
            if (arcadeBgmClip == null && bgmAudioSource.clip != null)
            {
                arcadeBgmClip = bgmAudioSource.clip;
            }

            if (successChimeClip == null && sfxAudioSource.clip != null)
            {
                successChimeClip = sfxAudioSource.clip;
            }

            arcadeBgmClip = ParkingAudioSynthesizer.GetArcadeBGM(arcadeBgmClip);
            successChimeClip = ParkingAudioSynthesizer.GetSuccessChime(successChimeClip);
        }

        private void Update()
        {
            if (!isGameOpen) return;

            // Người chơi nhấn TAB (hoặc Escape) để thoát
            if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.Escape))
            {
                CloseGame();
                return;
            }

            HandleCheatCodes();
        }

        /// <summary>
        /// Xử lý Cheat Code: Bấm 0 bốn lần (0000) để Reset, bấm 9 bốn lần (9999) để Thắng ngay
        /// </summary>
        private void HandleCheatCodes()
        {
            if (!enableCheatCodes) return;

            // Bộ đếm thời gian giữa các lần bấm phím (quá 1.8s không bấm số tiếp theo thì reset)
            if (zeroTimer > 0f)
            {
                zeroTimer -= Time.unscaledDeltaTime;
                if (zeroTimer <= 0f) zeroCount = 0;
            }

            if (nineTimer > 0f)
            {
                nineTimer -= Time.unscaledDeltaTime;
                if (nineTimer <= 0f) nineCount = 0;
            }

            // 1. CHEAT RESET: Nhấn số 0 bốn lần (Hỗ trợ cả phím số hàng trên và Numpad)
            if (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Keypad0))
            {
                nineCount = 0;
                zeroCount++;
                zeroTimer = 1.8f;

                if (zeroCount >= 4)
                {
                    zeroCount = 0;
                    zeroTimer = 0f;
                    CheatResetGame();
                }
            }

            // 2. CHEAT WIN: Nhấn số 9 bốn lần (Hỗ trợ cả phím số hàng trên và Numpad)
            if (Input.GetKeyDown(KeyCode.Alpha9) || Input.GetKeyDown(KeyCode.Keypad9))
            {
                zeroCount = 0;
                nineCount++;
                nineTimer = 1.8f;

                if (nineCount >= 4)
                {
                    nineCount = 0;
                    nineTimer = 0f;
                    CheatWinGame();
                }
            }
        }

        /// <summary>
        /// Cheat 0000: Xóa lưu PlayerPrefs, đưa về trạng thái chưa đỗ xe và bật lại màn chơi
        /// </summary>
        public void CheatResetGame()
        {
            ResetProgress();

            // Ẩn vé đỗ xe nếu đang mở
            if (ticketUI != null)
            {
                ticketUI.HideTicket();
            }

            // Mở lại giao diện lái xe đỗ xe
            if (gameplayPanel != null) gameplayPanel.SetActive(true);
            if (taskBanner != null) taskBanner.SetActive(true);
            if (tabExitBadge != null) tabExitBadge.SetActive(true);

            if (parkingSlot != null)
            {
                parkingSlot.ResetSlot();
            }

            if (carController != null)
            {
                carController.ResetCar(carStartLocalPos, carStartAngle);
            }

            // Bật lại BGM
            if (bgmAudioSource != null && arcadeBgmClip != null)
            {
                bgmAudioSource.clip = arcadeBgmClip;
                bgmAudioSource.loop = true;
                bgmAudioSource.volume = bgmVolume;
                bgmAudioSource.Play();
            }

            Debug.Log("<color=cyan><b>[CHEAT 0000 KÍCH HOẠT]</b> ĐÃ RESET TIẾN TRÌNH! BẠN CÓ THỂ CHƠI LẠI TỪ ĐẦU.</color>");
        }

        /// <summary>
        /// Cheat 9999: Thắng ngay lập tức và hiện vé đỗ xe chứa mật khẩu
        /// </summary>
        public void CheatWinGame()
        {
            HandleParkingSuccess();
            Debug.Log("<color=green><b>[CHEAT 9999 KÍCH HOẠT]</b> ĐỖ XE THÀNH CÔNG TỨC THÌ! MẬT KHẨU ĐÃ ĐƯỢC HIỂN THỊ TRÊN VÉ.</color>");
        }

        /// <summary>
        /// Mở Minigame khi người chơi nhấn E vào TV
        /// </summary>
        public void OpenGame(GameObject player)
        {
            isGameOpen = true;
            activePlayer = player;
            gameObject.SetActive(true);

            // 1. Khóa di chuyển người chơi & mở chuột
            LockPlayer(true);

            // 2. Kiểm tra nếu ĐÃ HOÀN THÀNH từ trước:
            if (IsCompleted)
            {
                // Chỉ hiển thị vé đỗ xe chứa mật khẩu, không cho chơi lại
                if (gameplayPanel != null) gameplayPanel.SetActive(false);
                if (taskBanner != null) taskBanner.SetActive(false);
                if (tabExitBadge != null) tabExitBadge.SetActive(true);

                if (ticketUI != null)
                {
                    ticketUI.ShowTicket(parkingPassword);
                }
                return;
            }

            // 3. Nếu CHƯA HOÀN THÀNH: Bắt đầu màn chơi đỗ xe
            if (gameplayPanel != null) gameplayPanel.SetActive(true);
            if (taskBanner != null) taskBanner.SetActive(true);
            if (tabExitBadge != null) tabExitBadge.SetActive(true);

            if (ticketUI != null)
            {
                ticketUI.HideTicket();
            }

            if (parkingSlot != null)
            {
                parkingSlot.ResetSlot();
            }

            if (carController != null)
            {
                carController.ResetCar(carStartLocalPos, carStartAngle);
            }

            // Phát nhạc nền (Đảm bảo Loop lặp lại vô tận)
            if (bgmAudioSource != null && arcadeBgmClip != null)
            {
                bgmAudioSource.clip = arcadeBgmClip;
                bgmAudioSource.loop = true;
                bgmAudioSource.volume = bgmVolume;
                bgmAudioSource.Play();
            }
        }

        /// <summary>
        /// Xử lý khi xe đỗ chuẩn vào ô vàng đủ 1 giây
        /// </summary>
        private void HandleParkingSuccess()
        {
            // 1. Lưu lại vào PlayerPrefs (chỉ cho phép đỗ thành công 1 lần duy nhất)
            TER.SaveSystem.SaveAccountScope.SetInt(saveKey, 1);
            PlayerPrefs.Save();

            // 2. Dừng nhạc nền & phát chuông chiến thắng
            if (bgmAudioSource != null)
            {
                bgmAudioSource.Stop();
            }

            if (sfxAudioSource != null && successChimeClip != null)
            {
                sfxAudioSource.PlayOneShot(successChimeClip, 0.8f);
            }

            // 3. Khóa điều khiển xe
            if (carController != null)
            {
                carController.SetControlEnabled(false);
            }

            // 4. Chuyển cảnh sang Vé Đỗ Xe (Parking Ticket)
            if (ticketUI != null)
            {
                ticketUI.ShowTicket(parkingPassword);
            }

            if (taskBanner != null)
            {
                taskBanner.SetActive(false);
            }

            Debug.Log($"<color=green>[ParkingMiniGame] ĐỖ XE THÀNH CÔNG! Mật khẩu là: {parkingPassword}</color>");
            OnMiniGameCompleted?.Invoke(parkingPassword);
        }

        /// <summary>
        /// Đóng game, trả lại quyền điều khiển cho Player
        /// </summary>
        public void CloseGame()
        {
            isGameOpen = false;

            // Dừng nhạc và âm thanh
            if (bgmAudioSource != null && bgmAudioSource.isPlaying)
            {
                bgmAudioSource.Stop();
            }

            if (carController != null)
            {
                carController.SetControlEnabled(false);
            }

            // Mở khóa cho Player
            LockPlayer(false);

            gameObject.SetActive(false);
            OnGameClosed?.Invoke();
        }

        private void OnDisable()
        {
            if (isGameOpen)
            {
                CloseGame();
            }
        }

        private void LockPlayer(bool lockState)
        {
            // 1. Khóa hệ thống tương tác & camera
            PlayerInteractionLock.SetBusy(lockState);

            // 2. Tự động tìm Player nếu chưa có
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
                    // Tắt CharacterController để chống trôi/rơi nhân vật
                    if (playerCC != null) playerCC.enabled = false;

                    // Tắt PlayerMovementController & triệt tiêu vận tốc rơi
                    if (playerMove != null)
                    {
                        playerMove.ClearFallVelocity();
                        playerMove.enabled = false;
                    }

                    // Tắt PlayerAnimationController để không ghi đè giá trị Speed mỗi frame
                    if (playerAnim != null) playerAnim.enabled = false;

                    // Tắt PlayerInputReader để các phím W A S D khi lái xe không kích hoạt di chuyển/ngồi của nhân vật
                    if (playerInput != null) playerInput.enabled = false;

                    // Tắt PlayerAudioController
                    if (playerAudio != null) playerAudio.enabled = false;

                    // Dừng toàn bộ âm thanh chân/bước đi đang phát dở
                    AudioSource[] activeAudios = activePlayer.GetComponentsInChildren<AudioSource>();
                    for (int i = 0; i < activeAudios.Length; i++)
                    {
                        if (activeAudios[i] != null && activeAudios[i].isPlaying)
                        {
                            activeAudios[i].Stop();
                        }
                    }

                    // Đưa Animator về trạng thái đứng im (Idle / Locomotion) ngay lập tức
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
                    // Bật lại bình thường khi thoát minigame
                    if (playerCC != null) playerCC.enabled = true;
                    if (playerMove != null) playerMove.enabled = true;
                    if (playerAnim != null) playerAnim.enabled = true;
                    if (playerInput != null) playerInput.enabled = true;
                    if (playerAudio != null) playerAudio.enabled = true;
                }
            }

            // 3. Quản lý con trỏ chuột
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
        /// Cho phép thiết lập mật khẩu động từ code khác nếu cần
        /// </summary>
        public void SetParkingPassword(string newCode)
        {
            if (!string.IsNullOrEmpty(newCode))
            {
                parkingPassword = newCode;
            }
        }

        /// <summary>
        /// Reset tiến trình game (chủ yếu dùng để debug/test lại)
        /// </summary>
        public void ResetProgress()
        {
            TER.SaveSystem.SaveAccountScope.DeleteKey(saveKey);
            PlayerPrefs.Save();
            Debug.Log("<color=yellow>[ParkingMiniGame] Đã reset tiến trình game đỗ xe.</color>");
        }
    }
}

