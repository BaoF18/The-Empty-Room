using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TER.EnemyAI.Networking;
using TER.MiniGame.Casino;
using TER.Player.Core;
using TER.Player.Networking;
using TER.Player.Survival;
using TER.Player.Visibility;
using TER.Services;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TER.Combat
{
    [RequireComponent(typeof(NetworkObject))]
    public class CombatFloorDirector : NetworkBehaviour
    {
        public static CombatFloorDirector Instance { get; private set; }

        public NetworkVariable<CombatPhase> phase = new NetworkVariable<CombatPhase>(
            CombatPhase.Briefing,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> kills = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> requiredKills = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> totalKills = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> totalTime = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> timeLeftSeconds = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> teamCoins = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>0 = None, 1 = TimeOut, 2 = WipeOut</summary>
        public NetworkVariable<byte> gameOverReason = new NetworkVariable<byte>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<FixedString512Bytes> playerKillSummary = new NetworkVariable<FixedString512Bytes>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public static event Action<bool, int, ulong, string, string, string, int> OnCasinoSpinApproved;
        public static event Action<string, Vector3, int, int> OnCasinoRewardDroppedSynced;

        [SerializeField] private float timeLimit = 180f;

        [Tooltip("Bật: thời gian và số kill lấy từ Round Rules trên SessionManager. Tắt: dùng timeLimit ở trên và số kill của spawner.")]
        [SerializeField] private bool useGddDifficultyConfig = true;

        const int AuthoritativeCasinoSpinCost = 2;
        const float CasinoSpinCooldownSeconds = 2.6f;

        readonly HashSet<ulong> briefingAcks = new HashSet<ulong>();
        readonly HashSet<ulong> mapReadyClients = new HashSet<ulong>();
        readonly Dictionary<ulong, string> knownPlayerNames = new Dictionary<ulong, string>();

        float timeLeft;
        float floorElapsed;
        float nextAllowedCasinoSpinTime;
        bool requiresMapReady;
        bool floorResolved;
        bool lobbyRequested;
        bool hostAlonePromptRaised;

        public event Action StateChanged;
        public event Action<string> TeammateLeftNotification;
        public event Action HostAlonePromptRequested;

        public float TimeLimit => timeLimit;

        public override void OnNetworkSpawn()
        {
            Instance = this;
            phase.OnValueChanged += OnPhaseChanged;
            kills.OnValueChanged += OnIntChanged;
            requiredKills.OnValueChanged += OnIntChanged;
            totalKills.OnValueChanged += OnIntChanged;
            totalTime.OnValueChanged += OnFloatChanged;
            timeLeftSeconds.OnValueChanged += OnIntChanged;
            teamCoins.OnValueChanged += OnIntChanged;
            gameOverReason.OnValueChanged += OnByteChanged;
            playerKillSummary.OnValueChanged += OnSummaryChanged;

            if (IsServer)
            {
                if (NetworkManager != null)
                    NetworkManager.OnClientDisconnectCallback += HandleServerClientDisconnect;
                InitializeServer();
            }

            RaiseState();
        }

        public override void OnNetworkDespawn()
        {
            phase.OnValueChanged -= OnPhaseChanged;
            kills.OnValueChanged -= OnIntChanged;
            requiredKills.OnValueChanged -= OnIntChanged;
            totalKills.OnValueChanged -= OnIntChanged;
            totalTime.OnValueChanged -= OnFloatChanged;
            timeLeftSeconds.OnValueChanged -= OnIntChanged;
            teamCoins.OnValueChanged -= OnIntChanged;
            gameOverReason.OnValueChanged -= OnByteChanged;
            playerKillSummary.OnValueChanged -= OnSummaryChanged;

            if (IsServer && NetworkManager != null)
                NetworkManager.OnClientDisconnectCallback -= HandleServerClientDisconnect;

            if (Instance == this)
                Instance = null;
        }

        void Update()
        {
            if (!IsServer || !IsSpawned)
                return;

            if (phase.Value == CombatPhase.Combat || phase.Value == CombatPhase.GoToElevator)
                floorElapsed += Time.deltaTime;

            if (phase.Value != CombatPhase.Combat)
                return;

            timeLeft -= Time.deltaTime;
            if (timeLeft < 0f)
                timeLeft = 0f;

            int shown = Mathf.CeilToInt(timeLeft);
            if (timeLeftSeconds.Value != shown)
                timeLeftSeconds.Value = shown;

            if (timeLeft <= 0f)
            {
                gameOverReason.Value = 1; // Time Out
                SetPhase(CombatPhase.GameOver);
            }
        }

        public void AddTeamCoin(int amount, ulong pickerClientId)
        {
            if (!IsServer) return;

            // Cộng tiền vào biến mạng để mọi người cùng thấy UI nhảy số
            teamCoins.Value += amount;

            // Lưu lại vào SessionManager để không mất khi đi thang máy
            if (SessionManager.Instance != null)
            {
                SessionManager.RunTeamCoins = teamCoins.Value;
            }

            // Gửi lệnh xuống các máy Client để gọi Popup thông báo +Coin
            NotifyCoinPickedClientRpc(amount, pickerClientId);
        }

        [ClientRpc]
        private void NotifyCoinPickedClientRpc(int amount, ulong pickerClientId)
        {
            // Chỉ hiển thị thông báo "+1 Coin" trên góc màn hình của người vừa nhặt
            if (NetworkManager.Singleton.LocalClientId == pickerClientId)
            {
                // (Chờ Mem 3 hoàn thiện UI Notification rồi nối vào đây)
                // Ví dụ: PickupNotification.Instance?.Show($"+{amount} Xu");
            }
        }

        public void RegisterKill(ulong killerClientId = ulong.MaxValue)
        {
            if (!IsServer || !IsSpawned)
                return;

            if (phase.Value != CombatPhase.Combat)
                return;

            kills.Value++;
            SessionManager.RunTotalKills++;
            SessionManager.AddPlayerKill(killerClientId);

            int needed = requiredKills.Value;
            if (needed > 0 && kills.Value >= needed)
                SetPhase(CombatPhase.GoToElevator);
        }

        public void CheckWipeOutOnServer(ulong? excludedClientId = null)
        {
            if (!IsServer || !IsSpawned)
                return;

            if (phase.Value != CombatPhase.Combat && phase.Value != CombatPhase.GoToElevator)
                return;

            var players = PlayerVisibilityController.ActivePlayers;
            if (players.Count == 0)
                return;

            int aliveCount = 0;
            int activeCount = 0;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                if (p == null || !p.IsSpawned || p.isInLobby)
                    continue;

                if (excludedClientId.HasValue && p.OwnerClientId == excludedClientId.Value)
                    continue;

                if (NetworkManager != null && !NetworkManager.ConnectedClients.ContainsKey(p.OwnerClientId))
                    continue;

                activeCount++;
                var survival = p.GetComponent<PlayerSurvivalState>();
                if (survival == null || survival.IsAlive)
                    aliveCount++;
            }

            if (activeCount > 0 && aliveCount == 0)
            {
                gameOverReason.Value = 2; // Wipe Out
                SetPhase(CombatPhase.GameOver);
            }
        }

        [Header("Casino Symbols Pool")]
        [SerializeField] private List<CasinoSymbolDefinition> casinoSymbols = new List<CasinoSymbolDefinition>();

        private void EnsureCasinoSymbols()
        {
            if (casinoSymbols != null)
                casinoSymbols.RemoveAll(s => s == null);

            if (casinoSymbols == null || casinoSymbols.Count == 0)
            {
                if (casinoSymbols == null) casinoSymbols = new List<CasinoSymbolDefinition>();
                CasinoSymbolDefinition[] loaded = Resources.FindObjectsOfTypeAll<CasinoSymbolDefinition>();
                foreach (var sym in loaded)
                {
                    if (sym != null && !casinoSymbols.Contains(sym))
                        casinoSymbols.Add(sym);
                }
            }
        }

        private CasinoSymbolDefinition ServerPickRandomSymbol()
        {
            EnsureCasinoSymbols();
            if (casinoSymbols == null || casinoSymbols.Count == 0)
                return null;

            int totalWeight = 0;
            foreach (var s in casinoSymbols)
            {
                if (s != null)
                    totalWeight += Mathf.Max(1, s.weight);
            }

            if (totalWeight <= 0) return casinoSymbols[0];

            int roll = UnityEngine.Random.Range(0, totalWeight);
            int running = 0;
            foreach (var s in casinoSymbols)
            {
                if (s == null) continue;
                running += Mathf.Max(1, s.weight);
                if (roll < running)
                    return s;
            }

            return casinoSymbols[UnityEngine.Random.Range(0, casinoSymbols.Count)];
        }

        [ServerRpc(RequireOwnership = false)]
        public void RequestCasinoSpinServerRpc(int cost, ulong requesterClientId, ServerRpcParams rpcParams = default)
        {
            if (!IsServer || !IsSpawned)
                return;

            ulong actualRequesterId = rpcParams.Receive.SenderClientId;
            int authoritativeCost = AuthoritativeCasinoSpinCost;

            if (Time.unscaledTime < nextAllowedCasinoSpinTime || teamCoins.Value < authoritativeCost)
            {
                ConfirmCasinoSpinClientRpc(false, teamCoins.Value, actualRequesterId, default, default, default, 0);
                return;
            }

            nextAllowedCasinoSpinTime = Time.unscaledTime + CasinoSpinCooldownSeconds;

            // 1. Deduct authoritative spin cost on Server.
            teamCoins.Value -= authoritativeCost;

            // 2. Server rolls all 3 symbols authoritatively.
            CasinoSymbolDefinition s1 = ServerPickRandomSymbol();
            CasinoSymbolDefinition s2 = ServerPickRandomSymbol();
            CasinoSymbolDefinition s3 = ServerPickRandomSymbol();

            FixedString64Bytes s1Id = s1 != null ? s1.symbolId : "coin";
            FixedString64Bytes s2Id = s2 != null ? s2.symbolId : "coin";
            FixedString64Bytes s3Id = s3 != null ? s3.symbolId : "coin";

            int dropSeed = UnityEngine.Random.Range(1, int.MaxValue);

            // 3. Calculate and grant rewards strictly on Server.
            if (s1 != null && s2 != null && s3 != null)
            {
                // 3-of-a-kind match.
                if (s1.symbolId == s2.symbolId && s2.symbolId == s3.symbolId)
                {
                    if (s1.rewardType == CasinoRewardType.Coin)
                    {
                        teamCoins.Value += 12;
                    }
                    else if (s1.item3DPrefab != null)
                    {
                        StartCoroutine(ServerDropCasinoItemRoutine(s1, 5, dropSeed, 2.4f));
                    }
                }
                // 2-of-a-kind match.
                else
                {
                    CasinoSymbolDefinition matched = null;
                    if (s1.symbolId == s2.symbolId || s1.symbolId == s3.symbolId)
                        matched = s1;
                    else if (s2.symbolId == s3.symbolId)
                        matched = s2;

                    if (matched != null)
                    {
                        if (matched.rewardType == CasinoRewardType.Coin)
                        {
                            teamCoins.Value += 5;
                        }
                        else if (matched.item3DPrefab != null)
                        {
                            StartCoroutine(ServerDropCasinoItemRoutine(matched, 3, dropSeed, 2.4f));
                        }
                    }
                    else
                    {
                        // Consolation payout.
                        teamCoins.Value += 2;
                    }
                }
            }
            else
            {
                teamCoins.Value += 2;
            }

            if (SessionManager.Instance != null)
                SessionManager.RunTeamCoins = teamCoins.Value;

            ConfirmCasinoSpinClientRpc(true, teamCoins.Value, actualRequesterId, s1Id, s2Id, s3Id, dropSeed);
        }

        private IEnumerator ServerDropCasinoItemRoutine(CasinoSymbolDefinition symbol, int amount, int seed, float delay)
        {
            if (delay > 0f)
                yield return new WaitForSeconds(delay);

            if (symbol == null || symbol.item3DPrefab == null)
                yield break;

            CasinoGame casino = FindFirstObjectByType<CasinoGame>();
            CasinoRewardDropper dropper = casino != null
                ? casino.ResolveDropperForSymbol(symbol)
                : FindFirstObjectByType<CasinoRewardDropper>();
            if (dropper == null)
                dropper = FindFirstObjectByType<CasinoRewardDropper>();

            if (dropper == null)
            {
                Debug.LogWarning("[CombatFloorDirector] Không tìm thấy CasinoRewardDropper trong scene!");
                yield break;
            }

            bool hasNetObj = symbol.item3DPrefab.GetComponent<NetworkObject>() != null;
            if (hasNetObj)
            {
                // Prefab có NetworkObject (3 loại Bom, Medkit, Healing Potion...): Server instantiate và Spawn(true)
                // Netcode sẽ tự động đồng bộ vật phẩm xuống toàn bộ Client, tránh tuyệt đối clone vật thể
                dropper.DropRewardNetworked(symbol.item3DPrefab, amount, seed);
            }
            else
            {
                // Fallback nếu có prefab phụ chưa gắn NetworkObject:
                // Server tự drop một bản sao deterministically
                dropper.DropRewardItemsDeterministic(symbol.item3DPrefab, amount, seed);
                // Broadcast ClientRpc để tất cả Client cùng tạo theo seed
                BroadcastNonNetObjectRewardClientRpc(symbol.symbolId, dropper.transform.position, amount, seed);
            }
        }

        [ClientRpc]
        private void ConfirmCasinoSpinClientRpc(bool approved, int newBalance, ulong targetClientId, FixedString64Bytes s1, FixedString64Bytes s2, FixedString64Bytes s3, int dropSeed)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == targetClientId)
            {
                OnCasinoSpinApproved?.Invoke(approved, newBalance, targetClientId, s1.ToString(), s2.ToString(), s3.ToString(), dropSeed);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void AddCasinoTeamCoinsServerRpc(int amount)
        {
            // Blocked: team coins are minted exclusively on Server via RequestCasinoSpinServerRpc and CoinPickup.
            Debug.LogWarning($"[CombatFloorDirector] Ignored unauthorized client AddCasinoTeamCoinsServerRpc({amount}).");
        }

        [ClientRpc]
        private void BroadcastNonNetObjectRewardClientRpc(FixedString64Bytes symbolId, Vector3 dropperPos, int amount, int seed)
        {
            OnCasinoRewardDroppedSynced?.Invoke(symbolId.ToString(), dropperPos, amount, seed);
        }

        [ServerRpc(RequireOwnership = false)]
        public void AckBriefingServerRpc(ServerRpcParams rpcParams = default)
        {
            if (phase.Value != CombatPhase.Briefing)
                return;

            briefingAcks.Add(rpcParams.Receive.SenderClientId);
            PruneBriefingAcks();
            TryStartCombatFromBriefing();
        }

        /// <summary>
        /// Called by MapSyncManager once a client has finished building map geometry and positioning players.
        /// Ensures enemies do not spawn until every connected client's map is ready.
        /// </summary>
        [ServerRpc(RequireOwnership = false)]
        public void ReportMapReadyServerRpc(ServerRpcParams rpcParams = default)
        {
            if (!IsServer || !IsSpawned)
                return;

            mapReadyClients.Add(rpcParams.Receive.SenderClientId);
            PruneBriefingAcks();
            TryStartCombatFromBriefing();
        }

        void HandleServerClientDisconnect(ulong clientId)
        {
            if (!IsServer || !IsSpawned || NetworkManager == null)
                return;

            if (clientId == NetworkManager.ServerClientId)
                return;

            CachePlayerNamesOnServer();
            string leavingName = ResolvePlayerNameOnServer(clientId);
            NotifyTeammateLeftClientRpc(new FixedString64Bytes(leavingName));

            if (phase.Value == CombatPhase.Briefing)
            {
                briefingAcks.Remove(clientId);
                mapReadyClients.Remove(clientId);
                PruneBriefingAcks(clientId);
                TryStartCombatFromBriefing(clientId);
            }
            else
            {
                CheckWipeOutOnServer(clientId);
            }

            int remainingPlayers = CountRemainingClientsExcluding(clientId);
            if (remainingPlayers <= 1
                && SessionManager.RunStartedWithMultiplePlayers
                && !SessionManager.HostChoseContinueSolo
                && !hostAlonePromptRaised
                && phase.Value != CombatPhase.GameOver
                && phase.Value != CombatPhase.Victory)
            {
                hostAlonePromptRaised = true;
                HostAlonePromptRequested?.Invoke();
            }
        }

        [ClientRpc]
        void NotifyTeammateLeftClientRpc(FixedString64Bytes playerName)
        {
            TeammateLeftNotification?.Invoke(playerName.ToString());
        }

        public void HostChooseContinueSolo()
        {
            if (!IsServer)
                return;

            SessionManager.HostChoseContinueSolo = true;
        }

        public void HostChooseCloseRoom()
        {
            if (!IsServer)
                return;

            _ = SessionManager.Instance.LeaveSessionAsync(null, returnToMultiplayerScene: true);
        }

        int CountRemainingClientsExcluding(ulong excludedClientId)
        {
            if (NetworkManager == null)
                return 0;

            int count = 0;
            var ids = NetworkManager.ConnectedClientsIds;
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] != excludedClientId)
                    count++;
            }

            return count;
        }

        void CachePlayerNamesOnServer()
        {
            var players = PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                if (p == null) continue;

                var voice = p.GetComponent<PlayerVoiceSync>();
                if (voice != null)
                {
                    string name = voice.networkPlayerName.Value.ToString();
                    if (!string.IsNullOrWhiteSpace(name))
                        knownPlayerNames[p.OwnerClientId] = name;
                }
            }
        }

        string ResolvePlayerNameOnServer(ulong clientId)
        {
            if (NetworkManager != null
                && NetworkManager.ConnectedClients.TryGetValue(clientId, out var client)
                && client != null
                && client.PlayerObject != null)
            {
                var voice = client.PlayerObject.GetComponent<PlayerVoiceSync>();
                if (voice != null)
                {
                    string liveName = voice.networkPlayerName.Value.ToString();
                    if (!string.IsNullOrWhiteSpace(liveName))
                    {
                        knownPlayerNames[clientId] = liveName;
                        return liveName;
                    }
                }
            }

            if (knownPlayerNames.TryGetValue(clientId, out string cached) && !string.IsNullOrWhiteSpace(cached))
                return cached;

            return $"Player {clientId + 1}";
        }

        [ServerRpc(RequireOwnership = false)]
        public void RequestElevatorServerRpc()
        {
            if (floorResolved || phase.Value != CombatPhase.GoToElevator)
                return;

            floorResolved = true;
            CommitFloorTime();

            if (SessionManager.IsFinalFloor)
            {
                totalKills.Value = SessionManager.RunTotalKills;
                totalTime.Value = SessionManager.RunTotalTime;
                playerKillSummary.Value = BuildPlayerKillSummary();
                SetPhase(CombatPhase.Victory);
                return;
            }

            SessionManager.FloorIndex++;
            string nextScene = SessionManager.RollSceneForRound();
            if (string.IsNullOrEmpty(nextScene))
            {
                totalKills.Value = SessionManager.RunTotalKills;
                totalTime.Value = SessionManager.RunTotalTime;
                playerKillSummary.Value = BuildPlayerKillSummary();
                SetPhase(CombatPhase.Victory);
                return;
            }

            NetworkManager.SceneManager.LoadScene(nextScene, LoadSceneMode.Single);
        }

        private FixedString512Bytes BuildPlayerKillSummary()
        {
            StringBuilder sb = new StringBuilder();
            var sorted = PlayerSpectatorController.GetSortedPlayers();
            HashSet<ulong> covered = new HashSet<ulong>();

            for (int i = 0; i < sorted.Count; i++)
            {
                var p = sorted[i];
                if (p == null) continue;
                ulong cid = p.OwnerClientId;
                covered.Add(cid);

                var voice = p.GetComponent<PlayerVoiceSync>();
                string pName = voice != null && !string.IsNullOrEmpty(voice.networkPlayerName.Value.ToString())
                    ? voice.networkPlayerName.Value.ToString()
                    : $"Player {cid + 1}";

                int pKills = SessionManager.RunKillsPerPlayer.TryGetValue(cid, out int k) ? k : 0;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append($"{pName}: {pKills} quái");
            }

            foreach (var kv in SessionManager.RunKillsPerPlayer)
            {
                if (covered.Contains(kv.Key)) continue;
                string offlineName = knownPlayerNames.TryGetValue(kv.Key, out string cachedName) && !string.IsNullOrWhiteSpace(cachedName)
                    ? cachedName
                    : $"Player {kv.Key + 1}";
                if (sb.Length > 0) sb.Append('\n');
                sb.Append($"{offlineName}: {kv.Value} quái");
            }

            return new FixedString512Bytes(sb.ToString());
        }

        [ServerRpc(RequireOwnership = false)]
        public void ReturnToLobbyServerRpc(ServerRpcParams rpcParams = default)
        {
            if (NetworkManager != null && rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId)
                return;

            if (lobbyRequested)
                return;

            if (phase.Value != CombatPhase.GameOver && phase.Value != CombatPhase.Victory)
                return;

            lobbyRequested = true;

            if (phase.Value == CombatPhase.GameOver)
                CleanLostPlayers();

            ReleaseLocalLocksClientRpc();
            ClearLocalLocks();
            SessionManager.ResetRun();
            NetworkManager.SceneManager.LoadScene(SessionManager.MultiplayerSceneName, LoadSceneMode.Single);
        }

        void CleanLostPlayers()
        {
            if (NetworkManager == null)
                return;

            foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
            {
                if (client == null || client.PlayerObject == null)
                    continue;

                PlayerSurvivalState survival = client.PlayerObject.GetComponent<PlayerSurvivalState>();
                if (survival != null)
                    survival.ResetSurvivalOnServer();
            }

            CleanLostPlayersClientRpc();
        }

        [ClientRpc]
        void CleanLostPlayersClientRpc()
        {
            PlayerNetworkSync.ApplyLobbyCleanToActivePlayers();
        }

        void InitializeServer()
        {
            EnemySpawnerNetwork spawner = FindFirstObjectByType<EnemySpawnerNetwork>();
            int planned = spawner != null ? spawner.PlannedKillCount : 0;

            if (useGddDifficultyConfig)
            {
                FloorRecipe recipe = SessionManager.CurrentRecipe();
                requiredKills.Value = Mathf.Max(1, recipe.KillQuota);
                timeLimit = SessionManager.GetFloorTimeLimitSeconds();
            }
            else
            {
                requiredKills.Value = Mathf.Max(1, planned);
            }

            kills.Value = 0;
            totalKills.Value = SessionManager.RunTotalKills;
            totalTime.Value = SessionManager.RunTotalTime;
            timeLeft = timeLimit;
            timeLeftSeconds.Value = Mathf.CeilToInt(timeLimit);
            teamCoins.Value = SessionManager.Instance != null ? SessionManager.RunTeamCoins : 0;
            floorElapsed = 0f;
            floorResolved = false;
            hostAlonePromptRaised = false;
            gameOverReason.Value = 0;
            playerKillSummary.Value = default;
            briefingAcks.Clear();
            mapReadyClients.Clear();
            requiresMapReady = FindFirstObjectByType<TER.Generator.MapSyncManager>() != null;
            nextAllowedCasinoSpinTime = 0f;
            CachePlayerNamesOnServer();
            if (NetworkManager != null && NetworkManager.ConnectedClientsIds.Count > 1)
                SessionManager.RunStartedWithMultiplePlayers = true;
            phase.Value = CombatPhase.Briefing;
            ResetPlayersForNewFloor();
        }

        void ResetPlayersForNewFloor()
        {
            if (NetworkManager == null)
                return;

            foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
            {
                if (client == null || client.PlayerObject == null)
                    continue;

                PlayerSurvivalState survival = client.PlayerObject.GetComponent<PlayerSurvivalState>();
                if (survival != null)
                    survival.ResetSurvivalOnServer();
            }
        }

        void CommitFloorTime()
        {
            SessionManager.RunTotalTime += floorElapsed;
            floorElapsed = 0f;
        }

        void SetPhase(CombatPhase next)
        {
            if (phase.Value == next)
                return;

            phase.Value = next;
        }

        void TryStartCombatFromBriefing(ulong? excludedClientId = null)
        {
            if (phase.Value != CombatPhase.Briefing)
                return;

            if (AllConnectedAcked(excludedClientId) && (!requiresMapReady || AllConnectedMapsReady(excludedClientId)))
                SetPhase(CombatPhase.Combat);
        }

        bool AllConnectedAcked(ulong? excludedClientId = null)
        {
            if (NetworkManager == null || NetworkManager.ConnectedClientsIds.Count == 0)
                return false;

            int considered = 0;
            foreach (ulong clientId in NetworkManager.ConnectedClientsIds)
            {
                if (excludedClientId.HasValue && clientId == excludedClientId.Value)
                    continue;

                considered++;
                if (!briefingAcks.Contains(clientId))
                    return false;
            }

            return considered > 0;
        }

        bool AllConnectedMapsReady(ulong? excludedClientId = null)
        {
            if (NetworkManager == null || NetworkManager.ConnectedClientsIds.Count == 0)
                return false;

            int considered = 0;
            foreach (ulong clientId in NetworkManager.ConnectedClientsIds)
            {
                if (excludedClientId.HasValue && clientId == excludedClientId.Value)
                    continue;

                considered++;
                if (!mapReadyClients.Contains(clientId))
                    return false;
            }

            return considered > 0;
        }

        static bool IsConnected(ulong clientId, ulong? excludedClientId = null)
        {
            if (excludedClientId.HasValue && clientId == excludedClientId.Value)
                return false;

            if (NetworkManager.Singleton == null)
                return false;

            var ids = NetworkManager.Singleton.ConnectedClientsIds;
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == clientId)
                    return true;
            }

            return false;
        }

        void PruneBriefingAcks(ulong? excludedClientId = null)
        {
            briefingAcks.RemoveWhere(id => !IsConnected(id, excludedClientId));
            mapReadyClients.RemoveWhere(id => !IsConnected(id, excludedClientId));
        }

        void OnPhaseChanged(CombatPhase previous, CombatPhase next)
        {
            RaiseState();
        }

        void OnIntChanged(int previous, int next)
        {
            RaiseState();
        }

        void OnFloatChanged(float previous, float next)
        {
            RaiseState();
        }

        void OnByteChanged(byte previous, byte next)
        {
            RaiseState();
        }

        void OnSummaryChanged(FixedString512Bytes previous, FixedString512Bytes next)
        {
            RaiseState();
        }

        void RaiseState()
        {
            StateChanged?.Invoke();
        }

        [ClientRpc]
        void ReleaseLocalLocksClientRpc()
        {
            ClearLocalLocks();
        }

        static void ClearLocalLocks()
        {
            PlayerInteractionLock.SetBusy(false);
            PlayerCameraController.LookLocked = false;
        }
    }
}
