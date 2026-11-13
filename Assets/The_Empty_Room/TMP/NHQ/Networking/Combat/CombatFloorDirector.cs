using System;
using System.Collections.Generic;
using System.Text;
using TER.EnemyAI.Networking;
using TER.Player.Core;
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

        public static event Action<bool, int, ulong> OnCasinoSpinApproved;
        public static event Action<string, Vector3, int, int> OnCasinoRewardDroppedSynced;

        [SerializeField] private float timeLimit = 180f;

        [Tooltip("Nếu bật, tự động lấy 30 phút (1800s) và số quái 10/15/20 theo Độ khó GDD")]
        [SerializeField] private bool useGddDifficultyConfig = true;

        readonly HashSet<ulong> briefingAcks = new HashSet<ulong>();

        float timeLeft;
        float floorElapsed;
        bool floorResolved;
        bool lobbyRequested;

        public event Action StateChanged;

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

        public void CheckWipeOutOnServer()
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
                if (p == null || p.isInLobby)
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

        [ServerRpc(RequireOwnership = false)]
        public void RequestCasinoSpinServerRpc(int cost, ulong requesterClientId)
        {
            if (teamCoins.Value < cost)
            {
                ConfirmCasinoSpinClientRpc(false, teamCoins.Value, requesterClientId);
                return;
            }

            teamCoins.Value -= cost;
            if (SessionManager.Instance != null)
                SessionManager.RunTeamCoins = teamCoins.Value;

            ConfirmCasinoSpinClientRpc(true, teamCoins.Value, requesterClientId);
        }

        [ClientRpc]
        private void ConfirmCasinoSpinClientRpc(bool approved, int newBalance, ulong targetClientId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == targetClientId)
            {
                OnCasinoSpinApproved?.Invoke(approved, newBalance, targetClientId);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void AddCasinoTeamCoinsServerRpc(int amount)
        {
            if (amount <= 0) return;
            teamCoins.Value += amount;
            if (SessionManager.Instance != null)
                SessionManager.RunTeamCoins = teamCoins.Value;
        }

        [ServerRpc(RequireOwnership = false)]
        public void RequestSpawnCasinoRewardServerRpc(FixedString64Bytes symbolId, Vector3 dropperPos, int amount)
        {
            int seed = UnityEngine.Random.Range(1, int.MaxValue);
            SpawnCasinoRewardClientRpc(symbolId, dropperPos, amount, seed);
        }

        [ClientRpc]
        private void SpawnCasinoRewardClientRpc(FixedString64Bytes symbolId, Vector3 dropperPos, int amount, int seed)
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
            if (AllConnectedAcked())
                SetPhase(CombatPhase.Combat);
        }

        void HandleServerClientDisconnect(ulong clientId)
        {
            if (!IsServer || !IsSpawned)
                return;

            if (phase.Value == CombatPhase.Briefing)
            {
                briefingAcks.Remove(clientId);
                PruneBriefingAcks();
                if (AllConnectedAcked())
                    SetPhase(CombatPhase.Combat);
                return;
            }

            CheckWipeOutOnServer();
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
            string nextScene = SessionManager.CurrentMapScene;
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
                if (sb.Length > 0) sb.Append('\n');
                sb.Append($"Player {kv.Key + 1}: {kv.Value} quái");
            }

            return new FixedString512Bytes(sb.ToString());
        }

        [ServerRpc(RequireOwnership = false)]
        public void ReturnToLobbyServerRpc()
        {
            if (lobbyRequested)
                return;

            if (phase.Value != CombatPhase.GameOver && phase.Value != CombatPhase.Victory)
                return;

            lobbyRequested = true;

            ReleaseLocalLocksClientRpc();
            ClearLocalLocks();
            SessionManager.ResetRun();
            NetworkManager.SceneManager.LoadScene("Multiplayer", LoadSceneMode.Single);
        }

        void InitializeServer()
        {
            EnemySpawnerNetwork spawner = FindFirstObjectByType<EnemySpawnerNetwork>();
            int planned = spawner != null ? spawner.PlannedKillCount : 0;

            if (useGddDifficultyConfig)
            {
                requiredKills.Value = SessionManager.GetTargetEnemyCount();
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
            gameOverReason.Value = 0;
            playerKillSummary.Value = default;
            briefingAcks.Clear();
            phase.Value = CombatPhase.Briefing;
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

        bool AllConnectedAcked()
        {
            if (NetworkManager.ConnectedClientsIds.Count == 0)
                return false;

            foreach (ulong clientId in NetworkManager.ConnectedClientsIds)
            {
                if (!briefingAcks.Contains(clientId))
                    return false;
            }

            return true;
        }

        static bool IsConnected(ulong clientId)
        {
            var ids = NetworkManager.Singleton.ConnectedClientsIds;
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == clientId)
                    return true;
            }

            return false;
        }

        void PruneBriefingAcks()
        {
            briefingAcks.RemoveWhere(id => !IsConnected(id));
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
