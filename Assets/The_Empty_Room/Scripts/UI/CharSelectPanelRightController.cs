using System;
using System.Collections;
using System.Collections.Generic;
using TER.Auth;
using TER.Player.Character;
using TER.SaveSystem;
using TER.Social;
using TER.TicketSystem;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TER.UI
{
    /// <summary>
    /// Integrates Tickets (available count + send-to-friend without ever exposing secret codes),
    /// Friends (list, incoming requests, search, send/accept/reject/remove),
    /// and Local Multiplayer Saved Rooms (max 4 slots, enter room, confirm delete)
    /// into the existing CanvasMain/PanelRight UI in CharSelect without modifying visual layout.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharSelectPanelRightController : MonoBehaviour
    {
        private enum FriendConfirmMode
        {
            None,
            RemoveFriend,
            GiftTicket
        }

        [Header("Scene Navigation")]
        [SerializeField] private string multiplayerSceneName = "Multiplayer 1";

        [Header("Toast Duration")]
        [SerializeField] private float toastDurationSeconds = 2.6f;

        [Header("Friend Presence Styling & Polling")]
        [SerializeField] private Color onlineDotColor = new Color(0.29f, 0.87f, 0.50f, 1f);
        [SerializeField] private Color offlineDotColor = new Color(0.45f, 0.47f, 0.50f, 1f);
        [SerializeField] private float friendsPresenceRefreshIntervalSeconds = 30f;

        [Header("Empty State Messages (Auto-Resolved If Unassigned)")]
        [Tooltip("ScrollViewSearch/NotFoundMessage — shown when search results are empty and not loading.")]
        [SerializeField] private GameObject searchNotFoundMessage;

        [Tooltip("ScrollViewFriends/NotFoundMessage — shown when active Friends or Requests sub-tab is empty and not loading.")]
        [SerializeField] private GameObject friendsNotFoundMessage;

        [Tooltip("ScrollViewRoom/NotFoundMessage (1) — shown when the current account has 0 saved Multiplayer rooms.")]
        [SerializeField] private GameObject roomNotFoundMessage;

        [Tooltip("Optional override text for Friends tab when empty. Leave blank to keep the Inspector default text.")]
        [SerializeField] private string friendsEmptyTextOverride = "";

        [Tooltip("Optional override text for Requests tab when empty. Leave blank to keep the Inspector default text.")]
        [SerializeField] private string requestsEmptyTextOverride = "";

        private string _defaultFriendsNotFoundText = string.Empty;

        // Cached UI references auto-resolved from PanelRight hierarchy (zero manual wiring required).
        private TicketAmountBadgeView _ticketBadgeView;

        // Tab buttons
        private Button _friendsTabButton;
        private Button _searchTabButton;
        private Button _roomTabButton;

        // Friends Panel
        private GameObject _scrollViewFriends;
        private TMP_Text _friendsHeaderText;
        private GameObject _friendsNotFoundObj;
        private TMP_Text _friendsNotFoundText;
        private GameObject _friendsToastObj;
        private TMP_Text _friendsToastText;
        private GameObject _friendConfirmPopup;
        private TMP_Text _friendConfirmText;
        private Button _friendConfirmYesBtn;
        private Button _friendConfirmNoBtn;
        private Button _subTabFriendsBtn;
        private Button _subTabRequestsBtn;
        private Button _friendsCloseBtn;
        private GameObject _viewportFriends;
        private Transform _friendsContent;
        private GameObject _friendRowTemplate;
        private GameObject _scrollViewRequests;
        private Transform _requestsContent;
        private GameObject _requestRowTemplate;

        // Search Panel
        private GameObject _scrollViewSearch;
        private TMP_InputField _searchInput;
        private Button _searchSubmitBtn;
        private GameObject _searchNotFoundObj;
        private TMP_Text _searchNotFoundText;
        private GameObject _searchToastObj;
        private TMP_Text _searchToastText;
        private Transform _searchContent;
        private GameObject _searchRowTemplate;

        // Saved Rooms Panel
        private GameObject _scrollViewRoom;
        private GameObject _roomNotFoundObj;
        private GameObject _roomToastObj;
        private TMP_Text _roomToastText;
        private GameObject _roomConfirmPopup;
        private TMP_Text _roomConfirmText;
        private Button _roomConfirmYesBtn;
        private Button _roomConfirmNoBtn;
        private Transform _roomContent;
        private GameObject _roomRowTemplate;

        private readonly List<GameObject> _spawnedFriendRows = new List<GameObject>();
        private readonly List<GameObject> _spawnedRequestRows = new List<GameObject>();
        private readonly List<GameObject> _spawnedSearchRows = new List<GameObject>();
        private readonly List<GameObject> _spawnedRoomRows = new List<GameObject>();

        private List<FriendUserDto> _cachedFriends = new List<FriendUserDto>();
        private List<FriendRequestDto> _cachedRequests = new List<FriendRequestDto>();

        private bool _showingRequestsSubTab;
        private bool _isLoadingFriends;
        private bool _isLoadingRequests;
        private bool _isSearching;
        private bool _isActionBusy;
        private bool _isEnteringSavedRoom;

        private FriendConfirmMode _pendingFriendConfirmMode;
        private FriendUserDto _pendingFriendTarget;
        private int _pendingDeleteRoomSlot = -1;
        private string _pendingDeleteRoomName = string.Empty;

        private Coroutine _friendsToastRoutine;
        private Coroutine _searchToastRoutine;
        private Coroutine _roomToastRoutine;
        private Coroutine _friendsPresenceRefreshRoutine;
        private TicketRequestHandle _activeGiftHandle;

        private void Awake()
        {
            ResolveHierarchyReferences();
            PrepareRowTemplates();
            BindStaticListeners();
        }

        private void OnEnable()
        {
            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.OnLoginSuccess -= HandleAuthLoggedIn;
                AuthManager.Instance.OnLoginSuccess += HandleAuthLoggedIn;
                AuthManager.Instance.OnLoggedOut -= HandleAuthLoggedOut;
                AuthManager.Instance.OnLoggedOut += HandleAuthLoggedOut;
            }
        }

        private void Start()
        {
            // Keep initial popup/toast states hidden and evaluate empty-state indicators immediately.
            HideAllPopupsAndToasts();
            UpdateSearchEmptyIndicator();
            RefreshSavedRooms();

            if (AuthManager.Instance != null && AuthManager.Instance.IsLoggedIn)
            {
                RefreshFriendsList();
                RefreshIncomingRequests();
            }
            else
            {
                UpdateFriendsEmptyIndicator();
            }
        }

        private void OnDisable()
        {
            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.OnLoginSuccess -= HandleAuthLoggedIn;
                AuthManager.Instance.OnLoggedOut -= HandleAuthLoggedOut;
            }

            StopFriendsPresenceAutoRefresh();
            CancelActiveGiftRequest();
        }

        private void OnDestroy()
        {
            StopFriendsPresenceAutoRefresh();
            UnbindStaticListeners();
            CancelActiveGiftRequest();
        }

        private void HandleAuthLoggedIn(AuthResponse _)
        {
            if (this == null || !isActiveAndEnabled)
            {
                return;
            }

            MultiplayerLocalSaveSystem.ClearPendingLoad();
            ClearRoomConfirmState();
            ClearFriendConfirmState();
            HideAllPopupsAndToasts();

            _ticketBadgeView?.RefreshTicketAmount(forceRefresh: true);
            RefreshSavedRooms();
            RefreshFriendsList();
            RefreshIncomingRequests();
        }

        private void HandleAuthLoggedOut()
        {
            if (this == null)
            {
                return;
            }

            StopFriendsPresenceAutoRefresh();
            MultiplayerLocalSaveSystem.ClearPendingLoad();
            ClearRoomConfirmState();
            ClearFriendConfirmState();
            _cachedFriends.Clear();
            _cachedRequests.Clear();
            ClearSpawnedRows(_spawnedFriendRows);
            ClearSpawnedRows(_spawnedRequestRows);
            ClearSpawnedRows(_spawnedSearchRows);
            HideAllPopupsAndToasts();
            UpdateFriendsEmptyIndicator();
            UpdateSearchEmptyIndicator();
            RefreshSavedRooms();
        }

        // =========================================================================
        // 1. HIERARCHY RESOLUTION (PRESERVES DESIGN 100%)
        // =========================================================================
        private void ResolveHierarchyReferences()
        {
            _ticketBadgeView = GetComponentInChildren<TicketAmountBadgeView>(true);

            Transform friendsRoot = transform.Find("Friends");
            if (friendsRoot != null)
            {
                _friendsTabButton = FindButton(friendsRoot, "FriendsButton");
                _searchTabButton = FindButton(friendsRoot, "SearchFriendsButton ") ?? FindButton(friendsRoot, "SearchFriendsButton");

                Transform svFriends = friendsRoot.Find("ScrollViewFriends");
                if (svFriends != null)
                {
                    _scrollViewFriends = svFriends.gameObject;
                    _friendsHeaderText = FindTmp(svFriends, "Header");
                    if (friendsNotFoundMessage != null)
                    {
                        _friendsNotFoundObj = friendsNotFoundMessage;
                    }
                    else
                    {
                        Transform nf = svFriends.Find("NotFoundMessage");
                        if (nf != null) _friendsNotFoundObj = nf.gameObject;
                    }

                    if (_friendsNotFoundObj != null)
                    {
                        _friendsNotFoundText = _friendsNotFoundObj.GetComponent<TMP_Text>();
                        if (_friendsNotFoundText != null)
                        {
                            _defaultFriendsNotFoundText = _friendsNotFoundText.text ?? string.Empty;
                            _friendsNotFoundText.raycastTarget = false;
                        }
                    }

                    Transform toast = svFriends.Find("MesageTMP");
                    if (toast != null)
                    {
                        _friendsToastObj = toast.gameObject;
                        _friendsToastText = toast.GetComponentInChildren<TMP_Text>(true);
                    }

                    Transform warn = svFriends.Find("WaringRemoveFriend");
                    if (warn != null)
                    {
                        _friendConfirmPopup = warn.gameObject;
                        _friendConfirmText = FindTmp(warn, "Text (TMP) (2)") ?? warn.GetComponentInChildren<TMP_Text>(true);
                        _friendConfirmYesBtn = FindButton(warn, "Yes");
                        _friendConfirmNoBtn = FindButton(warn, "No");
                    }

                    _subTabFriendsBtn = FindButton(svFriends, "FriendTab");
                    _subTabRequestsBtn = FindButton(svFriends, "AddFriendTab");
                    _friendsCloseBtn = FindButton(svFriends, "ButtonClose");

                    Transform vpFriends = svFriends.Find("ViewportFriends");
                    if (vpFriends != null)
                    {
                        _viewportFriends = vpFriends.gameObject;
                        _friendsContent = vpFriends.Find("Content");
                    }

                    Transform svReq = svFriends.Find("ScrollViewSeachFriend");
                    if (svReq != null)
                    {
                        _scrollViewRequests = svReq.gameObject;
                        _requestsContent = svReq.Find("ViewportAddFriend/Content");
                    }
                }

                Transform svSearch = friendsRoot.Find("ScrollViewSearch");
                if (svSearch != null)
                {
                    _scrollViewSearch = svSearch.gameObject;
                    if (searchNotFoundMessage != null)
                    {
                        _searchNotFoundObj = searchNotFoundMessage;
                    }
                    else
                    {
                        Transform nf = svSearch.Find("NotFoundMessage");
                        if (nf != null) _searchNotFoundObj = nf.gameObject;
                    }

                    if (_searchNotFoundObj != null)
                    {
                        _searchNotFoundText = _searchNotFoundObj.GetComponent<TMP_Text>();
                        if (_searchNotFoundText != null)
                        {
                            _searchNotFoundText.raycastTarget = false;
                        }
                    }

                    Transform toast = svSearch.Find("MesageTMP");
                    if (toast != null)
                    {
                        _searchToastObj = toast.gameObject;
                        _searchToastText = toast.GetComponentInChildren<TMP_Text>(true);
                    }

                    Transform field = svSearch.Find("SearchField");
                    if (field != null)
                    {
                        _searchInput = field.GetComponent<TMP_InputField>();
                    }

                    _searchSubmitBtn = FindButton(svSearch, "Button");
                    _searchContent = svSearch.Find("ViewportFriendsResult/Content");
                }
            }

            Transform roomRoot = transform.Find("Room");
            if (roomRoot != null)
            {
                _roomTabButton = FindButton(roomRoot, "RoomButton");
                Transform svRoom = roomRoot.Find("ScrollViewRoom");
                if (svRoom != null)
                {
                    _scrollViewRoom = svRoom.gameObject;
                    if (roomNotFoundMessage != null)
                    {
                        _roomNotFoundObj = roomNotFoundMessage;
                    }
                    else
                    {
                        Transform nf = svRoom.Find("NotFoundMessage (1)") ?? svRoom.Find("NotFoundMessage");
                        if (nf != null) _roomNotFoundObj = nf.gameObject;
                    }

                    if (_roomNotFoundObj != null)
                    {
                        TMP_Text roomNotFoundTmp = _roomNotFoundObj.GetComponent<TMP_Text>();
                        if (roomNotFoundTmp != null)
                        {
                            roomNotFoundTmp.raycastTarget = false;
                        }
                    }

                    Transform toast = svRoom.Find("MesageTMP");
                    if (toast != null)
                    {
                        _roomToastObj = toast.gameObject;
                        _roomToastText = toast.GetComponentInChildren<TMP_Text>(true);
                    }

                    Transform warn = svRoom.Find("WaringRemoveRoom");
                    if (warn != null)
                    {
                        _roomConfirmPopup = warn.gameObject;
                        _roomConfirmText = FindTmp(warn, "Text (TMP) (2)") ?? warn.GetComponentInChildren<TMP_Text>(true);
                        _roomConfirmYesBtn = FindButton(warn, "Yes");
                        _roomConfirmNoBtn = FindButton(warn, "No");
                    }

                    _roomContent = svRoom.Find("ViewportRoom/Content");
                }
            }

            EnsureEmptyMessageLayering();
        }

        /// <summary>
        /// Guarantees all 3 NotFoundMessage labels render above opaque Viewport backgrounds
        /// and below confirmation popups and toast banners.
        /// </summary>
        private void EnsureEmptyMessageLayering()
        {
            PlaceMessageAboveViewports(_friendsNotFoundObj, _friendConfirmPopup, _friendsToastObj);
            PlaceMessageAboveViewports(_searchNotFoundObj, null, _searchToastObj);
            PlaceMessageAboveViewports(_roomNotFoundObj, _roomConfirmPopup, _roomToastObj);
        }

        private static void PlaceMessageAboveViewports(GameObject messageObj, GameObject confirmPopup, GameObject toastObj)
        {
            if (messageObj == null)
            {
                return;
            }

            messageObj.transform.SetAsLastSibling();
            if (confirmPopup != null && confirmPopup.transform.parent == messageObj.transform.parent)
            {
                confirmPopup.transform.SetAsLastSibling();
            }

            if (toastObj != null && toastObj.transform.parent == messageObj.transform.parent)
            {
                toastObj.transform.SetAsLastSibling();
            }
        }

        private void PrepareRowTemplates()
        {
            _friendRowTemplate = ExtractTemplateAndClearMocks(_friendsContent);
            _requestRowTemplate = ExtractTemplateAndClearMocks(_requestsContent);
            _searchRowTemplate = ExtractTemplateAndClearMocks(_searchContent);
            _roomRowTemplate = ExtractTemplateAndClearMocks(_roomContent);
        }

        private static GameObject ExtractTemplateAndClearMocks(Transform content)
        {
            if (content == null || content.childCount == 0)
            {
                return null;
            }

            GameObject template = content.GetChild(0).gameObject;
            template.SetActive(false);

            for (int i = content.childCount - 1; i >= 1; i--)
            {
                Destroy(content.GetChild(i).gameObject);
            }

            return template;
        }

        private void BindStaticListeners()
        {
            // Tab buttons already have Inspector SetActive toggles; only subscribe data refresh hooks here.
            if (_friendsTabButton != null) _friendsTabButton.onClick.AddListener(OnFriendsTabOpened);
            if (_searchTabButton != null) _searchTabButton.onClick.AddListener(OnSearchTabOpened);
            if (_roomTabButton != null) _roomTabButton.onClick.AddListener(OnRoomTabOpened);

            if (_subTabFriendsBtn != null) _subTabFriendsBtn.onClick.AddListener(OnSelectFriendsSubTab);
            if (_subTabRequestsBtn != null) _subTabRequestsBtn.onClick.AddListener(OnSelectRequestsSubTab);
            if (_friendsCloseBtn != null) _friendsCloseBtn.onClick.AddListener(StopFriendsPresenceAutoRefresh);

            if (_friendConfirmYesBtn != null) _friendConfirmYesBtn.onClick.AddListener(OnFriendConfirmYesClicked);
            if (_friendConfirmNoBtn != null) _friendConfirmNoBtn.onClick.AddListener(ClearFriendConfirmState);

            if (_searchSubmitBtn != null) _searchSubmitBtn.onClick.AddListener(TriggerUserSearch);
            if (_searchInput != null) _searchInput.onSubmit.AddListener(HandleSearchSubmitted);

            if (_roomConfirmYesBtn != null) _roomConfirmYesBtn.onClick.AddListener(OnRoomConfirmYesClicked);
            if (_roomConfirmNoBtn != null) _roomConfirmNoBtn.onClick.AddListener(ClearRoomConfirmState);
        }

        private void UnbindStaticListeners()
        {
            if (_friendsTabButton != null) _friendsTabButton.onClick.RemoveListener(OnFriendsTabOpened);
            if (_searchTabButton != null) _searchTabButton.onClick.RemoveListener(OnSearchTabOpened);
            if (_roomTabButton != null) _roomTabButton.onClick.RemoveListener(OnRoomTabOpened);

            if (_subTabFriendsBtn != null) _subTabFriendsBtn.onClick.RemoveListener(OnSelectFriendsSubTab);
            if (_subTabRequestsBtn != null) _subTabRequestsBtn.onClick.RemoveListener(OnSelectRequestsSubTab);
            if (_friendsCloseBtn != null) _friendsCloseBtn.onClick.RemoveListener(StopFriendsPresenceAutoRefresh);

            if (_friendConfirmYesBtn != null) _friendConfirmYesBtn.onClick.RemoveListener(OnFriendConfirmYesClicked);
            if (_friendConfirmNoBtn != null) _friendConfirmNoBtn.onClick.RemoveListener(ClearFriendConfirmState);

            if (_searchSubmitBtn != null) _searchSubmitBtn.onClick.RemoveListener(TriggerUserSearch);
            if (_searchInput != null) _searchInput.onSubmit.RemoveListener(HandleSearchSubmitted);

            if (_roomConfirmYesBtn != null) _roomConfirmYesBtn.onClick.RemoveListener(OnRoomConfirmYesClicked);
            if (_roomConfirmNoBtn != null) _roomConfirmNoBtn.onClick.RemoveListener(ClearRoomConfirmState);
        }

        private void HideAllPopupsAndToasts()
        {
            if (_friendConfirmPopup != null) _friendConfirmPopup.SetActive(false);
            if (_friendsToastObj != null) _friendsToastObj.SetActive(false);
            if (_searchToastObj != null) _searchToastObj.SetActive(false);
            if (_roomConfirmPopup != null) _roomConfirmPopup.SetActive(false);
            if (_roomToastObj != null) _roomToastObj.SetActive(false);
        }

        // =========================================================================
        // 2. TAB & SUB-TAB CALLBACKS
        // =========================================================================
        private void OnFriendsTabOpened()
        {
            ClearFriendConfirmState();
            if (_friendConfirmPopup != null) _friendConfirmPopup.SetActive(false);
            if (_roomConfirmPopup != null) _roomConfirmPopup.SetActive(false);

            if (_scrollViewRequests != null)
            {
                _showingRequestsSubTab = _scrollViewRequests.activeSelf;
            }

            _ticketBadgeView?.RefreshTicketAmount(forceRefresh: true);
            UpdateFriendsSubTabHeader();
            RefreshFriendsList();
            RefreshIncomingRequests();

            if (!_showingRequestsSubTab)
            {
                StartFriendsPresenceAutoRefresh();
            }
            else
            {
                StopFriendsPresenceAutoRefresh();
            }
        }

        private void OnSelectFriendsSubTab()
        {
            _showingRequestsSubTab = false;
            ClearFriendConfirmState();
            if (_friendConfirmPopup != null) _friendConfirmPopup.SetActive(false);
            UpdateFriendsSubTabHeader();
            RefreshFriendsList();
            StartFriendsPresenceAutoRefresh();
        }

        private void OnSelectRequestsSubTab()
        {
            _showingRequestsSubTab = true;
            StopFriendsPresenceAutoRefresh();
            ClearFriendConfirmState();
            if (_friendConfirmPopup != null) _friendConfirmPopup.SetActive(false);
            UpdateFriendsSubTabHeader();
            RefreshIncomingRequests();
        }

        private void OnSearchTabOpened()
        {
            StopFriendsPresenceAutoRefresh();
            if (_friendConfirmPopup != null) _friendConfirmPopup.SetActive(false);
            if (_roomConfirmPopup != null) _roomConfirmPopup.SetActive(false);

            UpdateSearchEmptyIndicator();

            if (_searchInput != null)
            {
                _searchInput.ActivateInputField();
            }
        }

        private void OnRoomTabOpened()
        {
            StopFriendsPresenceAutoRefresh();
            ClearRoomConfirmState();
            if (_friendConfirmPopup != null) _friendConfirmPopup.SetActive(false);
            if (_roomConfirmPopup != null) _roomConfirmPopup.SetActive(false);

            RefreshSavedRooms();
        }

        private void UpdateFriendsSubTabHeader()
        {
            if (_friendsHeaderText != null)
            {
                _friendsHeaderText.text = _showingRequestsSubTab ? "CHỜ KẾT BẠN" : "DANH SÁCH BẠN BÈ";
            }

            UpdateFriendsEmptyIndicator();
        }

        private void UpdateFriendsEmptyIndicator()
        {
            if (_friendsNotFoundObj == null)
            {
                return;
            }

            if (_showingRequestsSubTab)
            {
                bool empty = !_isLoadingRequests && _cachedRequests.Count == 0;
                _friendsNotFoundObj.SetActive(empty);
                if (empty && _friendsNotFoundText != null)
                {
                    _friendsNotFoundText.text = !string.IsNullOrWhiteSpace(requestsEmptyTextOverride)
                        ? requestsEmptyTextOverride
                        : _defaultFriendsNotFoundText;
                }
            }
            else
            {
                bool empty = !_isLoadingFriends && _cachedFriends.Count == 0;
                _friendsNotFoundObj.SetActive(empty);
                if (empty && _friendsNotFoundText != null)
                {
                    _friendsNotFoundText.text = !string.IsNullOrWhiteSpace(friendsEmptyTextOverride)
                        ? friendsEmptyTextOverride
                        : _defaultFriendsNotFoundText;
                }
            }
        }

        private void UpdateSearchEmptyIndicator()
        {
            if (_searchNotFoundObj == null)
            {
                return;
            }

            bool shouldShow = !_isSearching && _spawnedSearchRows.Count == 0;
            _searchNotFoundObj.SetActive(shouldShow);
        }

        // =========================================================================
        // 3. FRIENDS LIST + PRESENCE + GIFT TICKET + UNFRIEND
        // =========================================================================
        public void RefreshFriendsList()
        {
            RefreshFriendsList(silent: false);
        }

        private void RefreshFriendsList(bool silent)
        {
            if (!isActiveAndEnabled || _isLoadingFriends)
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
            if (!silent)
            {
                UpdateFriendsEmptyIndicator();
            }

            StartCoroutine(FriendsApiClient.GetFriends(result =>
            {
                _isLoadingFriends = false;
                if (this == null) return;

                if (result != null && result.Success)
                {
                    _cachedFriends = result.Items;
                    RenderFriendsList();
                }
                else if (!silent)
                {
                    RenderFriendsList();
                    if (_scrollViewFriends != null && _scrollViewFriends.activeInHierarchy && result != null && !string.IsNullOrWhiteSpace(result.Message))
                    {
                        ShowFriendsToast(result.Message);
                    }
                }
            }));
        }

        private void StartFriendsPresenceAutoRefresh()
        {
            StopFriendsPresenceAutoRefresh();
            if (!isActiveAndEnabled)
            {
                return;
            }

            _friendsPresenceRefreshRoutine = StartCoroutine(FriendsPresenceAutoRefreshRoutine());
        }

        private void StopFriendsPresenceAutoRefresh()
        {
            if (_friendsPresenceRefreshRoutine != null)
            {
                StopCoroutine(_friendsPresenceRefreshRoutine);
                _friendsPresenceRefreshRoutine = null;
            }
        }

        private IEnumerator FriendsPresenceAutoRefreshRoutine()
        {
            float interval = Mathf.Max(10f, friendsPresenceRefreshIntervalSeconds);
            while (isActiveAndEnabled)
            {
                yield return new WaitForSecondsRealtime(interval);

                if (_scrollViewFriends == null ||
                    !_scrollViewFriends.activeInHierarchy ||
                    _showingRequestsSubTab ||
                    AuthManager.Instance == null ||
                    !AuthManager.Instance.IsLoggedIn)
                {
                    break;
                }

                RefreshFriendsList(silent: true);
            }

            _friendsPresenceRefreshRoutine = null;
        }

        private void RenderFriendsList()
        {
            ClearSpawnedRows(_spawnedFriendRows);

            if (_friendsContent == null || _friendRowTemplate == null)
            {
                return;
            }

            _cachedFriends.Sort(CompareFriendsByPresence);

            for (int i = 0; i < _cachedFriends.Count; i++)
            {
                FriendUserDto friend = _cachedFriends[i];
                GameObject row = Instantiate(_friendRowTemplate, _friendsContent);
                row.name = $"FriendRow_{i}";
                row.SetActive(true);
                _spawnedFriendRows.Add(row);

                TMP_Text nameLabel = FindTmp(row.transform, "Friend") ?? row.GetComponentInChildren<TMP_Text>(true);
                if (nameLabel != null)
                {
                    ApplyFriendPresenceText(nameLabel, friend);
                }

                Transform activeDot = row.transform.Find("Active");
                if (activeDot != null)
                {
                    activeDot.gameObject.SetActive(true);
                    Image dotImage = activeDot.GetComponent<Image>();
                    if (dotImage != null)
                    {
                        dotImage.color = friend.IsOnline ? onlineDotColor : offlineDotColor;
                        dotImage.raycastTarget = false;
                    }
                }

                Transform doneObj = row.transform.Find("Done");
                if (doneObj != null)
                {
                    doneObj.gameObject.SetActive(false);
                }

                Button giftBtn = FindButton(row.transform, "GiftButton");
                if (giftBtn != null)
                {
                    giftBtn.onClick = new Button.ButtonClickedEvent();
                    giftBtn.onClick.AddListener(() => OnGiftTicketClicked(friend));
                }

                Button removeBtn = FindButton(row.transform, "RemoveFriend");
                if (removeBtn != null)
                {
                    // Replace template Inspector SetActive listener so popup text is always populated first.
                    removeBtn.onClick = new Button.ButtonClickedEvent();
                    removeBtn.onClick.AddListener(() => OnRequestRemoveFriend(friend));
                }
            }

            UpdateFriendsEmptyIndicator();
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
            string safeName = EscapeRichText(rawName);
            string statusText = friend.GetFormattedPresenceVi();
            string statusHex = friend.IsOnline ? "#4ADE80" : "#9CA3AF";

            // Keep two compact lines safely inside the existing 148.49x55.63 RectTransform without overlapping adjacent buttons.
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

        private static string EscapeRichText(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }

            // Insert a zero-width space after '<' so TMP renders literal angle brackets without parsing rich text tags.
            return input.Replace("<", "<\u200B");
        }

        private void OnGiftTicketClicked(FriendUserDto friend)
        {
            if (_isActionBusy || friend == null)
            {
                return;
            }

            string userId = AuthManager.Instance != null ? AuthManager.Instance.UserId : string.Empty;
            int available = TicketAmountBadgeView.GetCachedAvailableCount(userId);
            if (TicketAmountBadgeView.HasVerifiedCountForUser(userId) && available <= 0)
            {
                ShowFriendsToast("Không Đủ Thẻ Quà Tặng !!");
                return;
            }

            _pendingFriendConfirmMode = FriendConfirmMode.GiftTicket;
            _pendingFriendTarget = friend;

            if (_friendConfirmPopup != null)
            {
                if (_friendConfirmText != null)
                {
                    _friendConfirmText.text = $"Tặng 1 Thẻ Quà Tặng\ncho {friend.Username}?";
                }

                _friendConfirmPopup.SetActive(true);
                _friendConfirmPopup.transform.SetAsLastSibling();
            }
            else
            {
                ExecuteSendTicketToFriend(friend);
            }
        }

        private void OnRequestRemoveFriend(FriendUserDto friend)
        {
            if (_isActionBusy || friend == null)
            {
                return;
            }

            _pendingFriendConfirmMode = FriendConfirmMode.RemoveFriend;
            _pendingFriendTarget = friend;

            if (_friendConfirmPopup != null)
            {
                if (_friendConfirmText != null)
                {
                    _friendConfirmText.text = $"Bạn Có Chắc \nMuốn Xóa {friend.Username}?";
                }

                _friendConfirmPopup.SetActive(true);
                _friendConfirmPopup.transform.SetAsLastSibling();
            }
            else
            {
                ExecuteRemoveFriend(friend);
            }
        }

        private void OnFriendConfirmYesClicked()
        {
            if (_isActionBusy || _pendingFriendTarget == null)
            {
                if (_friendConfirmPopup != null) _friendConfirmPopup.SetActive(false);
                ClearFriendConfirmState();
                return;
            }

            FriendConfirmMode mode = _pendingFriendConfirmMode;
            FriendUserDto target = _pendingFriendTarget;
            ClearFriendConfirmState();
            if (_friendConfirmPopup != null) _friendConfirmPopup.SetActive(false);

            if (mode == FriendConfirmMode.GiftTicket)
            {
                ExecuteSendTicketToFriend(target);
            }
            else if (mode == FriendConfirmMode.RemoveFriend)
            {
                ExecuteRemoveFriend(target);
            }
        }

        private void ClearFriendConfirmState()
        {
            _pendingFriendConfirmMode = FriendConfirmMode.None;
            _pendingFriendTarget = null;
        }

        private void ExecuteSendTicketToFriend(FriendUserDto friend)
        {
            if (_isActionBusy || friend == null || AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn)
            {
                return;
            }

            _isActionBusy = true;
            CancelActiveGiftRequest();

            TicketSystemSettings settings = TicketSystemSettings.LoadDefault();
            string userId = AuthManager.Instance.UserId;
            ITicketGateway gateway = settings.CreateGateway(userId);
            _activeGiftHandle = new TicketRequestHandle();

            StartCoroutine(gateway.SendTicketToFriend(
                AuthManager.Instance.Token,
                friend.UserId,
                _activeGiftHandle,
                result =>
                {
                    _isActionBusy = false;
                    _activeGiftHandle = null;
                    if (this == null) return;

                    if (result != null && result.IsUnauthorized && !settings.UseMockApi)
                    {
                        AuthManager.Instance?.HandleUnauthorizedResponse(401, result.Message);
                        return;
                    }

                    if (result != null && result.Success)
                    {
                        int nextCount = result.HasRemainingCount
                            ? result.RemainingCount
                            : Mathf.Max(0, TicketAmountBadgeView.GetCachedAvailableCount(userId) - 1);
                        TicketAmountBadgeView.NotifyTicketCountChanged(userId, nextCount, settings.UseMockApi);
                        _ticketBadgeView?.RefreshTicketAmount(forceRefresh: true);
                        ShowFriendsToast($"Đã tặng 1 thẻ cho {friend.Username}!");
                    }
                    else
                    {
                        string msg = result != null && !string.IsNullOrWhiteSpace(result.Message)
                            ? result.Message
                            : "Không Đủ Thẻ Quà Tặng !!";
                        ShowFriendsToast(msg);
                        _ticketBadgeView?.RefreshTicketAmount(forceRefresh: true);
                    }
                }));
        }

        private void ExecuteRemoveFriend(FriendUserDto friend)
        {
            if (_isActionBusy || friend == null)
            {
                return;
            }

            _isActionBusy = true;
            StartCoroutine(FriendsApiClient.RemoveFriend(friend.UserId, result =>
            {
                _isActionBusy = false;
                if (this == null) return;

                if (result != null && result.Success)
                {
                    _cachedFriends.RemoveAll(f => string.Equals(f.UserId, friend.UserId, StringComparison.Ordinal));
                    RenderFriendsList();
                    ShowFriendsToast($"Đã hủy kết bạn với {friend.Username}.");
                }
                else
                {
                    ShowFriendsToast(result != null && !string.IsNullOrWhiteSpace(result.Message)
                        ? result.Message
                        : "Không thể hủy kết bạn.");
                }
            }));
        }

        // =========================================================================
        // 4. INCOMING FRIEND REQUESTS (ACCEPT / REJECT)
        // =========================================================================
        public void RefreshIncomingRequests()
        {
            if (!isActiveAndEnabled || _isLoadingRequests)
            {
                return;
            }

            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn)
            {
                _cachedRequests.Clear();
                RenderIncomingRequests();
                return;
            }

            _isLoadingRequests = true;
            UpdateFriendsEmptyIndicator();
            StartCoroutine(FriendsApiClient.GetIncomingRequests(result =>
            {
                _isLoadingRequests = false;
                if (this == null) return;

                if (result != null && result.Success)
                {
                    _cachedRequests = result.Items;
                    RenderIncomingRequests();
                }
                else
                {
                    RenderIncomingRequests();
                }
            }));
        }

        private void RenderIncomingRequests()
        {
            ClearSpawnedRows(_spawnedRequestRows);

            if (_requestsContent == null || _requestRowTemplate == null)
            {
                return;
            }

            for (int i = 0; i < _cachedRequests.Count; i++)
            {
                FriendRequestDto req = _cachedRequests[i];
                GameObject row = Instantiate(_requestRowTemplate, _requestsContent);
                row.name = $"RequestRow_{i}";
                row.SetActive(true);
                _spawnedRequestRows.Add(row);

                TMP_Text nameLabel = FindTmp(row.transform, "Friend") ?? row.GetComponentInChildren<TMP_Text>(true);
                if (nameLabel != null)
                {
                    nameLabel.text = string.IsNullOrWhiteSpace(req.Username) ? "Người chơi" : req.Username;
                }

                Transform activeDot = row.transform.Find("Active");
                if (activeDot != null)
                {
                    // Privacy: hide online status indicator for pending (non-accepted) friend requests.
                    activeDot.gameObject.SetActive(false);
                }

                Button acceptBtn = FindButton(row.transform, "Accept");
                Button denyBtn = FindButton(row.transform, "Deny");

                if (acceptBtn != null)
                {
                    acceptBtn.onClick = new Button.ButtonClickedEvent();
                    acceptBtn.onClick.AddListener(() => OnAcceptRequestClicked(req, acceptBtn, denyBtn));
                }

                if (denyBtn != null)
                {
                    denyBtn.onClick = new Button.ButtonClickedEvent();
                    denyBtn.onClick.AddListener(() => OnRejectRequestClicked(req, acceptBtn, denyBtn));
                }
            }

            UpdateFriendsEmptyIndicator();
        }

        private void OnAcceptRequestClicked(FriendRequestDto req, Button acceptBtn, Button denyBtn)
        {
            if (_isActionBusy || req == null)
            {
                return;
            }

            _isActionBusy = true;
            if (acceptBtn != null) acceptBtn.interactable = false;
            if (denyBtn != null) denyBtn.interactable = false;

            StartCoroutine(FriendsApiClient.AcceptFriendRequest(req.FriendshipId, result =>
            {
                _isActionBusy = false;
                if (this == null) return;

                if (result != null && result.Success)
                {
                    _cachedRequests.RemoveAll(r => string.Equals(r.FriendshipId, req.FriendshipId, StringComparison.Ordinal));
                    RenderIncomingRequests();
                    RefreshFriendsList();
                    ShowFriendsToast($"Đã kết bạn với {req.Username}!");
                }
                else
                {
                    if (acceptBtn != null) acceptBtn.interactable = true;
                    if (denyBtn != null) denyBtn.interactable = true;
                    ShowFriendsToast(result != null && !string.IsNullOrWhiteSpace(result.Message)
                        ? result.Message
                        : "Không thể chấp nhận lời mời.");
                }
            }));
        }

        private void OnRejectRequestClicked(FriendRequestDto req, Button acceptBtn, Button denyBtn)
        {
            if (_isActionBusy || req == null)
            {
                return;
            }

            _isActionBusy = true;
            if (acceptBtn != null) acceptBtn.interactable = false;
            if (denyBtn != null) denyBtn.interactable = false;

            StartCoroutine(FriendsApiClient.RejectFriendRequest(req.FriendshipId, result =>
            {
                _isActionBusy = false;
                if (this == null) return;

                if (result != null && result.Success)
                {
                    _cachedRequests.RemoveAll(r => string.Equals(r.FriendshipId, req.FriendshipId, StringComparison.Ordinal));
                    RenderIncomingRequests();
                    ShowFriendsToast($"Đã từ chối lời mời của {req.Username}.");
                }
                else
                {
                    if (acceptBtn != null) acceptBtn.interactable = true;
                    if (denyBtn != null) denyBtn.interactable = true;
                    ShowFriendsToast(result != null && !string.IsNullOrWhiteSpace(result.Message)
                        ? result.Message
                        : "Không thể từ chối lời mời.");
                }
            }));
        }

        // =========================================================================
        // 5. SEARCH FRIENDS & SEND / AUTO-ACCEPT REQUEST
        // =========================================================================
        private void HandleSearchSubmitted(string _)
        {
            TriggerUserSearch();
        }

        public void TriggerUserSearch()
        {
            if (_isSearching || _searchInput == null)
            {
                return;
            }

            string query = _searchInput.text != null ? _searchInput.text.Trim() : string.Empty;
            if (query.Length < 2)
            {
                ShowSearchToast("Nhập tối thiểu 2 ký tự để tìm kiếm.");
                return;
            }

            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn)
            {
                ShowSearchToast("Vui lòng đăng nhập lại.");
                return;
            }

            _isSearching = true;
            if (_searchSubmitBtn != null) _searchSubmitBtn.interactable = false;
            UpdateSearchEmptyIndicator();

            StartCoroutine(FriendsApiClient.SearchUsers(query, result =>
            {
                _isSearching = false;
                if (this == null) return;

                if (_searchSubmitBtn != null) _searchSubmitBtn.interactable = true;

                if (result != null && result.Success)
                {
                    RenderSearchResults(result.Items);
                }
                else
                {
                    ClearSpawnedRows(_spawnedSearchRows);
                    UpdateSearchEmptyIndicator();
                    ShowSearchToast(result != null && !string.IsNullOrWhiteSpace(result.Message)
                        ? result.Message
                        : "Không thể tìm kiếm người chơi.");
                }
            }));
        }

        private void RenderSearchResults(List<FriendSearchResultDto> results)
        {
            ClearSpawnedRows(_spawnedSearchRows);

            if (_searchContent == null || _searchRowTemplate == null)
            {
                UpdateSearchEmptyIndicator();
                return;
            }

            if (results == null || results.Count == 0)
            {
                UpdateSearchEmptyIndicator();
                return;
            }

            for (int i = 0; i < results.Count; i++)
            {
                FriendSearchResultDto user = results[i];
                GameObject row = Instantiate(_searchRowTemplate, _searchContent);
                row.name = $"SearchRow_{i}";
                row.SetActive(true);
                _spawnedSearchRows.Add(row);

                TMP_Text nameLabel = FindTmp(row.transform, "Friend") ?? row.GetComponentInChildren<TMP_Text>(true);
                if (nameLabel != null)
                {
                    nameLabel.text = string.IsNullOrWhiteSpace(user.Username) ? "Người chơi" : user.Username;
                    // Prevent username text box from intercepting clicks meant for action buttons.
                    nameLabel.raycastTarget = false;
                }

                Transform activeDot = row.transform.Find("Active");
                if (activeDot != null)
                {
                    // Privacy: hide online status indicator on public search results.
                    activeDot.gameObject.SetActive(false);
                }

                Button addBtn = FindButton(row.transform, "AddButton");
                GameObject doneObj = row.transform.Find("Done") != null ? row.transform.Find("Done").gameObject : null;

                ApplySearchRowVisualAndBinding(row, user, user.RelationStatus, addBtn, doneObj);
            }

            UpdateSearchEmptyIndicator();
        }

        private void ApplySearchRowVisualAndBinding(
            GameObject row,
            FriendSearchResultDto user,
            FriendRelationStatus status,
            Button addBtn,
            GameObject doneObj)
        {
            if (row == null)
            {
                return;
            }

            if (addBtn != null)
            {
                addBtn.onClick.RemoveAllListeners();
                addBtn.onClick = new Button.ButtonClickedEvent();
            }

            if (status == FriendRelationStatus.None)
            {
                if (addBtn != null)
                {
                    addBtn.gameObject.SetActive(true);
                    addBtn.interactable = true;
                    addBtn.onClick.AddListener(() => OnSearchActionClicked(row, user, status, addBtn, doneObj));
                }

                if (doneObj != null)
                {
                    doneObj.SetActive(false);
                }

                return;
            }

            // Hide '+' button for PendingReceived / PendingSent / Friend and manage the green checkmark ('Done').
            if (addBtn != null)
            {
                addBtn.gameObject.SetActive(false);
            }

            if (doneObj == null)
            {
                return;
            }

            doneObj.SetActive(true);
            Image doneImg = doneObj.GetComponent<Image>();
            Button doneBtn = doneObj.GetComponent<Button>();
            if (doneBtn == null)
            {
                doneBtn = doneObj.AddComponent<Button>();
                doneBtn.targetGraphic = doneImg;
            }

            doneBtn.onClick.RemoveAllListeners();
            doneBtn.onClick = new Button.ButtonClickedEvent();

            if (status == FriendRelationStatus.PendingReceived)
            {
                // Actionable bright green checkmark: clicking accepts the incoming request.
                SetGraphicAlpha(doneImg, 1f);
                doneBtn.transition = Selectable.Transition.ColorTint;
                doneBtn.interactable = true;
                doneBtn.onClick.AddListener(() => OnSearchActionClicked(row, user, status, doneBtn, doneObj));
            }
            else
            {
                // Non-actionable dimmed checkmark (already sent / already friends): zero duplicate API spam, shows clear status toast on click.
                SetGraphicAlpha(doneImg, 0.42f);
                doneBtn.transition = Selectable.Transition.None;
                doneBtn.interactable = true;

                string statusToast = status == FriendRelationStatus.Friend
                    ? $"Bạn và {user.Username} đã là bạn bè!"
                    : $"Đã gửi lời mời tới {user.Username} (đang chờ phản hồi).";

                doneBtn.onClick.AddListener(() =>
                {
                    Debug.Log($"[CharSelectPanelRight] Search item '{user.Username}' status={status} (raw='{user.RawRelationStatus}'); skipped duplicate request.");
                    ShowSearchToast(statusToast);
                });
            }
        }

        private void OnSearchActionClicked(
            GameObject row,
            FriendSearchResultDto user,
            FriendRelationStatus currentStatus,
            Button triggerBtn,
            GameObject doneObj)
        {
            if (_isActionBusy || user == null || row == null)
            {
                return;
            }

            _isActionBusy = true;
            if (triggerBtn != null) triggerBtn.interactable = false;

            bool isAcceptingIncoming = currentStatus == FriendRelationStatus.PendingReceived &&
                                       !string.IsNullOrWhiteSpace(user.FriendshipId);

            IEnumerator requestRoutine = isAcceptingIncoming
                ? FriendsApiClient.AcceptFriendRequest(user.FriendshipId, HandleResult)
                : FriendsApiClient.SendFriendRequest(user.UserId, HandleResult);

            StartCoroutine(requestRoutine);

            void HandleResult(FriendActionResult result)
            {
                _isActionBusy = false;
                if (this == null || row == null)
                {
                    return;
                }

                Button addBtn = FindButton(row.transform, "AddButton");

                if (result != null && result.Success)
                {
                    FriendRelationStatus nextStatus = (result.AutoAccepted || isAcceptingIncoming)
                        ? FriendRelationStatus.Friend
                        : FriendRelationStatus.PendingSent;

                    ApplySearchRowVisualAndBinding(row, user, nextStatus, addBtn, doneObj);

                    if (nextStatus == FriendRelationStatus.Friend)
                    {
                        RefreshFriendsList();
                        RefreshIncomingRequests();
                        ShowSearchToast($"Đã trở thành bạn bè với {user.Username}!");
                    }
                    else
                    {
                        RefreshIncomingRequests();
                        ShowSearchToast($"Đã gửi lời mời kết bạn tới {user.Username}!");
                    }

                    return;
                }

                string errorCode = result != null ? result.ErrorCode : string.Empty;
                bool isAlreadyHandledConflict = result != null && (
                    result.StatusCode == 409 ||
                    string.Equals(errorCode, "ALREADY_FRIENDS", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(errorCode, "FRIEND_REQUEST_ALREADY_SENT", StringComparison.OrdinalIgnoreCase));

                if (isAlreadyHandledConflict)
                {
                    FriendRelationStatus conflictStatus = string.Equals(errorCode, "ALREADY_FRIENDS", StringComparison.OrdinalIgnoreCase)
                        ? FriendRelationStatus.Friend
                        : FriendRelationStatus.PendingSent;
                    ApplySearchRowVisualAndBinding(row, user, conflictStatus, addBtn, doneObj);

                    string conflictMsg = !string.IsNullOrWhiteSpace(result.Message)
                        ? result.Message
                        : (conflictStatus == FriendRelationStatus.Friend
                            ? $"Bạn và {user.Username} đã là bạn bè!"
                            : $"Đã gửi lời mời tới {user.Username} trước đó.");
                    Debug.LogWarning($"[CharSelectPanelRight] Friend request conflict ({errorCode}, HTTP {result.StatusCode}): {conflictMsg}");
                    ShowSearchToast(conflictMsg);
                    return;
                }

                if (triggerBtn != null) triggerBtn.interactable = true;
                string errMsg = result != null && !string.IsNullOrWhiteSpace(result.Message)
                    ? result.Message
                    : "Không thể gửi lời mời kết bạn.";
                Debug.LogWarning($"[CharSelectPanelRight] Friend request failed (HTTP {result?.StatusCode}, code='{errorCode}'): {errMsg}");
                ShowSearchToast(string.IsNullOrWhiteSpace(errorCode) ? errMsg : $"{errMsg} ({errorCode})");
            }
        }

        private static void SetGraphicAlpha(Graphic graphic, float alpha)
        {
            if (graphic == null)
            {
                return;
            }

            Color c = graphic.color;
            c.a = Mathf.Clamp01(alpha);
            graphic.color = c;
        }

        // =========================================================================
        // 6. SAVED MULTIPLAYER ROOMS (MAX 4 LOCAL SLOTS)
        // =========================================================================
        public void RefreshSavedRooms()
        {
            ClearSpawnedRows(_spawnedRoomRows);

            if (_roomContent == null || _roomRowTemplate == null)
            {
                return;
            }

            List<MultiplayerSaveSlotSummary> slots = MultiplayerLocalSaveSystem.GetAllSlotSummaries();
            int validCount = 0;

            for (int i = 0; i < slots.Count; i++)
            {
                MultiplayerSaveSlotSummary summary = slots[i];
                if (!summary.Exists || summary.Data == null)
                {
                    continue;
                }

                validCount++;
                MultiplayerSaveData save = summary.Data;
                int capturedSlot = summary.SlotIndex;

                GameObject row = Instantiate(_roomRowTemplate, _roomContent);
                row.name = $"SavedRoomSlot_{capturedSlot}";
                row.SetActive(true);
                _spawnedRoomRows.Add(row);

                TMP_Text roomLabel = FindTmp(row.transform, "RoomName") ?? row.GetComponentInChildren<TMP_Text>(true);
                if (roomLabel != null)
                {
                    string sceneLabel = MultiplayerLocalSaveSystem.FormatSceneDisplayLabel(save.SceneName);
                    roomLabel.text = $"{save.RoomName} ({sceneLabel})";
                }

                Button enterBtn = FindButton(row.transform, "EnterButton");
                if (enterBtn != null)
                {
                    enterBtn.onClick = new Button.ButtonClickedEvent();
                    enterBtn.onClick.AddListener(() => OnEnterSavedRoomClicked(capturedSlot));
                }

                Button removeBtn = FindButton(row.transform, "RemoveRoom");
                if (removeBtn != null)
                {
                    // Replace template Inspector SetActive listener so popup displays the exact room name.
                    removeBtn.onClick = new Button.ButtonClickedEvent();
                    removeBtn.onClick.AddListener(() => OnRequestDeleteRoom(capturedSlot, save.RoomName));
                }
            }

            if (_roomNotFoundObj != null)
            {
                _roomNotFoundObj.SetActive(validCount == 0);
            }
        }

        private void OnEnterSavedRoomClicked(int slotIndex)
        {
            if (_isEnteringSavedRoom)
            {
                return;
            }

            if (!MultiplayerLocalSaveSystem.SetPendingLoad(slotIndex))
            {
                ShowRoomToast("File phòng đã lưu không hợp lệ hoặc đã bị xóa.");
                RefreshSavedRooms();
                return;
            }

            string targetScene = string.IsNullOrWhiteSpace(multiplayerSceneName)
                ? "Multiplayer 1"
                : multiplayerSceneName.Trim();

            if (!Application.CanStreamedLevelBeLoaded(targetScene))
            {
                MultiplayerLocalSaveSystem.ClearPendingLoad();
                ShowRoomToast($"Không tìm thấy Scene '{targetScene}'.");
                return;
            }

            _isEnteringSavedRoom = true;
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            CharSelectPreviewRenderer previewRenderer = FindFirstObjectByType<CharSelectPreviewRenderer>(FindObjectsInactive.Include);
            previewRenderer?.SuspendPreview();

            if (GameSceneManager.Instance != null)
            {
                GameSceneManager.Instance.ForceLoadScene(targetScene);
            }
            else
            {
                SceneManager.LoadScene(targetScene, LoadSceneMode.Single);
            }
        }

        private void OnRequestDeleteRoom(int slotIndex, string roomName)
        {
            _pendingDeleteRoomSlot = slotIndex;
            _pendingDeleteRoomName = string.IsNullOrWhiteSpace(roomName) ? $"Slot {slotIndex}" : roomName;

            if (_roomConfirmPopup != null)
            {
                if (_roomConfirmText != null)
                {
                    _roomConfirmText.text = $"Bạn Có Chắc \nMuốn Xóa Phòng {_pendingDeleteRoomName}?";
                }

                _roomConfirmPopup.SetActive(true);
                _roomConfirmPopup.transform.SetAsLastSibling();
            }
            else
            {
                OnRoomConfirmYesClicked();
            }
        }

        private void OnRoomConfirmYesClicked()
        {
            int targetSlot = _pendingDeleteRoomSlot;
            string roomName = _pendingDeleteRoomName;
            ClearRoomConfirmState();

            if (_roomConfirmPopup != null)
            {
                _roomConfirmPopup.SetActive(false);
            }

            if (targetSlot < 1 || targetSlot > MultiplayerLocalSaveSystem.MaxMultiSaveSlots)
            {
                return;
            }

            MultiplayerLocalSaveSystem.DeleteSlot(targetSlot);
            RefreshSavedRooms();
            ShowRoomToast($"Đã xóa phòng {roomName}.");
        }

        private void ClearRoomConfirmState()
        {
            _pendingDeleteRoomSlot = -1;
            _pendingDeleteRoomName = string.Empty;
        }

        // =========================================================================
        // 7. TOAST & CLEANUP HELPERS
        // =========================================================================
        private void ShowFriendsToast(string message)
        {
            if (_friendsToastObj == null) return;
            if (_friendsToastRoutine != null) StopCoroutine(_friendsToastRoutine);
            _friendsToastRoutine = StartCoroutine(ShowToastRoutine(_friendsToastObj, _friendsToastText, message, () => _friendsToastRoutine = null));
        }

        private void ShowSearchToast(string message)
        {
            if (_searchToastObj == null) return;
            if (_searchToastRoutine != null) StopCoroutine(_searchToastRoutine);
            _searchToastRoutine = StartCoroutine(ShowToastRoutine(_searchToastObj, _searchToastText, message, () => _searchToastRoutine = null));
        }

        private void ShowRoomToast(string message)
        {
            if (_roomToastObj == null) return;
            if (_roomToastRoutine != null) StopCoroutine(_roomToastRoutine);
            _roomToastRoutine = StartCoroutine(ShowToastRoutine(_roomToastObj, _roomToastText, message, () => _roomToastRoutine = null));
        }

        private IEnumerator ShowToastRoutine(GameObject toastObj, TMP_Text label, string message, Action onDone)
        {
            if (label != null)
            {
                label.text = message ?? string.Empty;
            }

            toastObj.SetActive(true);
            toastObj.transform.SetAsLastSibling();
            yield return new WaitForSecondsRealtime(Mathf.Max(0.8f, toastDurationSeconds));

            if (toastObj != null)
            {
                toastObj.SetActive(false);
            }

            onDone?.Invoke();
        }

        private void CancelActiveGiftRequest()
        {
            if (_activeGiftHandle != null)
            {
                _activeGiftHandle.Cancel();
                _activeGiftHandle = null;
            }
        }

        private static void ClearSpawnedRows(List<GameObject> rows)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] != null)
                {
                    Destroy(rows[i]);
                }
            }

            rows.Clear();
        }

        private static Button FindButton(Transform parent, string relativePath)
        {
            Transform tf = parent != null ? parent.Find(relativePath) : null;
            return tf != null ? tf.GetComponent<Button>() : null;
        }

        private static TMP_Text FindTmp(Transform parent, string relativePath)
        {
            Transform tf = parent != null ? parent.Find(relativePath) : null;
            return tf != null ? tf.GetComponent<TMP_Text>() : null;
        }
    }
}

