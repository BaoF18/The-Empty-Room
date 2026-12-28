using System;
using System.Collections;
using System.Collections.Generic;
using TER.Auth;
using TER.Services;
using TER.Social;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.UI
{
    /// <summary>
    /// Controls Canvas/Friends inside Multiplayer 1 (FriendsButton + ScrollViewFriends).
    /// Strictly fetches GET /api/friends ONCE per open transition (zero background polling),
    /// preserves the exact existing UI layout, and sends room invites via RoomInviteManager.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MultiplayerRoomFriendsUI : MonoBehaviour
    {
        [Header("Presence & Cooldown Styling")]
        [SerializeField] private Color onlineDotColor = new Color(0.29f, 0.87f, 0.50f, 1f);
        [SerializeField] private Color offlineDotColor = new Color(0.45f, 0.47f, 0.50f, 1f);
        [SerializeField] private float toastDurationSeconds = 2.6f;

        private Button _friendsButton;
        private GameObject _scrollViewFriends;
        private Button _closeButton;
        private GameObject _notFoundMessageObj;
        private GameObject _warningPopupObj;
        private GameObject _toastObj;
        private TMP_Text _toastText;
        private Transform _friendsContent;
        private GameObject _friendRowTemplate;

        private readonly List<GameObject> _spawnedRows = new List<GameObject>();
        private readonly List<FriendUserDto> _cachedFriends = new List<FriendUserDto>();
        private readonly HashSet<string> _sendingToUserIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, float> _inviteCooldownUntil = new Dictionary<string, float>(StringComparer.Ordinal);

        private bool _isInRoom;
        private bool _isLoadingFriends;
        private Coroutine _toastRoutine;

        private void Awake()
        {
            ResolveHierarchyReferences();
            PrepareRowTemplate();
            BindListeners();

            // Hidden by default until MultiplayerUIManager enters InsideRoomPanel.
            SetInRoomState(false);
        }

        private void OnDestroy()
        {
            UnbindListeners();
        }

        /// <summary>
        /// Shows FriendsButton only while inside an active Multiplayer room;
        /// hides both button and drawer when returning to Lobby, disconnecting, or starting a match.
        /// </summary>
        public void SetInRoomState(bool inRoom)
        {
            _isInRoom = inRoom;

            if (_friendsButton != null)
            {
                _friendsButton.gameObject.SetActive(inRoom);
            }

            if (!inRoom)
            {
                CloseFriendsPanel();
            }
        }

        public void CloseFriendsPanel()
        {
            if (_scrollViewFriends != null && _scrollViewFriends.activeSelf)
            {
                _scrollViewFriends.SetActive(false);
            }

            if (_toastObj != null)
            {
                _toastObj.SetActive(false);
            }
        }

        private void ResolveHierarchyReferences()
        {
            Transform btnTf = transform.Find("FriendsButton");
            if (btnTf != null)
            {
                _friendsButton = btnTf.GetComponent<Button>();
            }

            Transform svTf = transform.Find("ScrollViewFriends");
            if (svTf != null)
            {
                _scrollViewFriends = svTf.gameObject;

                Transform closeTf = svTf.Find("ButtonClose");
                if (closeTf != null)
                {
                    _closeButton = closeTf.GetComponent<Button>();
                }

                Transform nfTf = svTf.Find("NotFoundMessage");
                if (nfTf != null)
                {
                    _notFoundMessageObj = nfTf.gameObject;
                    TMP_Text nfTmp = _notFoundMessageObj.GetComponent<TMP_Text>();
                    if (nfTmp != null) nfTmp.raycastTarget = false;
                }

                Transform warnTf = svTf.Find("WaringRemoveFriend");
                if (warnTf != null)
                {
                    _warningPopupObj = warnTf.gameObject;
                    _warningPopupObj.SetActive(false);
                }

                Transform toastTf = svTf.Find("MesageTMP");
                if (toastTf != null)
                {
                    _toastObj = toastTf.gameObject;
                    _toastText = toastTf.GetComponentInChildren<TMP_Text>(true);
                    _toastObj.SetActive(false);
                }

                Transform contentTf = svTf.Find("ViewportFriends/Content");
                if (contentTf != null)
                {
                    _friendsContent = contentTf;
                }

                // Ensure empty notice and toast render above the opaque ViewportFriends panel.
                if (_notFoundMessageObj != null)
                {
                    _notFoundMessageObj.transform.SetAsLastSibling();
                }

                if (_toastObj != null)
                {
                    _toastObj.transform.SetAsLastSibling();
                }
            }
        }

        private void PrepareRowTemplate()
        {
            if (_friendsContent == null || _friendsContent.childCount == 0)
            {
                return;
            }

            _friendRowTemplate = _friendsContent.GetChild(0).gameObject;
            _friendRowTemplate.SetActive(false);

            for (int i = _friendsContent.childCount - 1; i >= 1; i--)
            {
                Destroy(_friendsContent.GetChild(i).gameObject);
            }
        }

        private void BindListeners()
        {
            if (_friendsButton != null)
            {
                // Replace legacy Inspector SetActive calls so FriendsButton cleanly toggles open/closed.
                _friendsButton.onClick = new Button.ButtonClickedEvent();
                _friendsButton.onClick.AddListener(OnFriendsButtonClicked);
            }

            if (_closeButton != null)
            {
                _closeButton.onClick = new Button.ButtonClickedEvent();
                _closeButton.onClick.AddListener(CloseFriendsPanel);
            }
        }

        private void UnbindListeners()
        {
            if (_friendsButton != null)
            {
                _friendsButton.onClick.RemoveListener(OnFriendsButtonClicked);
            }

            if (_closeButton != null)
            {
                _closeButton.onClick.RemoveListener(CloseFriendsPanel);
            }
        }

        private void OnFriendsButtonClicked()
        {
            if (!_isInRoom || _scrollViewFriends == null)
            {
                return;
            }

            bool willOpen = !_scrollViewFriends.activeSelf;
            if (!willOpen)
            {
                CloseFriendsPanel();
                return;
            }

            _scrollViewFriends.SetActive(true);
            if (_warningPopupObj != null)
            {
                _warningPopupObj.SetActive(false);
            }

            // Strictly fetch GET /api/friends ONCE per open transition (zero background polling).
            FetchFriendsOnceOnOpen();
        }

        private void FetchFriendsOnceOnOpen()
        {
            if (_isLoadingFriends || !isActiveAndEnabled)
            {
                return;
            }

            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn)
            {
                _cachedFriends.Clear();
                RenderFriendsList();
                return;
            }

            _isLoadingFriends = true;
            if (_notFoundMessageObj != null)
            {
                _notFoundMessageObj.SetActive(false);
            }

            StartCoroutine(FriendsApiClient.GetFriends(result =>
            {
                _isLoadingFriends = false;
                if (this == null)
                {
                    return;
                }

                if (result != null && result.Success)
                {
                    _cachedFriends.Clear();
                    if (result.Items != null)
                    {
                        _cachedFriends.AddRange(result.Items);
                    }

                    RenderFriendsList();
                }
                else
                {
                    RenderFriendsList();
                    if (_scrollViewFriends != null && _scrollViewFriends.activeInHierarchy &&
                        result != null && !string.IsNullOrWhiteSpace(result.Message))
                    {
                        ShowToast(result.Message);
                    }
                }
            }));
        }

        private void RenderFriendsList()
        {
            ClearSpawnedRows();

            if (_friendsContent == null || _friendRowTemplate == null)
            {
                UpdateEmptyNotice();
                return;
            }

            _cachedFriends.Sort(CompareFriendsByPresence);

            int currentPlayers = 0;
            int maxPlayers = 4;
            bool hasRoom = SessionManager.Instance != null && SessionManager.Instance.TryGetCurrentRoomInviteInfo(
                out _,
                out _,
                out _,
                out _,
                out currentPlayers,
                out maxPlayers);
            bool roomFull = !hasRoom || currentPlayers >= maxPlayers;

            for (int i = 0; i < _cachedFriends.Count; i++)
            {
                FriendUserDto friend = _cachedFriends[i];
                GameObject row = Instantiate(_friendRowTemplate, _friendsContent);
                row.name = $"InviteFriendRow_{i}";
                row.SetActive(true);
                _spawnedRows.Add(row);

                TMP_Text nameLabel = FindTmp(row.transform, "Friend") ?? row.GetComponentInChildren<TMP_Text>(true);
                if (nameLabel != null)
                {
                    ApplyFriendPresenceText(nameLabel, friend);
                }

                Transform activeDot = row.transform.Find("Active");
                if (activeDot != null)
                {
                    activeDot.gameObject.SetActive(true);
                    Image dotImg = activeDot.GetComponent<Image>();
                    if (dotImg != null)
                    {
                        dotImg.color = friend.IsOnline ? onlineDotColor : offlineDotColor;
                        dotImg.raycastTarget = false;
                    }
                }

                Transform inviteTf = row.transform.Find("InviteButton");
                Transform loadingTf = row.transform.Find("Loading");
                GameObject inviteObj = inviteTf != null ? inviteTf.gameObject : null;
                GameObject loadingObj = loadingTf != null ? loadingTf.gameObject : null;

                bool alreadyInRoom = hasRoom && SessionManager.Instance.IsPlayerAlreadyInCurrentRoom(friend.UserId, friend.Username);
                ApplyRowInviteState(friend, inviteObj, loadingObj, hasRoom, roomFull, alreadyInRoom);
            }

            UpdateEmptyNotice();
        }

        private void ApplyRowInviteState(
            FriendUserDto friend,
            GameObject inviteObj,
            GameObject loadingObj,
            bool hasRoom,
            bool roomFull,
            bool alreadyInRoom)
        {
            if (inviteObj == null)
            {
                return;
            }

            bool isSending = _sendingToUserIds.Contains(friend.UserId);
            bool onCooldown = IsOnCooldown(friend.UserId, out float remainingCooldown);
            bool canInvite = friend.IsOnline && hasRoom && !roomFull && !alreadyInRoom && !isSending && !onCooldown;

            if (isSending || onCooldown)
            {
                inviteObj.SetActive(false);
                if (loadingObj != null)
                {
                    loadingObj.SetActive(true);
                }

                if (onCooldown && !isSending && remainingCooldown > 0.05f)
                {
                    StartCoroutine(RestoreInviteButtonAfterCooldown(friend, inviteObj, loadingObj, remainingCooldown));
                }

                return;
            }

            if (loadingObj != null)
            {
                loadingObj.SetActive(false);
            }

            inviteObj.SetActive(true);
            Image inviteImg = inviteObj.GetComponent<Image>();
            Button inviteBtn = inviteObj.GetComponent<Button>();
            if (inviteBtn == null)
            {
                inviteBtn = inviteObj.AddComponent<Button>();
                inviteBtn.targetGraphic = inviteImg;
            }

            inviteBtn.onClick = new Button.ButtonClickedEvent();
            inviteBtn.interactable = canInvite;

            if (inviteImg != null)
            {
                Color c = inviteImg.color;
                c.a = canInvite ? 1f : 0.35f;
                inviteImg.color = c;
            }

            if (canInvite)
            {
                inviteBtn.onClick.AddListener(() => OnInviteFriendClicked(friend, inviteObj, loadingObj));
            }
        }

        private void OnInviteFriendClicked(FriendUserDto friend, GameObject inviteObj, GameObject loadingObj)
        {
            if (friend == null || _sendingToUserIds.Contains(friend.UserId) || IsOnCooldown(friend.UserId, out _))
            {
                return;
            }

            if (SessionManager.Instance == null ||
                !SessionManager.Instance.TryGetCurrentRoomInviteInfo(
                    out string roomName,
                    out string lobbyCode,
                    out string sessionId,
                    out string roomPassword,
                    out int currentPlayers,
                    out int maxPlayers))
            {
                ShowToast("Phòng hiện không sẵn sàng để mời.");
                return;
            }

            if (currentPlayers >= maxPlayers)
            {
                ShowToast($"Phòng đã đầy ({currentPlayers}/{maxPlayers})!");
                RenderFriendsList();
                return;
            }

            if (SessionManager.Instance.IsPlayerAlreadyInCurrentRoom(friend.UserId, friend.Username))
            {
                ShowToast($"{friend.Username} đã ở trong phòng này.");
                RenderFriendsList();
                return;
            }

            _sendingToUserIds.Add(friend.UserId);
            if (inviteObj != null) inviteObj.SetActive(false);
            if (loadingObj != null) loadingObj.SetActive(true);

            RoomInviteManager.Instance.SendInvite(
                friend.UserId,
                roomName,
                lobbyCode,
                sessionId,
                roomPassword,
                result =>
                {
                    _sendingToUserIds.Remove(friend.UserId);
                    if (this == null)
                    {
                        return;
                    }

                    if (result != null && (result.Success || result.StatusCode == 429))
                    {
                        float cooldownSec = result.CooldownSeconds > 0 ? result.CooldownSeconds : 15f;
                        _inviteCooldownUntil[friend.UserId] = Time.realtimeSinceStartup + cooldownSec;
                        ShowToast(result.Message);

                        if (inviteObj != null)
                        {
                            StartCoroutine(RestoreInviteButtonAfterCooldown(friend, inviteObj, loadingObj, cooldownSec));
                        }
                    }
                    else
                    {
                        string msg = result != null && !string.IsNullOrWhiteSpace(result.Message)
                            ? result.Message
                            : "Không thể gửi lời mời.";
                        ShowToast(msg);

                        if (inviteObj != null)
                        {
                            int curP = 0;
                            int maxP = 4;
                            bool stillHasRoom = SessionManager.Instance != null && SessionManager.Instance.TryGetCurrentRoomInviteInfo(
                                out _,
                                out _,
                                out _,
                                out _,
                                out curP,
                                out maxP);
                            bool stillInRoom = stillHasRoom && SessionManager.Instance.IsPlayerAlreadyInCurrentRoom(friend.UserId, friend.Username);
                            ApplyRowInviteState(friend, inviteObj, loadingObj, stillHasRoom, !stillHasRoom || curP >= maxP, stillInRoom);
                        }
                    }
                });
        }

        private IEnumerator RestoreInviteButtonAfterCooldown(
            FriendUserDto friend,
            GameObject inviteObj,
            GameObject loadingObj,
            float waitSeconds)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, waitSeconds));

            if (this == null || inviteObj == null)
            {
                yield break;
            }

            int curPlayers = 0;
            int maxPlayers = 4;
            bool hasRoom = SessionManager.Instance != null && SessionManager.Instance.TryGetCurrentRoomInviteInfo(
                out _,
                out _,
                out _,
                out _,
                out curPlayers,
                out maxPlayers);
            bool alreadyInRoom = hasRoom && SessionManager.Instance.IsPlayerAlreadyInCurrentRoom(friend.UserId, friend.Username);
            ApplyRowInviteState(friend, inviteObj, loadingObj, hasRoom, !hasRoom || curPlayers >= maxPlayers, alreadyInRoom);
        }

        private bool IsOnCooldown(string userId, out float remainingSeconds)
        {
            remainingSeconds = 0f;
            if (string.IsNullOrEmpty(userId) || !_inviteCooldownUntil.TryGetValue(userId, out float until))
            {
                return false;
            }

            remainingSeconds = until - Time.realtimeSinceStartup;
            if (remainingSeconds <= 0f)
            {
                _inviteCooldownUntil.Remove(userId);
                remainingSeconds = 0f;
                return false;
            }

            return true;
        }

        private void UpdateEmptyNotice()
        {
            if (_notFoundMessageObj == null)
            {
                return;
            }

            bool isEmpty = !_isLoadingFriends && _spawnedRows.Count == 0;
            _notFoundMessageObj.SetActive(isEmpty);
        }

        private void ShowToast(string message)
        {
            if (_toastObj == null || string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            if (_toastRoutine != null)
            {
                StopCoroutine(_toastRoutine);
            }

            _toastRoutine = StartCoroutine(ShowToastRoutine(message));
        }

        private IEnumerator ShowToastRoutine(string message)
        {
            if (_toastText != null)
            {
                _toastText.text = message;
            }

            _toastObj.SetActive(true);
            _toastObj.transform.SetAsLastSibling();
            yield return new WaitForSecondsRealtime(Mathf.Max(0.8f, toastDurationSeconds));

            if (_toastObj != null)
            {
                _toastObj.SetActive(false);
            }

            _toastRoutine = null;
        }

        private void ClearSpawnedRows()
        {
            for (int i = 0; i < _spawnedRows.Count; i++)
            {
                if (_spawnedRows[i] != null)
                {
                    Destroy(_spawnedRows[i]);
                }
            }

            _spawnedRows.Clear();
        }

        private static int CompareFriendsByPresence(FriendUserDto a, FriendUserDto b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            if (a.IsOnline != b.IsOnline)
            {
                return a.IsOnline ? -1 : 1;
            }

            if (!a.IsOnline)
            {
                long? secA = a.GetEffectiveSecondsAgo();
                long? secB = b.GetEffectiveSecondsAgo();
                if (secA.HasValue != secB.HasValue)
                {
                    return secA.HasValue ? -1 : 1;
                }

                if (secA.HasValue && secA.Value != secB.Value)
                {
                    return secA.Value.CompareTo(secB.Value);
                }
            }

            return string.Compare(a.Username, b.Username, StringComparison.OrdinalIgnoreCase);
        }

        private static void ApplyFriendPresenceText(TMP_Text label, FriendUserDto friend)
        {
            string rawName = string.IsNullOrWhiteSpace(friend.Username) ? "Người chơi" : friend.Username.Trim();
            string safeName = rawName.Replace("<", "<\u200B");
            string statusText = friend.GetFormattedPresenceVi();
            string statusHex = friend.IsOnline ? "#4ADE80" : "#9CA3AF";

            label.richText = true;
            label.enableAutoSizing = false;
            if (label.fontSize > 19f)
            {
                label.fontSize = 19f;
            }

            label.lineSpacing = -6f;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.verticalAlignment = VerticalAlignmentOptions.Middle;
            label.raycastTarget = false;
            label.text = $"<b>{safeName}</b>\n<size=72%><color={statusHex}>{statusText}</color></size>";
        }

        private static TMP_Text FindTmp(Transform parent, string relativePath)
        {
            Transform tf = parent != null ? parent.Find(relativePath) : null;
            return tf != null ? tf.GetComponent<TMP_Text>() : null;
        }
    }
}
