using System.Collections.Generic;
using TER.Items;
using TER.Player.Survival;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TER.Generator
{
    /// <summary>
    /// Server-owned open/closed state for scene <see cref="ItemInteractableMover"/> objects.
    /// Clients send a request and play the existing motion only after the open-key list changes.
    /// </summary>
    public class MoverNetworkSync : NetworkBehaviour
    {
        const float MatchRadius = 0.5f;
        const float MaxPlayerDistance = 4f;
        const float BusyPadding = 0.05f;

        public static MoverNetworkSync Active { get; private set; }

        readonly NetworkList<FixedString64Bytes> openKeys = new NetworkList<FixedString64Bytes>(
            null,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        readonly NetworkVariable<bool> indexed = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        readonly Dictionary<string, ItemInteractableMover> moversByKey = new Dictionary<string, ItemInteractableMover>();
        readonly Dictionary<string, float> busyUntil = new Dictionary<string, float>();
        readonly List<KeyRow> keyRows = new List<KeyRow>(64);

        bool mapReadyLocal;
        bool indexBuilt;
        bool snapped;

        struct KeyRow
        {
            public ItemInteractableMover Mover;
            public string BaseKey;
            public string Tie;
        }

        public override void OnNetworkSpawn()
        {
            openKeys.OnListChanged += HandleOpenKeysChanged;
            indexed.OnValueChanged += HandleIndexedChanged;
            Active = this;
            FinishMapReady();
        }

        public override void OnNetworkDespawn()
        {
            openKeys.OnListChanged -= HandleOpenKeysChanged;
            indexed.OnValueChanged -= HandleIndexedChanged;
            if (Active == this)
                Active = null;
        }

        /// <summary>
        /// Called by <see cref="MapSyncManager"/> after this floor's geometry exists.
        /// </summary>
        public void NotifyMapReady()
        {
            mapReadyLocal = true;
            FinishMapReady();
        }

        public void RequestToggle(Vector3 moverPosition)
        {
            if (!IsSpawned)
                return;

            RequestToggleServerRpc(moverPosition);
        }

        void FinishMapReady()
        {
            if (indexBuilt || !mapReadyLocal || !IsSpawned)
                return;

            indexBuilt = true;
            RebuildIndex();
            if (IsServer)
                PublishInitialOpenSet();
            TrySnap();
        }

        void PublishInitialOpenSet()
        {
            if (openKeys.Count > 0)
                openKeys.Clear();

            foreach (KeyValuePair<string, ItemInteractableMover> pair in moversByKey)
            {
                if (pair.Value != null && pair.Value.IsOpen)
                    openKeys.Add(new FixedString64Bytes(pair.Key));
            }

            indexed.Value = true;
        }

        void HandleIndexedChanged(bool previous, bool current)
        {
            if (current)
                TrySnap();
        }

        void TrySnap()
        {
            if (snapped || !mapReadyLocal || !IsSpawned || !indexed.Value)
                return;

            if (moversByKey.Count == 0)
                RebuildIndex();

            snapped = true;
            SnapAllToList();
        }

        void HandleOpenKeysChanged(NetworkListEvent<FixedString64Bytes> change)
        {
            if (IsServer || !snapped)
                return;

            switch (change.Type)
            {
                case NetworkListEvent<FixedString64Bytes>.EventType.Add:
                case NetworkListEvent<FixedString64Bytes>.EventType.Insert:
                    ApplyKey(change.Value.ToString(), true, false);
                    break;
                case NetworkListEvent<FixedString64Bytes>.EventType.Remove:
                case NetworkListEvent<FixedString64Bytes>.EventType.RemoveAt:
                    ApplyKey(change.Value.ToString(), false, false);
                    break;
                case NetworkListEvent<FixedString64Bytes>.EventType.Clear:
                case NetworkListEvent<FixedString64Bytes>.EventType.Full:
                    SnapAllToList();
                    break;
            }
        }

        [ServerRpc(RequireOwnership = false)]
        void RequestToggleServerRpc(Vector3 moverPosition, ServerRpcParams rpcParams = default)
        {
            if (!IsServer || !indexed.Value)
                return;

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!TryGetLivingPlayerPosition(senderId, out Vector3 playerPosition))
                return;

            if (!TryFindMover(moverPosition, out string key, out ItemInteractableMover mover))
                return;

            if (Vector3.Distance(playerPosition, mover.transform.position) > MaxPlayerDistance)
                return;

            if (mover.IsMoving || IsBusy(key))
                return;

            FixedString64Bytes keyValue = new FixedString64Bytes(key);
            bool openNow = openKeys.Contains(keyValue);
            bool shouldOpen = !openNow;
            if (mover.IsOpen == shouldOpen)
                return;

            if (!shouldOpen && !mover.CanToggle)
                return;

            busyUntil[key] = Time.time + mover.Duration + BusyPadding;
            mover.ApplyNetworkMotion(shouldOpen, false);

            if (shouldOpen)
                openKeys.Add(keyValue);
            else
                openKeys.Remove(keyValue);
        }

        bool IsBusy(string key)
        {
            return busyUntil.TryGetValue(key, out float until) && Time.time < until;
        }

        bool TryGetLivingPlayerPosition(ulong clientId, out Vector3 position)
        {
            position = default;
            if (NetworkManager == null || !NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client))
                return false;

            NetworkObject player = client.PlayerObject;
            if (player == null)
                return false;

            PlayerSurvivalState survival = player.GetComponent<PlayerSurvivalState>();
            if (survival == null)
                survival = player.GetComponentInChildren<PlayerSurvivalState>();
            if (survival != null && !survival.IsAlive)
                return false;

            position = player.transform.position;
            return true;
        }

        bool TryFindMover(Vector3 position, out string key, out ItemInteractableMover mover)
        {
            key = null;
            mover = null;
            float bestDistance = MatchRadius;

            foreach (KeyValuePair<string, ItemInteractableMover> pair in moversByKey)
            {
                if (pair.Value == null)
                    continue;

                float distance = Vector3.Distance(pair.Value.transform.position, position);
                if (distance > bestDistance)
                    continue;

                bestDistance = distance;
                key = pair.Key;
                mover = pair.Value;
            }

            return mover != null;
        }

        void ApplyKey(string key, bool open, bool snap)
        {
            if (string.IsNullOrEmpty(key) || !moversByKey.TryGetValue(key, out ItemInteractableMover mover) || mover == null)
                return;

            mover.ApplyNetworkMotion(open, snap);
        }

        void SnapAllToList()
        {
            foreach (KeyValuePair<string, ItemInteractableMover> pair in moversByKey)
            {
                if (pair.Value == null)
                    continue;

                bool open = openKeys.Contains(new FixedString64Bytes(pair.Key));
                pair.Value.ApplyNetworkMotion(open, true);
            }
        }

        void RebuildIndex()
        {
            moversByKey.Clear();
            keyRows.Clear();

            ItemInteractableMover[] found = FindObjectsByType<ItemInteractableMover>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            for (int i = 0; i < found.Length; i++)
            {
                ItemInteractableMover mover = found[i];
                if (mover == null)
                    continue;

                keyRows.Add(new KeyRow
                {
                    Mover = mover,
                    BaseKey = PositionKey(mover.transform.position),
                    Tie = SiblingTie(mover.transform)
                });
            }

            keyRows.Sort(CompareRows);

            int runStart = 0;
            while (runStart < keyRows.Count)
            {
                int runEnd = runStart + 1;
                while (runEnd < keyRows.Count && keyRows[runEnd].BaseKey == keyRows[runStart].BaseKey)
                    runEnd++;

                bool collision = runEnd - runStart > 1;
                for (int i = runStart; i < runEnd; i++)
                {
                    string key = collision ? keyRows[i].BaseKey + "#" + keyRows[i].Tie : keyRows[i].BaseKey;
                    moversByKey[key] = keyRows[i].Mover;
                }

                runStart = runEnd;
            }
        }

        static int CompareRows(KeyRow a, KeyRow b)
        {
            int compared = string.CompareOrdinal(a.BaseKey, b.BaseKey);
            if (compared != 0)
                return compared;

            return string.CompareOrdinal(a.Tie, b.Tie);
        }

        static string PositionKey(Vector3 position)
        {
            int x = Mathf.RoundToInt(position.x * 10f);
            int y = Mathf.RoundToInt(position.y * 10f);
            int z = Mathf.RoundToInt(position.z * 10f);
            return x + ":" + y + ":" + z;
        }

        static string SiblingTie(Transform transform)
        {
            unchecked
            {
                uint hash = 2166136261;
                Transform current = transform;
                while (current != null && current.parent != null)
                {
                    hash ^= (uint)current.GetSiblingIndex() + 1u;
                    hash *= 16777619;
                    current = current.parent;
                }

                return hash.ToString("X8");
            }
        }
    }
}
