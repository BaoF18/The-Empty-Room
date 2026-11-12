using System;
using System.Collections.Generic;
using TER.EnemyAI.Networking;
using TER.Player.Core;
using TER.Services;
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

        [SerializeField] private float timeLimit = 180f;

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
                SetPhase(CombatPhase.GameOver);
        }

        public void RegisterKill()
        {
            if (!IsServer || !IsSpawned)
                return;

            if (phase.Value != CombatPhase.Combat)
                return;

            kills.Value++;
            SessionManager.RunTotalKills++;

            int needed = requiredKills.Value;
            if (needed > 0 && kills.Value >= needed)
                SetPhase(CombatPhase.GoToElevator);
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
            if (!IsServer || !IsSpawned || phase.Value != CombatPhase.Briefing)
                return;

            briefingAcks.Remove(clientId);
            PruneBriefingAcks();
            if (AllConnectedAcked())
                SetPhase(CombatPhase.Combat);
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
                SetPhase(CombatPhase.Victory);
                return;
            }

            SessionManager.FloorIndex++;
            string nextScene = SessionManager.CurrentMapScene;
            if (string.IsNullOrEmpty(nextScene))
            {
                totalKills.Value = SessionManager.RunTotalKills;
                totalTime.Value = SessionManager.RunTotalTime;
                SetPhase(CombatPhase.Victory);
                return;
            }

            NetworkManager.SceneManager.LoadScene(nextScene, LoadSceneMode.Single);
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
            requiredKills.Value = Mathf.Max(1, planned);
            kills.Value = 0;
            totalKills.Value = SessionManager.RunTotalKills;
            totalTime.Value = SessionManager.RunTotalTime;
            timeLeft = timeLimit;
            timeLeftSeconds.Value = Mathf.CeilToInt(timeLimit);
            floorElapsed = 0f;
            floorResolved = false;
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
