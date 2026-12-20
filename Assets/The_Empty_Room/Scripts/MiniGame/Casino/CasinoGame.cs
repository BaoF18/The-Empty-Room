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
    /// - Quản lý số coin từ CombatFloorDirector (Multiplayer) hoặc PlayerPrefs (Singleplayer)
    /// - Chi phí quay: 2 coin (khớp hoàn toàn với giao diện UI Cost: 2)
    /// - Điều khiển 3 cột quay (Reels)
    /// - Xử lý tính thưởng:
    ///   * 3 Coin -> Nhận 12 Coin
    ///   * 2 Coin -> Nhận 5 Coin
    ///   * 3 Item -> Nhận 5 Item rơi ra khay
    ///   * 2 Item -> Nhận 3 Item rơi ra khay
    ///   * Không trúng -> Nhận an ủi 2 Coin
    /// - Tự động reset và mở khóa cần gạt mỗi lần mở máy, chống kẹt 100%.
    /// - Cơ chế Timeout ServerRpc an toàn: nếu mất mạng không lo bị treo cần gạt.
    /// </summary>
    public class CasinoGame : MonoBehaviour
    {
        [Header("Cấu hình Kinh tế & Coin")]
        [Tooltip("Key lưu trữ coin trong PlayerPrefs")]
        [SerializeField] private string playerPrefsCoinKey = "Player_Coins";

        [Tooltip("Số coin khởi đầu nếu chưa từng lưu PlayerPrefs (dành cho test)")]
        [SerializeField] private int defaultCoins = 30;

        [Tooltip("Chi phí mỗi lần quay")]
        [SerializeField] private int spinCost = 2;

        [Header("Tỷ lệ thưởng (Cố định)")]
        [SerializeField] private int rewardCoin3Match = 12;
        [SerializeField] private int rewardCoin2Match = 5;
        [SerializeField] private int rewardItem3Match = 5;
        [SerializeField] private int rewardItem2Match = 3;
        [SerializeField] private int rewardNoMatchConsolation = 2;

        [Serializable]
        public class SymbolEntry
        {
            [Tooltip("Định nghĩa biểu tượng quay thưởng")]
            public CasinoSymbolDefinition symbol;

            [Tooltip("BoxCollider khay riêng cho biểu tượng này (để trống đối với Coin hoặc nếu dùng khay mặc định)")]
            public BoxCollider trayCollider;
        }

        [Header("Danh sách Biểu tượng (Symbols)")]
        [Tooltip("Danh sách các biểu tượng Coin và Items có thể xuất hiện trên guồng quay kèm khay rơi tương ứng")]
        [SerializeField] private List<SymbolEntry> symbolEntries = new List<SymbolEntry>();

        private readonly List<CasinoSymbolDefinition> availableSymbols = new List<CasinoSymbolDefinition>();

        [Header("Tham chiếu Giao diện (UI)")]
        [SerializeField] private CasinoUIController uiController;

        [Tooltip("Kéo GameObject chứa CasinoLeverHandle HOẶC kéo trực tiếp Slider vào ô Lever Slider bên dưới")]
        [SerializeField] private CasinoLeverHandle leverHandle;

        [Tooltip("Kéo thẳng UI Slider vào đây nếu chưa gắn script CasinoLeverHandle")]
        [SerializeField] private Slider leverSlider;

        [SerializeField] private CasinoReel[] reels = new CasinoReel[3];

        [Header("Khay nhả vật phẩm 3D")]
        [Tooltip("Khay mặc định (fallback) nếu biểu tượng chưa được gán khay riêng")]
        [SerializeField] private CasinoRewardDropper rewardDropper;

        private readonly Dictionary<string, CasinoRewardDropper> symbolDropperMap =
            new Dictionary<string, CasinoRewardDropper>(StringComparer.OrdinalIgnoreCase);
        private CasinoMachineInteractable cachedMachineInteractable;
        private bool symbolDroppersInitialized;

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

        [Tooltip("Âm thanh cảnh báo khi không đủ coin để chơi")]
        [SerializeField] private AudioClip notEnoughCoinsClip;

        [Header("Nguồn phát âm thanh độc lập")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioSource loopAudioSource;

        [Header("Audio Settings Routing")]
        [Tooltip("AudioManager channel controlling Casino spin & result sound effects (default: SFX).")]
        [SerializeField] private AudioType sfxAudioType = AudioType.SFX;
        [Range(0f, 1f)]
        [SerializeField] private float sfxBaseVolume = 1f;
        [Range(0f, 1f)]
        [SerializeField] private float spinningLoopBaseVolume = 1f;

        public event Action OnGameClosed;

        private int currentCoins;
        private bool isSpinning;
        private bool awaitingSpinConfirm;
        private Coroutine confirmTimeoutCoroutine;

        public bool IsGameOpen => uiController != null && uiController.gameObject.activeInHierarchy;
        public int CurrentCoins => currentCoins;
        public int SpinCost => IsNetworkMode ? CombatFloorDirector.AuthoritativeCasinoSpinCost : spinCost;
        public AudioClip WorldSpinCueClip => leverPullClip;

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
            audioSource.spatialBlend = 0f;
            audioSource.volume = 1f;

            if (loopAudioSource == null)
            {
                loopAudioSource = gameObject.AddComponent<AudioSource>();
                loopAudioSource.playOnAwake = false;
                loopAudioSource.loop = true;
            }
            loopAudioSource.spatialBlend = 0f;
            UpdateAudioVolumes();

            ResolveLeverReference();

            if (uiController == null)
            {
                uiController = GetComponent<CasinoUIController>();
                if (uiController == null)
                    uiController = GetComponentInChildren<CasinoUIController>(true);
            }

            if (rewardDropper == null)
            {
                rewardDropper = FindObjectOfType<CasinoRewardDropper>();
            }

            currentCoins = TER.SaveSystem.SaveAccountScope.GetInt(playerPrefsCoinKey, defaultCoins);

            if (uiController != null)
            {
                uiController.UpdateCoinDisplay(currentCoins);
                uiController.OnCloseRequested += HandleUIClose;
            }

            EnsureSymbolsLoaded();
            InitializeReels();
            InitializeSymbolDroppers();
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

            if (leverHandle != null)
            {
                leverHandle.OnLeverPulled -= HandleLeverPulled;
                leverHandle.OnLeverPulled += HandleLeverPulled;
            }
        }

        /// <summary>
        /// Exports valid multiplayer Casino symbols configured on this CasinoGame (even while inactive)
        /// so CombatFloorDirector on Server always has the exact 5-item pool.
        /// </summary>
        public void CollectConfiguredSymbols(List<CasinoSymbolDefinition> destination, HashSet<string> seenIds)
        {
            if (destination == null || seenIds == null || symbolEntries == null)
                return;

            for (int i = 0; i < symbolEntries.Count; i++)
            {
                SymbolEntry entry = symbolEntries[i];
                if (entry == null || entry.symbol == null)
                    continue;

                if (CombatFloorDirector.IsAllowedMultiplayerCasinoSymbol(entry.symbol) &&
                    seenIds.Add(entry.symbol.symbolId))
                {
                    destination.Add(entry.symbol);
                }
            }
        }

        private void EnsureSymbolsLoaded()
        {
            availableSymbols.Clear();
            bool networkMode = IsNetworkMode;
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (symbolEntries != null)
            {
                symbolEntries.RemoveAll(e =>
                    e == null ||
                    e.symbol == null ||
                    e.symbol.icon == null ||
                    string.Equals(e.symbol.symbolId, "oil", StringComparison.OrdinalIgnoreCase));

                for (int i = 0; i < symbolEntries.Count; i++)
                {
                    CasinoSymbolDefinition sym = symbolEntries[i].symbol;
                    if (networkMode && !CombatFloorDirector.IsAllowedMultiplayerCasinoSymbol(sym))
                        continue;

                    if (!string.IsNullOrEmpty(sym.symbolId) && seenIds.Add(sym.symbolId))
                    {
                        availableSymbols.Add(sym);
                    }
                }
            }

            // Ensure all 5 multiplayer symbols (or fallback symbols offline) are loaded so reels never miss an icon.
            int minRequired = networkMode ? 5 : 3;
            if (availableSymbols.Count < minRequired)
            {
                if (symbolEntries == null) symbolEntries = new List<SymbolEntry>();
                CasinoSymbolDefinition[] loaded = Resources.FindObjectsOfTypeAll<CasinoSymbolDefinition>();
                foreach (var sym in loaded)
                {
                    if (sym == null || sym.icon == null) continue;
                    if (string.Equals(sym.symbolId, "oil", StringComparison.OrdinalIgnoreCase)) continue;
                    if (networkMode && !CombatFloorDirector.IsAllowedMultiplayerCasinoSymbol(sym)) continue;

                    if (!string.IsNullOrEmpty(sym.symbolId) && seenIds.Add(sym.symbolId))
                    {
                        availableSymbols.Add(sym);
                        if (!symbolEntries.Exists(e => e != null && e.symbol == sym))
                            symbolEntries.Add(new SymbolEntry { symbol = sym });
                    }
                }
            }
        }

        private void InitializeReels()
        {
            if (reels == null || reels.Length == 0 || reels[0] == null)
            {
                reels = GetComponentsInChildren<CasinoReel>(true);
            }

            if (reels != null)
            {
                foreach (var reel in reels)
                {
                    if (reel != null)
                        reel.Initialize(availableSymbols);
                }
            }
        }

        private CombatFloorDirector subscribedDirector;

        private void OnEnable()
        {
            CombatFloorDirector.OnCasinoSpinApproved += HandleNetworkSpinApproved;
            CombatFloorDirector.OnCasinoSpinRejected += HandleNetworkSpinRejected;
            CombatFloorDirector.OnCasinoRewardDroppedSynced += HandleNetworkRewardSynced;
            AudioManager.OnVolumeChanged += UpdateAudioVolumes;
            AudioGameSettingsManager.OnAudioSettingsChanged += UpdateAudioVolumes;
            UpdateAudioVolumes();
            EnsureDirectorSubscription();
        }

        private void Start()
        {
            EnsureDirectorSubscription();
        }

        private void OnDisable()
        {
            CombatFloorDirector.OnCasinoSpinApproved -= HandleNetworkSpinApproved;
            CombatFloorDirector.OnCasinoSpinRejected -= HandleNetworkSpinRejected;
            CombatFloorDirector.OnCasinoRewardDroppedSynced -= HandleNetworkRewardSynced;
            AudioManager.OnVolumeChanged -= UpdateAudioVolumes;
            AudioGameSettingsManager.OnAudioSettingsChanged -= UpdateAudioVolumes;
            if (subscribedDirector != null)
            {
                subscribedDirector.StateChanged -= RefreshCoinsFromDirector;
                subscribedDirector = null;
            }
        }

        private void EnsureDirectorSubscription()
        {
            CombatFloorDirector current = CombatFloorDirector.Instance;
            if (current == null || subscribedDirector == current)
                return;

            if (subscribedDirector != null)
                subscribedDirector.StateChanged -= RefreshCoinsFromDirector;

            subscribedDirector = current;
            subscribedDirector.StateChanged += RefreshCoinsFromDirector;
            RefreshCoinsFromDirector();
        }

        private void RefreshCoinsFromDirector()
        {
            if (!IsNetworkMode) return;
            currentCoins = CombatFloorDirector.Instance.teamCoins.Value;
            uiController?.UpdateCoinDisplay(currentCoins);

            bool serverSpinning = CombatFloorDirector.Instance.casinoSpinning.Value;
            if (!isSpinning && !awaitingSpinConfirm && leverHandle != null)
            {
                if (serverSpinning)
                    leverHandle.SetLocked(true);
                else
                    leverHandle.ResetToDefault();
            }
        }

        public void OpenGame()
        {
            EnsureDirectorSubscription();
            ResolveLeverReference();
            EnsureSymbolsLoaded();
            InitializeReels();

            // Reset toàn bộ cờ trạng thái, khóa cần gạt nếu máy đang quay ở phía Server
            isSpinning = false;
            awaitingSpinConfirm = false;
            if (confirmTimeoutCoroutine != null)
            {
                StopCoroutine(confirmTimeoutCoroutine);
                confirmTimeoutCoroutine = null;
            }

            bool serverBusy = IsNetworkMode && CombatFloorDirector.Instance.casinoSpinning.Value;
            if (leverHandle != null)
            {
                if (serverBusy) leverHandle.SetLocked(true);
                else leverHandle.ResetToDefault();
            }
            else if (leverSlider != null)
            {
                leverSlider.interactable = !serverBusy;
                leverSlider.value = 0f;
            }

            currentCoins = IsNetworkMode
                ? CombatFloorDirector.Instance.teamCoins.Value
                : TER.SaveSystem.SaveAccountScope.GetInt(playerPrefsCoinKey, defaultCoins);

            if (uiController != null)
            {
                uiController.UpdateCoinDisplay(currentCoins);
                uiController.OpenUI();
            }

            // Âm thanh chào mừng
            if (audioSource != null)
            {
                audioSource.Stop();
                audioSource.loop = false;
                audioSource.spatialBlend = 0f;

                if (readyClip != null)
                {
                    audioSource.clip = readyClip;
                    audioSource.Play();
                }
            }
        }

        private void HandleUIClose()
        {
            if (confirmTimeoutCoroutine != null)
            {
                StopCoroutine(confirmTimeoutCoroutine);
                confirmTimeoutCoroutine = null;
            }
            awaitingSpinConfirm = false;

            if (audioSource != null && audioSource.isPlaying)
            {
                audioSource.Stop();
            }

            if (loopAudioSource != null && loopAudioSource.isPlaying)
            {
                loopAudioSource.Stop();
            }

            if (leverHandle != null)
            {
                leverHandle.ResetToDefault();
            }

            OnGameClosed?.Invoke();
        }

        /// <summary>
        /// Xử lý sự kiện kéo cần gạt của người chơi
        /// </summary>
        private void HandleLeverPulled()
        {
            if (isSpinning || awaitingSpinConfirm) return;

            uiController?.ClearMessage();

            if (IsNetworkMode && CombatFloorDirector.Instance.casinoSpinning.Value)
            {
                PlaySound(notEnoughCoinsClip);
                uiController?.ShowMessage("MÁY ĐANG QUAY, VUI LÒNG CHỜ!", new Color(1f, 0.7f, 0.2f), 2.0f);
                leverHandle?.SetLocked(true);
                return;
            }

            int activeCost = SpinCost;

            // Kiểm tra đủ coin không
            if (currentCoins < activeCost)
            {
                PlaySound(notEnoughCoinsClip);
                if (uiController != null)
                {
                    uiController.ShowMessage($"CẦN {activeCost} COIN ĐỂ QUAY!", new Color(1f, 0.3f, 0.3f), 2.5f);
                }
                leverHandle?.ResetToDefault();
                return;
            }

            if (IsNetworkMode)
            {
                awaitingSpinConfirm = true;
                leverHandle?.SetLocked(true);

                if (confirmTimeoutCoroutine != null)
                    StopCoroutine(confirmTimeoutCoroutine);
                confirmTimeoutCoroutine = StartCoroutine(NetworkConfirmTimeoutRoutine(3.5f));

                CombatFloorDirector.Instance.RequestCasinoSpinServerRpc(activeCost, NetworkManager.Singleton.LocalClientId);
                return;
            }

            // Trừ coin và lưu PlayerPrefs (Offline)
            DeductCoins(activeCost);
            PlaySound(leverPullClip);

            StartCoroutine(ExecuteSpinRoutine());
        }

        private IEnumerator NetworkConfirmTimeoutRoutine(float timeout)
        {
            yield return new WaitForSecondsRealtime(timeout);
            if (awaitingSpinConfirm)
            {
                Debug.LogWarning("[CasinoGame] Hết thời gian chờ phản hồi Server (Timeout) -> Tự động nhả cần gạt.");
                awaitingSpinConfirm = false;
                leverHandle?.ResetToDefault();
                uiController?.ShowMessage("MÁY CHỦ BẬN, HÃY THỬ LẠI!", new Color(1f, 0.6f, 0.2f), 2.5f);
            }
            confirmTimeoutCoroutine = null;
        }

        private void HandleNetworkSpinRejected(byte reason, int currentBalance)
        {
            if (confirmTimeoutCoroutine != null)
            {
                StopCoroutine(confirmTimeoutCoroutine);
                confirmTimeoutCoroutine = null;
            }

            awaitingSpinConfirm = false;
            currentCoins = currentBalance;
            uiController?.UpdateCoinDisplay(currentCoins);

            bool serverBusy = IsNetworkMode && CombatFloorDirector.Instance.casinoSpinning.Value;
            if (serverBusy || reason == CombatFloorDirector.CasinoRejectMachineBusy)
            {
                leverHandle?.SetLocked(true);
                PlaySound(notEnoughCoinsClip);
                uiController?.ShowMessage("MÁY ĐANG QUAY, VUI LÒNG CHỜ!", new Color(1f, 0.7f, 0.2f), 2.0f);
                return;
            }

            leverHandle?.ResetToDefault();
            PlaySound(notEnoughCoinsClip);

            string msg = reason == CombatFloorDirector.CasinoRejectNotEnoughCoins
                ? $"CẦN {SpinCost} COIN ĐỂ QUAY!"
                : "KHÔNG THỂ QUAY LÚC NÀY!";
            uiController?.ShowMessage(msg, new Color(1f, 0.3f, 0.3f), 2.5f);
        }

        private void HandleNetworkSpinApproved(bool approved, int newBalance, ulong rollerClientId, string s1, string s2, string s3, int dropSeed)
        {
            if (confirmTimeoutCoroutine != null)
            {
                StopCoroutine(confirmTimeoutCoroutine);
                confirmTimeoutCoroutine = null;
            }

            awaitingSpinConfirm = false;
            currentCoins = newBalance;
            uiController?.UpdateCoinDisplay(currentCoins);

            if (!approved)
            {
                HandleNetworkSpinRejected(CombatFloorDirector.CasinoRejectNotEnoughCoins, newBalance);
                return;
            }

            // If this client currently has the Casino UI open (whether requester or watching teammate),
            // synchronize the reel spin animation to stop on the exact 3 Server-chosen symbols.
            if (!IsGameOpen)
                return;

            if (isSpinning)
                return;

            EnsureSymbolsLoaded();
            PlaySound(leverPullClip);

            CasinoSymbolDefinition sym1 = availableSymbols.Find(s => s != null && string.Equals(s.symbolId, s1, StringComparison.OrdinalIgnoreCase));
            CasinoSymbolDefinition sym2 = availableSymbols.Find(s => s != null && string.Equals(s.symbolId, s2, StringComparison.OrdinalIgnoreCase));
            CasinoSymbolDefinition sym3 = availableSymbols.Find(s => s != null && string.Equals(s.symbolId, s3, StringComparison.OrdinalIgnoreCase));
            if (sym1 == null && availableSymbols.Count > 0) sym1 = availableSymbols[0];
            if (sym2 == null && availableSymbols.Count > 0) sym2 = availableSymbols[0];
            if (sym3 == null && availableSymbols.Count > 0) sym3 = availableSymbols[0];

            StartCoroutine(ExecuteSpinRoutine(new CasinoSymbolDefinition[] { sym1, sym2, sym3 }));
        }

        private IEnumerator ExecuteSpinRoutine(CasinoSymbolDefinition[] serverResults = null)
        {
            isSpinning = true;
            if (leverHandle != null)
                leverHandle.SetLocked(true);

            // Bật âm thanh quay lặp lại
            if (spinningLoopClip != null && loopAudioSource != null)
            {
                loopAudioSource.clip = spinningLoopClip;
                loopAudioSource.volume = GetEffectiveSfxVolume(spinningLoopBaseVolume);
                loopAudioSource.Play();
            }

            // Chọn kết quả cho 3 cuộn: Ưu tiên kết quả do Server quyết định (Multiplayer), fallback ngẫu nhiên (Singleplayer)
            CasinoSymbolDefinition[] finalResults = new CasinoSymbolDefinition[3];
            if (serverResults != null && serverResults.Length == 3)
            {
                finalResults[0] = serverResults[0];
                finalResults[1] = serverResults[1];
                finalResults[2] = serverResults[2];
            }
            else
            {
                for (int i = 0; i < 3; i++)
                {
                    finalResults[i] = PickRandomSymbol();
                }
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
                leverHandle.ResetToDefault();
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

        private void InitializeSymbolDroppers()
        {
            symbolDroppersInitialized = true;
            symbolDropperMap.Clear();

            if (symbolEntries == null) return;

            for (int i = 0; i < symbolEntries.Count; i++)
            {
                SymbolEntry entry = symbolEntries[i];
                if (entry == null || entry.symbol == null || entry.trayCollider == null)
                    continue;

                // Coin rewards are added directly to currency rather than spawned in trays.
                if (entry.symbol.rewardType == CasinoRewardType.Coin)
                    continue;

                if (!entry.trayCollider.TryGetComponent<CasinoRewardDropper>(out var dropper))
                {
                    dropper = entry.trayCollider.gameObject.AddComponent<CasinoRewardDropper>();
                }
                dropper.ConfigureDropArea(entry.trayCollider, makeTrigger: true);

                symbolDropperMap[entry.symbol.symbolId] = dropper;
            }
        }

        public CasinoRewardDropper ResolveDropperForSymbol(CasinoSymbolDefinition symbol)
        {
            return GetDropperForSymbol(symbol);
        }

        private CasinoRewardDropper GetDropperForSymbol(CasinoSymbolDefinition symbol)
        {
            // Lazy-init so Server resolves droppers cleanly even if CanvasCasino is still inactive (SetActive(false)).
            if (!symbolDroppersInitialized)
            {
                InitializeSymbolDroppers();
            }

            if (symbol != null &&
                !string.IsNullOrEmpty(symbol.symbolId) &&
                symbolDropperMap.TryGetValue(symbol.symbolId, out var customDropper) &&
                customDropper != null)
            {
                return customDropper;
            }

            // Auto-resolve to the dedicated left/right side tray on SlotMachine.prefab.
            if (cachedMachineInteractable == null)
            {
                cachedMachineInteractable = FindFirstObjectByType<CasinoMachineInteractable>(FindObjectsInactive.Include);
            }

            if (cachedMachineInteractable != null && symbol != null)
            {
                CasinoRewardDropper sideTrayDropper = cachedMachineInteractable.ResolveTrayDropperForSymbol(symbol.symbolId);
                if (sideTrayDropper != null)
                    return sideTrayDropper;
            }

            return rewardDropper;
        }

        private void DropItems(CasinoSymbolDefinition symbol, int amount)
        {
            CasinoRewardDropper targetDropper = GetDropperForSymbol(symbol);
            if (targetDropper == null || symbol == null)
            {
                Debug.LogWarning("[CasinoGame] Chưa gán CasinoRewardDropper hoặc Symbol!");
                return;
            }

            if (IsNetworkMode)
            {
                // Ở chế độ Multiplayer, Server đã tự động xử lý thả vật phẩm và đồng bộ cho tất cả người chơi
                return;
            }

            targetDropper.DropRewardItems(symbol.item3DPrefab, amount);
        }

        private void HandleNetworkRewardSynced(string symbolId, Vector3 dropPos, int count, int seed)
        {
            if (Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsServer) return;
            CasinoSymbolDefinition symbol = availableSymbols.Find(s => s != null && s.symbolId == symbolId);
            CasinoRewardDropper targetDropper = GetDropperForSymbol(symbol);
            if (targetDropper == null) return;

            if (symbol != null && symbol.item3DPrefab != null)
            {
                targetDropper.DropRewardItemsDeterministic(symbol.item3DPrefab, count, seed);
            }
        }

        private void DeductCoins(int amount)
        {
            if (IsNetworkMode) return;

            currentCoins = Mathf.Max(0, currentCoins - amount);
            SaveCoins();
            uiController?.UpdateCoinDisplay(currentCoins);
        }

        private void AddCoins(int amount)
        {
            if (IsNetworkMode)
            {
                // Ở chế độ Multiplayer, Server đã tự động cộng coin vào teamCoins
                RefreshCoinsFromDirector();
                return;
            }

            currentCoins += amount;
            SaveCoins();
            uiController?.UpdateCoinDisplay(currentCoins);
        }

        private void SaveCoins()
        {
            TER.SaveSystem.SaveAccountScope.SetInt(playerPrefsCoinKey, currentCoins);
            PlayerPrefs.Save();
        }

        private CasinoSymbolDefinition PickRandomSymbol()
        {
            if (availableSymbols == null || availableSymbols.Count == 0)
                return null;

            int totalWeight = 0;
            foreach (var s in availableSymbols)
            {
                if (s != null && s.icon != null)
                    totalWeight += Mathf.Max(1, s.weight);
            }

            if (totalWeight <= 0) return availableSymbols[0];

            int roll = UnityEngine.Random.Range(0, totalWeight);
            int running = 0;
            foreach (var s in availableSymbols)
            {
                if (s == null || s.icon == null) continue;
                running += Mathf.Max(1, s.weight);
                if (roll < running)
                    return s;
            }

            return availableSymbols[UnityEngine.Random.Range(0, availableSymbols.Count)];
        }

        private void UpdateAudioVolumes()
        {
            if (loopAudioSource != null)
            {
                loopAudioSource.volume = GetEffectiveSfxVolume(spinningLoopBaseVolume);
            }
        }

        private float GetEffectiveSfxVolume(float baseVolume)
        {
            float clampedBase = Mathf.Clamp01(baseVolume);
            if (AudioManager.Instance != null)
            {
                return AudioManager.Instance.GetFinalVolume(sfxAudioType) * clampedBase;
            }

            float master = PlayerPrefs.GetFloat("Vol_Master", 1f);
            float channelVol = sfxAudioType == AudioType.Master
                ? 1f
                : PlayerPrefs.GetFloat("Vol_" + sfxAudioType, 1f);
            return Mathf.Clamp01(master) * Mathf.Clamp01(channelVol) * clampedBase;
        }

        private void PlaySound(AudioClip clip)
        {
            if (clip == null) return;

            float volume = GetEffectiveSfxVolume(sfxBaseVolume);
            if (volume <= 0.0001f) return;

            if (audioSource != null)
            {
                audioSource.spatialBlend = 0f;
                audioSource.volume = 1f;
                audioSource.PlayOneShot(clip, volume);
            }
            else if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySFX_2D(clip, 1f, sfxAudioType);
            }
        }
    }
}
