using System;
using System.Collections;
using System.Collections.Generic;
using TER.Combat;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace TER.MiniGame.Casino
{
    /// <summary>
    /// Bộ điều khiển trung tâm của Minigame Casino Bar-777:
    /// - Quản lý số coin từ PlayerPrefs (mỗi lần gạt tốn 3 coin)
    /// - Điều khiển 3 cột quay (Reels)
    /// - Xử lý tính thưởng:
    ///   * 3 Coin -> Nhận 12 Coin
    ///   * 2 Coin -> Nhận 5 Coin
    ///   * 3 Item -> Nhận 5 Item rơi ra khay
    ///   * 2 Item -> Nhận 3 Item rơi ra khay
    ///   * Không trúng -> Nhận an ủi 2 Coin
    /// - Phát đầy đủ âm thanh cần gạt, lúc quay, khi dừng và khi nhận thưởng
    /// </summary>
    public class CasinoGame : MonoBehaviour
    {
        [Header("Cấu hình Kinh tế & Coin")]
        [Tooltip("Key lưu trữ coin trong PlayerPrefs")]
        [SerializeField] private string playerPrefsCoinKey = "Player_Coins";

        [Tooltip("Số coin khởi đầu nếu chưa từng lưu PlayerPrefs (dành cho test)")]
        [SerializeField] private int defaultCoins = 30;

        [Tooltip("Chi phí mỗi lần quay")]
        [SerializeField] private int spinCost = 3;

        [Header("Tỷ lệ thưởng (Cố định)")]
        [SerializeField] private int rewardCoin3Match = 12;
        [SerializeField] private int rewardCoin2Match = 5;
        [SerializeField] private int rewardItem3Match = 5;
        [SerializeField] private int rewardItem2Match = 3;
        [SerializeField] private int rewardNoMatchConsolation = 2;

        [Header("Danh sách Biểu tượng (Symbols)")]
        [Tooltip("Danh sách các biểu tượng Coin và Items có thể xuất hiện trên guồng quay")]
        [SerializeField] private List<CasinoSymbolDefinition> availableSymbols = new List<CasinoSymbolDefinition>();

        [Header("Tham chiếu Giao diện (UI)")]
        [SerializeField] private CasinoUIController uiController;

        [Tooltip("Kéo GameObject chứa CasinoLeverHandle HOẶC kéo trực tiếp Slider vào ô Lever Slider bên dưới")]
        [SerializeField] private CasinoLeverHandle leverHandle;

        [Tooltip("Kéo thẳng UI Slider vào đây nếu chưa gắn script CasinoLeverHandle")]
        [SerializeField] private Slider leverSlider;

        [SerializeField] private CasinoReel[] reels = new CasinoReel[3];

        [Header("Khay nhả vật phẩm 3D")]
        [SerializeField] private CasinoRewardDropper rewardDropper;

        [Header("Âm thanh (Audio Clips)")]
        [Tooltip("Âm thanh khi kéo cần gạt")]
        [SerializeField] private AudioClip leverPullClip;

        [Tooltip("Âm thanh sẵn sàng / click trước khi quay")]
        [SerializeField] private AudioClip readyClip;

        [Tooltip("Âm thanh vòng xoay liên tục khi các cuộn đang lăn")]
        [SerializeField] private AudioClip spinningLoopClip;

        [Tooltip("Âm thanh 'Tạch' khi từng cuộn phanh lại")]
        [SerializeField] private AudioClip reelStopClip;

        [Tooltip("Âm thanh kết quả khi trúng 3 biểu tượng (Jackpot lớn)")]
        [SerializeField] private AudioClip win3MatchClip;

        [Tooltip("Âm thanh kết quả khi trúng 2 biểu tượng")]
        [SerializeField] private AudioClip win2MatchClip;

        [Tooltip("Âm thanh an ủi khi không trúng (nhận 2 coin)")]
        [SerializeField] private AudioClip noMatchClip;

        [Tooltip("Âm thanh cảnh báo khi không đủ 3 coin để chơi")]
        [SerializeField] private AudioClip notEnoughCoinsClip;

        [Header("Nguồn phát âm thanh độc lập")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioSource loopAudioSource;

        public event Action OnGameClosed;

        private int currentCoins;
        private bool isSpinning;
        private bool awaitingSpinConfirm;

        public bool IsGameOpen => uiController != null && uiController.gameObject.activeInHierarchy;
        public int CurrentCoins => currentCoins;

        private bool IsNetworkMode =>
            NetworkManager.Singleton != null &&
            NetworkManager.Singleton.IsListening &&
            CombatFloorDirector.Instance != null &&
            CombatFloorDirector.Instance.IsSpawned;

        private void Awake()
        {
            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();
                if (audioSource == null)
                    audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
            }

            if (loopAudioSource == null)
            {
                loopAudioSource = gameObject.AddComponent<AudioSource>();
                loopAudioSource.playOnAwake = false;
                loopAudioSource.loop = true;
            }

            // Tự động nhận diện hoặc thêm CasinoLeverHandle từ Slider nếu người chơi kéo trực tiếp Slider
            ResolveLeverReference();

            // Tự động tìm UIController nếu chưa gán
            if (uiController == null)
            {
                uiController = GetComponent<CasinoUIController>();
                if (uiController == null)
                    uiController = GetComponentInChildren<CasinoUIController>(true);
            }

            // Tự động tìm RewardDropper nếu chưa gán
            if (rewardDropper == null)
            {
                rewardDropper = FindObjectOfType<CasinoRewardDropper>();
            }

            // Đọc số coin từ PlayerPrefs
            currentCoins = PlayerPrefs.GetInt(playerPrefsCoinKey, defaultCoins);

            if (uiController != null)
            {
                uiController.UpdateCoinDisplay(currentCoins);
                uiController.OnCloseRequested += HandleUIClose;
            }

            if (leverHandle != null)
            {
                leverHandle.OnLeverPulled += HandleLeverPulled;
            }

            // Khởi tạo 3 cột cuộn
            if (reels != null)
            {
                foreach (var reel in reels)
                {
                    if (reel != null)
                        reel.Initialize(availableSymbols);
                }
            }
        }

        private void ResolveLeverReference()
        {
            if (leverHandle == null && leverSlider != null)
            {
                leverHandle = leverSlider.GetComponent<CasinoLeverHandle>();
                if (leverHandle == null)
                {
                    leverHandle = leverSlider.gameObject.AddComponent<CasinoLeverHandle>();
                }
            }

            if (leverHandle == null)
            {
                leverHandle = GetComponentInChildren<CasinoLeverHandle>(true);
            }
        }

        private void Start()
        {
            // Để trống, không tắt Canvas ở đây
        }

        private void OnEnable()
        {
            CombatFloorDirector.OnCasinoSpinApproved += HandleNetworkSpinApproved;
            CombatFloorDirector.OnCasinoRewardDroppedSynced += HandleNetworkRewardSynced;
            if (CombatFloorDirector.Instance != null)
                CombatFloorDirector.Instance.StateChanged += RefreshCoinsFromDirector;
        }

        private void OnDisable()
        {
            CombatFloorDirector.OnCasinoSpinApproved -= HandleNetworkSpinApproved;
            CombatFloorDirector.OnCasinoRewardDroppedSynced -= HandleNetworkRewardSynced;
            if (CombatFloorDirector.Instance != null)
                CombatFloorDirector.Instance.StateChanged -= RefreshCoinsFromDirector;
        }

        private void RefreshCoinsFromDirector()
        {
            if (!IsNetworkMode) return;
            currentCoins = CombatFloorDirector.Instance.teamCoins.Value;
            uiController?.UpdateCoinDisplay(currentCoins);
        }

        public void OpenGame()
        {
            currentCoins = IsNetworkMode
                ? CombatFloorDirector.Instance.teamCoins.Value
                : PlayerPrefs.GetInt(playerPrefsCoinKey, defaultCoins);

            if (uiController != null)
            {
                uiController.UpdateCoinDisplay(currentCoins);
                uiController.OpenUI();
            }

            // Phát readyClip trong UI
            if (audioSource != null)
            {
                audioSource.Stop();
                audioSource.loop = false;
                audioSource.spatialBlend = 0f; // 2D rót thẳng vào tai người chơi khi mở UI

                if (readyClip != null)
                {
                    audioSource.clip = readyClip;
                    audioSource.Play();
                }
            }
        }

        private void HandleUIClose()
        {
            // Tắt ngay lập tức readyClip hoặc bất kỳ âm thanh nào đang phát khi bấm ESC hoặc Close [X]
            if (audioSource != null && audioSource.isPlaying)
            {
                audioSource.Stop();
            }

            if (loopAudioSource != null && loopAudioSource.isPlaying)
            {
                loopAudioSource.Stop();
            }

            OnGameClosed?.Invoke();
        }

        /// <summary>
        /// Xử lý sự kiện kéo cần gạt của người chơi
        /// </summary>
        private void HandleLeverPulled()
        {
            if (isSpinning || awaitingSpinConfirm) return;

            // Xóa trắng kết quả cũ ngay khi người chơi kéo cần quay lượt mới
            uiController?.ClearMessage();

            // Kiểm tra đủ 3 coin không
            if (currentCoins < spinCost)
            {
                PlaySound(notEnoughCoinsClip);
                if (uiController != null)
                {
                    uiController.ShowMessage($"CẦN {spinCost} COIN ĐỂ QUAY!", new Color(1f, 0.3f, 0.3f), 2.5f);
                }
                return;
            }

            if (IsNetworkMode)
            {
                awaitingSpinConfirm = true;
                if (leverHandle != null) leverHandle.SetLocked(true);
                CombatFloorDirector.Instance.RequestCasinoSpinServerRpc(spinCost, NetworkManager.Singleton.LocalClientId);
                return;
            }

            // Trừ 3 coin và lưu PlayerPrefs (Offline)
            DeductCoins(spinCost);
            PlaySound(leverPullClip);

            StartCoroutine(ExecuteSpinRoutine());
        }

        private void HandleNetworkSpinApproved(bool approved, int newBalance, ulong targetClientId)
        {
            awaitingSpinConfirm = false;
            currentCoins = newBalance;
            uiController?.UpdateCoinDisplay(currentCoins);

            if (!approved)
            {
                if (leverHandle != null) leverHandle.SetLocked(false);
                PlaySound(notEnoughCoinsClip);
                uiController?.ShowMessage($"CẦN {spinCost} COIN ĐỂ QUAY!", new Color(1f, 0.3f, 0.3f), 2.5f);
                return;
            }

            PlaySound(leverPullClip);
            StartCoroutine(ExecuteSpinRoutine());
        }

        private IEnumerator ExecuteSpinRoutine()
        {
            isSpinning = true;
            if (leverHandle != null)
                leverHandle.SetLocked(true);

            // Bật âm thanh quay lặp lại
            if (spinningLoopClip != null && loopAudioSource != null)
            {
                loopAudioSource.clip = spinningLoopClip;
                loopAudioSource.Play();
            }

            // Chọn ngẫu nhiên kết quả cho 3 cuộn dựa trên danh sách symbols
            CasinoSymbolDefinition[] finalResults = new CasinoSymbolDefinition[3];
            for (int i = 0; i < 3; i++)
            {
                finalResults[i] = PickRandomSymbol();
            }

            // Quay lần lượt từng cuộn với thời gian dừng so le (1.2s, 1.8s, 2.4s)
            float baseDuration = 1.2f;
            float step = 0.55f;
            int stoppedReelsCount = 0;

            for (int i = 0; i < reels.Length; i++)
            {
                int reelIndex = i;
                float duration = baseDuration + (i * step);

                reels[i].SpinTo(finalResults[i], duration, () =>
                {
                    PlaySound(reelStopClip);
                    stoppedReelsCount++;
                });
            }

            // Đợi cả 3 cuộn dừng hẳn
            while (stoppedReelsCount < reels.Length)
            {
                yield return null;
            }

            // Dừng âm thanh quay
            if (loopAudioSource != null && loopAudioSource.isPlaying)
            {
                loopAudioSource.Stop();
            }

            yield return new WaitForSecondsRealtime(0.2f);

            // Tính toán và trao phần thưởng
            EvaluateResults(finalResults[0], finalResults[1], finalResults[2]);

            isSpinning = false;
            if (leverHandle != null)
                leverHandle.SetLocked(false);
        }

        /// <summary>
        /// So khớp 3 biểu tượng và trao thưởng theo quy tắc
        /// </summary>
        private void EvaluateResults(CasinoSymbolDefinition s1, CasinoSymbolDefinition s2, CasinoSymbolDefinition s3)
        {
            if (s1 == null || s2 == null || s3 == null)
            {
                AwardConsolationCoins();
                return;
            }

            // Trường hợp 1: Nối trúng cả 3 biểu tượng cùng loại (3-of-a-kind)
            if (s1.symbolId == s2.symbolId && s2.symbolId == s3.symbolId)
            {
                if (s1.rewardType == CasinoRewardType.Coin)
                {
                    AddCoins(rewardCoin3Match);
                    PlaySound(win3MatchClip);
                    uiController?.ShowWinMessage($"WIN x{rewardCoin3Match} COIN", new Color(1f, 0.85f, 0.1f));
                }
                else
                {
                    // Rơi 5 vật phẩm vào khay
                    DropItems(s1, rewardItem3Match);
                    PlaySound(win3MatchClip);
                    string itemName = !string.IsNullOrEmpty(s1.displayName) ? s1.displayName : s1.symbolId;
                    uiController?.ShowWinMessage($"WIN x{rewardItem3Match} {itemName.ToUpper()}", new Color(0.2f, 1f, 0.4f));
                }
                return;
            }

            // Trường hợp 2: Nối trúng 2 biểu tượng trên hàng
            CasinoSymbolDefinition matchedPair = null;
            if (s1.symbolId == s2.symbolId || s1.symbolId == s3.symbolId)
                matchedPair = s1;
            else if (s2.symbolId == s3.symbolId)
                matchedPair = s2;

            if (matchedPair != null)
            {
                if (matchedPair.rewardType == CasinoRewardType.Coin)
                {
                    AddCoins(rewardCoin2Match);
                    PlaySound(win2MatchClip);
                    uiController?.ShowWinMessage($"WIN x{rewardCoin2Match} COIN", new Color(1f, 0.9f, 0.2f));
                }
                else
                {
                    // Rơi 3 vật phẩm vào khay
                    DropItems(matchedPair, rewardItem2Match);
                    PlaySound(win2MatchClip);
                    string itemName = !string.IsNullOrEmpty(matchedPair.displayName) ? matchedPair.displayName : matchedPair.symbolId;
                    uiController?.ShowWinMessage($"WIN x{rewardItem2Match} {itemName.ToUpper()}", new Color(0.3f, 0.9f, 1f));
                }
                return;
            }

            // Trường hợp 3: Không trúng cái nào -> Giải an ủi nhận 2 coin
            AwardConsolationCoins();
        }

        private void AwardConsolationCoins()
        {
            AddCoins(rewardNoMatchConsolation);
            PlaySound(noMatchClip);
            uiController?.ShowWinMessage($"WIN x{rewardNoMatchConsolation} COIN", new Color(0.9f, 0.9f, 0.9f));
        }

        private void DropItems(CasinoSymbolDefinition symbol, int amount)
        {
            if (rewardDropper == null || symbol == null)
            {
                Debug.LogWarning("[CasinoGame] Chưa gán CasinoRewardDropper hoặc Symbol!");
                return;
            }

            if (IsNetworkMode)
            {
                CombatFloorDirector.Instance.RequestSpawnCasinoRewardServerRpc(
                    symbol.symbolId,
                    rewardDropper.transform.position,
                    amount);
                return;
            }

            rewardDropper.DropRewardItems(symbol.item3DPrefab, amount);
        }

        private void HandleNetworkRewardSynced(string symbolId, Vector3 dropperPos, int amount, int seed)
        {
            if (rewardDropper == null) return;
            if (Vector3.Distance(rewardDropper.transform.position, dropperPos) > 1.5f) return;

            for (int i = 0; i < availableSymbols.Count; i++)
            {
                if (availableSymbols[i] != null && availableSymbols[i].symbolId == symbolId)
                {
                    rewardDropper.DropRewardItemsDeterministic(availableSymbols[i].item3DPrefab, amount, seed);
                    break;
                }
            }
        }

        private void DeductCoins(int amount)
        {
            currentCoins = Mathf.Max(0, currentCoins - amount);
            SaveCoins();
            uiController?.UpdateCoinDisplay(currentCoins);
        }

        private void AddCoins(int amount)
        {
            if (IsNetworkMode)
            {
                CombatFloorDirector.Instance.AddCasinoTeamCoinsServerRpc(amount);
                return;
            }

            currentCoins += amount;
            SaveCoins();
            uiController?.UpdateCoinDisplay(currentCoins);
        }

        private void SaveCoins()
        {
            PlayerPrefs.SetInt(playerPrefsCoinKey, currentCoins);
            PlayerPrefs.Save();
        }

        private CasinoSymbolDefinition PickRandomSymbol()
        {
            if (availableSymbols == null || availableSymbols.Count == 0)
                return null;

            // Tính tổng trọng số
            int totalWeight = 0;
            foreach (var s in availableSymbols)
            {
                totalWeight += Mathf.Max(1, s.weight);
            }

            int roll = UnityEngine.Random.Range(0, totalWeight);
            int running = 0;
            foreach (var s in availableSymbols)
            {
                running += Mathf.Max(1, s.weight);
                if (roll < running)
                    return s;
            }

            return availableSymbols[UnityEngine.Random.Range(0, availableSymbols.Count)];
        }

        private void PlaySound(AudioClip clip)
        {
            if (clip == null) return;

            // Ưu tiên phát qua AudioManager nếu dự án đang có
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySFX_2D(clip);
            }
            else if (audioSource != null)
            {
                audioSource.PlayOneShot(clip);
            }
        }
    }
}
