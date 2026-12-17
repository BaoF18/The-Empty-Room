using System;
using System.Collections;
using System.Collections.Generic;
using TER.Auth;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.Video;

namespace TER.Player.Character
{
    /// <summary>
    /// Controls CanvasChar in CharSelect.unity:
    /// 1) Real-time updates the left vertical scrolling banner (InfiniteVerticalTextScroll) and center PanelName texts.
    /// 2) Populates the right vertical ScrollChar list from CharacterCatalog + Store API (with offline fallback),
    ///    allowing previewing ALL characters while enforcing Owned-only equip on Done ("&lt; XONG").
    /// </summary>
    [DisallowMultipleComponent]
    public class CharSelectCanvasController : MonoBehaviour
    {
        [Header("Data Source")]
        [SerializeField] private CharacterCatalog catalog;
        [SerializeField] private bool syncWithStoreApi = true;
        [SerializeField] private float storeRequestTimeoutSeconds = 8f;

        [Header("Feature 1 — Banner & Character Info Texts")]
        [SerializeField] private InfiniteVerticalTextScroll verticalBannerScroll;
        [SerializeField] private TMP_Text statusOrJobSubLabel;   // PanelName/CharJob
        [SerializeField] private TMP_Text jobTitleLabel;         // PanelName/CharName (1)
        [SerializeField] private TMP_Text shadowNameLabel;       // PanelName/CharName (2)
        [SerializeField] private TMP_Text primaryNameLabel;      // PanelName/CharName (3)

        [Header("Feature 2 — Right Vertical Selector List")]
        [SerializeField] private ScrollRect scrollRect;          // PanelRight/ScrollChar
        [SerializeField] private RectTransform slotContainer;    // PanelRight/ScrollChar/CharSelect
        [SerializeField] private GameObject slotTemplate;        // PanelRight/ScrollChar/CharSelect/Char
        [SerializeField] private float scrollWheelSensitivity = 35f;

        [Header("Showcase Preview & Canvas Sync")]
        [SerializeField] private CharSelectPreviewRenderer previewRenderer;
        [SerializeField] private Button doneButton;              // PanelTopLeft/ButtonDone
        [SerializeField] private GameObject canvasMainRoot;      // CanvasMain (optional sync on Done)
        [SerializeField] private RawImage canvasMainPreviewImage;
        [SerializeField] private VideoPlayer canvasMainPreviewVideo;

        private sealed class ShowcaseEntry
        {
            public string characterId;
            public string displayName;
            public string jobTitle;
            public CharacterDefinition definition;
            public string remoteThumbnailUrl;
            public Texture2D loadedRemoteTexture;
        }

        [Serializable]
        private class StoreSkinsWrapper
        {
            public bool success;
            public StoreSkinDto[] data;
            public StoreSkinDto[] skins;
        }

        [Serializable]
        private class StoreSkinDto
        {
            public string id;
            public string skinId;
            public string itemKey;
            public string name;
            public string displayName;
            public string role;
            public string jobTitle;
            public string category;
            public string status;
            public bool isActive = true;
            public string imageUrl;
            public string thumbnailUrl;
            public string[] images;
        }

        private readonly List<ShowcaseEntry> _entries = new List<ShowcaseEntry>(8);
        private readonly List<CharSelectSlotItem> _slotItems = new List<CharSelectSlotItem>(8);
        private readonly List<Texture2D> _remoteTexturesToDispose = new List<Texture2D>(8);

        private string _equippedCharacterId = CharacterSelection.DefaultId;
        private string _viewedCharacterId = CharacterSelection.DefaultId;
        private TMP_FontAsset _uiFont;
        private bool _initialized;
        private bool _storeSyncRequested;
        private Coroutine _storeSyncCoroutine;
        private int _lastDoneFrame = -1;

        private void Awake()
        {
            AutoResolveSceneReferences();
            LoadCatalogIfNeeded();
        }

        private void OnEnable()
        {
            AutoResolveSceneReferences();
            LoadCatalogIfNeeded();

            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.OnOwnedCharactersUpdated += HandleOwnedCharactersUpdated;
                if (AuthManager.Instance.IsLoggedIn)
                {
                    AuthManager.Instance.RefreshOwnedItems();
                }
            }

            if (doneButton != null)
            {
                doneButton.onClick.RemoveListener(OnDoneButtonClicked);
                doneButton.onClick.AddListener(OnDoneButtonClicked);
            }

            if (scrollRect != null)
            {
                scrollRect.scrollSensitivity = scrollWheelSensitivity;
                scrollRect.horizontal = false;
                scrollRect.vertical = true;
            }

            if (!_initialized)
            {
                BuildEntriesFromLocalCatalog();
                RebuildSlotList();
                _initialized = true;
            }

            _equippedCharacterId = ResolveValidEquippedCharacterId();
            string initialViewId = ContainsEntry(_equippedCharacterId)
                ? _equippedCharacterId
                : (_entries.Count > 0 ? _entries[0].characterId : CharacterSelection.DefaultId);

            SelectCharacterForPreview(initialViewId, equipIfOwned: false);
            ResetScrollToTop();

            if (syncWithStoreApi && !_storeSyncRequested)
            {
                _storeSyncRequested = true;
                _storeSyncCoroutine = StartCoroutine(SyncStoreCatalogRoutine());
            }
        }

        private void OnDisable()
        {
            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.OnOwnedCharactersUpdated -= HandleOwnedCharactersUpdated;
            }

            if (doneButton != null)
            {
                doneButton.onClick.RemoveListener(OnDoneButtonClicked);
            }

            if (_storeSyncCoroutine != null)
            {
                StopCoroutine(_storeSyncCoroutine);
                _storeSyncCoroutine = null;
                _storeSyncRequested = false;
            }

            if (previewRenderer != null)
            {
                // Commit valid equipped character and sync CanvasMain even when Inspector SetActive(false) runs first.
                CommitEquippedAndSyncMain();
            }
        }

        private void OnDestroy()
        {
            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.OnOwnedCharactersUpdated -= HandleOwnedCharactersUpdated;
            }

            if (doneButton != null)
            {
                doneButton.onClick.RemoveListener(OnDoneButtonClicked);
            }

            for (int i = 0; i < _remoteTexturesToDispose.Count; i++)
            {
                if (_remoteTexturesToDispose[i] != null)
                {
                    Destroy(_remoteTexturesToDispose[i]);
                }
            }
            _remoteTexturesToDispose.Clear();
        }

        /// <summary>
        /// Confirms the valid equipped character (ignoring unowned previews), syncs CanvasMain's preview,
        /// and preserves gameplay/multiplayer selection integrity.
        /// </summary>
        public void OnDoneButtonClicked()
        {
            CommitEquippedAndSyncMain();
        }

        private void CommitEquippedAndSyncMain()
        {
            if (_lastDoneFrame == Time.frameCount)
            {
                return;
            }
            _lastDoneFrame = Time.frameCount;

            // Only commit the currently viewed character if the player actually owns it.
            if (!string.IsNullOrWhiteSpace(_viewedCharacterId) && IsCharacterOwned(_viewedCharacterId))
            {
                _equippedCharacterId = _viewedCharacterId;
            }
            else
            {
                _equippedCharacterId = ResolveValidEquippedCharacterId();
            }

            CharacterSelection.SelectedId = _equippedCharacterId;
            if (PlayerCharacterAppearance.Local != null)
            {
                PlayerCharacterAppearance.Local.EnforceOwnedSelection();
            }

            if (previewRenderer != null)
            {
                CharacterDefinition equippedDef = catalog != null ? catalog.GetOrDefault(_equippedCharacterId) : null;
                if (canvasMainPreviewImage != null && equippedDef != null)
                {
                    previewRenderer.ApplyToExternalPreview(canvasMainPreviewImage, canvasMainPreviewVideo, equippedDef);
                }
                else
                {
                    previewRenderer.SuspendPreview();
                }
            }
        }

        private void HandleOwnedCharactersUpdated()
        {
            _equippedCharacterId = ResolveValidEquippedCharacterId();
            RefreshSlotStates();

            ShowcaseEntry viewed = FindEntry(_viewedCharacterId);
            if (viewed != null)
            {
                UpdateInfoTexts(viewed);
            }
        }

        private void HandleSlotClicked(string characterId)
        {
            SelectCharacterForPreview(characterId, equipIfOwned: true);
        }

        private void SelectCharacterForPreview(string characterId, bool equipIfOwned)
        {
            ShowcaseEntry entry = FindEntry(characterId);
            if (entry == null && _entries.Count > 0)
            {
                entry = _entries[0];
            }

            if (entry == null)
            {
                return;
            }

            _viewedCharacterId = entry.characterId;

            if (equipIfOwned && IsCharacterOwned(entry.characterId))
            {
                _equippedCharacterId = entry.characterId;
                CharacterSelection.SelectedId = _equippedCharacterId;

                if (PlayerCharacterAppearance.Local != null)
                {
                    PlayerCharacterAppearance.Local.EnforceOwnedSelection();
                }
            }

            UpdateBannerText(entry);
            UpdateInfoTexts(entry);
            UpdateCenterPreview(entry);
            RefreshSlotStates();
        }

        private void UpdateBannerText(ShowcaseEntry entry)
        {
            if (verticalBannerScroll == null || entry == null)
            {
                return;
            }

            string bannerLabel = FormatBannerName(entry.displayName);
            verticalBannerScroll.SetScrollingText(bannerLabel, autoResizeWidth: true);
        }

        private void UpdateInfoTexts(ShowcaseEntry entry)
        {
            bool owned = IsCharacterOwned(entry.characterId);
            bool equipped = string.Equals(entry.characterId, _equippedCharacterId, StringComparison.OrdinalIgnoreCase);

            if (statusOrJobSubLabel != null)
            {
                if (equipped)
                    statusOrJobSubLabel.text = "ĐÃ SỞ HỮU  •  ĐANG TRANG BỊ";
                else if (owned)
                    statusOrJobSubLabel.text = "ĐÃ SỞ HỮU  •  BẤM ĐỂ TRANG BỊ";
                else
                    statusOrJobSubLabel.text = "CỬA HÀNG  •  CHƯA SỞ HỮU";
            }

            if (jobTitleLabel != null)
            {
                jobTitleLabel.text = string.IsNullOrWhiteSpace(entry.jobTitle)
                    ? GetDefaultJobTitle(entry.characterId)
                    : entry.jobTitle.Trim().ToUpperInvariant();
            }

            string formattedName = FormatDisplayNameTwoLines(entry.displayName);
            if (shadowNameLabel != null)
            {
                ConfigureNameAutoSize(shadowNameLabel);
                shadowNameLabel.text = formattedName;
            }

            if (primaryNameLabel != null)
            {
                ConfigureNameAutoSize(primaryNameLabel);
                primaryNameLabel.text = formattedName;
            }
        }

        private static void ConfigureNameAutoSize(TMP_Text label)
        {
            label.enableAutoSizing = true;
            label.fontSizeMin = 64f;
            label.fontSizeMax = 150f;
        }

        private void UpdateCenterPreview(ShowcaseEntry entry)
        {
            if (previewRenderer == null || entry == null)
            {
                return;
            }

            previewRenderer.ShowCharacter(entry.definition, entry.loadedRemoteTexture);
        }

        private void BuildEntriesFromLocalCatalog()
        {
            _entries.Clear();

            if (catalog == null || catalog.characters == null)
            {
                return;
            }

            // Ensure default character ("kane") always appears first.
            CharacterDefinition defaultDef = catalog.GetOrDefault(catalog.DefaultId);
            if (defaultDef != null)
            {
                AddOrUpdateEntryFromDefinition(defaultDef);
            }

            for (int i = 0; i < catalog.characters.Count; i++)
            {
                CharacterDefinition def = catalog.characters[i];
                if (def != null)
                {
                    AddOrUpdateEntryFromDefinition(def);
                }
            }
        }

        private void AddOrUpdateEntryFromDefinition(CharacterDefinition def)
        {
            if (def == null)
            {
                return;
            }

            string id = string.IsNullOrWhiteSpace(def.characterId) ? def.name : def.characterId.Trim();
            ShowcaseEntry existing = FindEntry(id);
            if (existing != null)
            {
                existing.definition = def;
                if (string.IsNullOrWhiteSpace(existing.displayName)) existing.displayName = def.displayName;
                if (string.IsNullOrWhiteSpace(existing.jobTitle)) existing.jobTitle = ResolveJobTitle(def);
                return;
            }

            _entries.Add(new ShowcaseEntry
            {
                characterId = id,
                displayName = string.IsNullOrWhiteSpace(def.displayName) ? id : def.displayName.Trim(),
                jobTitle = ResolveJobTitle(def),
                definition = def
            });
        }

        private void RebuildSlotList()
        {
            if (slotContainer == null || slotTemplate == null)
            {
                return;
            }

            // Keep the first template object inactive and clear any static placeholder siblings or old dynamic clones.
            slotTemplate.SetActive(false);
            for (int i = slotContainer.childCount - 1; i >= 0; i--)
            {
                GameObject child = slotContainer.GetChild(i).gameObject;
                if (child != slotTemplate)
                {
                    Destroy(child);
                }
            }
            _slotItems.Clear();

            // Configure content rect to anchor cleanly at the top so vertical scrolling starts from item #1.
            slotContainer.anchorMin = new Vector2(0.5f, 1f);
            slotContainer.anchorMax = new Vector2(0.5f, 1f);
            slotContainer.pivot = new Vector2(0.5f, 1f);

            for (int i = 0; i < _entries.Count; i++)
            {
                ShowcaseEntry entry = _entries[i];
                GameObject cardObj = Instantiate(slotTemplate, slotContainer);
                cardObj.name = $"CharSlot_{entry.characterId}";
                cardObj.SetActive(true);

                CharSelectSlotItem slotItem = cardObj.GetComponent<CharSelectSlotItem>();
                if (slotItem == null)
                {
                    slotItem = cardObj.AddComponent<CharSelectSlotItem>();
                }

                Texture portrait = ResolveImmediatePortrait(entry);
                bool owned = IsCharacterOwned(entry.characterId);
                bool equipped = string.Equals(entry.characterId, _equippedCharacterId, StringComparison.OrdinalIgnoreCase);
                bool selected = string.Equals(entry.characterId, _viewedCharacterId, StringComparison.OrdinalIgnoreCase);

                slotItem.Setup(
                    entry.characterId,
                    entry.displayName,
                    portrait,
                    owned,
                    equipped,
                    selected,
                    _uiFont,
                    HandleSlotClicked);

                _slotItems.Add(slotItem);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(slotContainer);
        }

        private Texture ResolveImmediatePortrait(ShowcaseEntry entry)
        {
            if (entry.loadedRemoteTexture != null)
            {
                return entry.loadedRemoteTexture;
            }

            if (entry.definition != null && entry.definition.thumbnail != null)
            {
                return entry.definition.thumbnail.texture;
            }

            if (previewRenderer != null && entry.definition != null && entry.definition.visualPrefab != null)
            {
                return previewRenderer.GetOrCapturePortrait(entry.definition);
            }

            return null;
        }

        private void RefreshSlotStates()
        {
            for (int i = 0; i < _slotItems.Count; i++)
            {
                CharSelectSlotItem item = _slotItems[i];
                if (item == null) continue;

                bool owned = IsCharacterOwned(item.CharacterId);
                bool equipped = string.Equals(item.CharacterId, _equippedCharacterId, StringComparison.OrdinalIgnoreCase);
                bool selected = string.Equals(item.CharacterId, _viewedCharacterId, StringComparison.OrdinalIgnoreCase);
                item.SetState(owned, equipped, selected);
            }
        }

        private void ResetScrollToTop()
        {
            if (scrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                scrollRect.verticalNormalizedPosition = 1f;
            }
        }

        private IEnumerator SyncStoreCatalogRoutine()
        {
            string apiBase = AuthConfig.ApiBaseUrl;
            if (string.IsNullOrWhiteSpace(apiBase))
            {
                yield break;
            }

            bool merged = false;

            // 1. Try public Web Store skins endpoint (/api/store/skins).
            using (UnityWebRequest req = UnityWebRequest.Get($"{apiBase}/api/store/skins"))
            {
                req.timeout = Mathf.Max(3, Mathf.RoundToInt(storeRequestTimeoutSeconds));
                req.SetRequestHeader("Accept", "application/json");
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrWhiteSpace(req.downloadHandler.text))
                {
                    merged = TryMergeStoreSkinsJson(req.downloadHandler.text);
                }
            }

            // 2. Fallback to authenticated /api/paid-items if logged in and /api/store/skins did not return data.
            if (!merged && AuthManager.Instance != null && AuthManager.Instance.IsLoggedIn && !string.IsNullOrEmpty(AuthManager.Instance.Token))
            {
                using (UnityWebRequest req = UnityWebRequest.Get($"{apiBase}/api/paid-items"))
                {
                    req.timeout = Mathf.Max(3, Mathf.RoundToInt(storeRequestTimeoutSeconds));
                    req.SetRequestHeader("Authorization", $"Bearer {AuthManager.Instance.Token}");
                    req.SetRequestHeader("Accept", "application/json");
                    yield return req.SendWebRequest();

                    if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrWhiteSpace(req.downloadHandler.text))
                    {
                        TryMergePaidItemsJson(req.downloadHandler.text);
                    }
                }
            }

            if (this == null || !isActiveAndEnabled)
            {
                yield break;
            }

            RebuildSlotList();
            ShowcaseEntry viewed = FindEntry(_viewedCharacterId);
            if (viewed != null)
            {
                UpdateBannerText(viewed);
                UpdateInfoTexts(viewed);
            }

            // Download any remote store thumbnails asynchronously for skins that expose imageUrl.
            for (int i = 0; i < _entries.Count; i++)
            {
                ShowcaseEntry entry = _entries[i];
                if (entry.loadedRemoteTexture != null || string.IsNullOrWhiteSpace(entry.remoteThumbnailUrl))
                {
                    continue;
                }

                // Prefer local designer thumbnail sprite when explicitly set.
                if (entry.definition != null && entry.definition.thumbnail != null)
                {
                    continue;
                }

                yield return DownloadThumbnailRoutine(entry);
            }

            _storeSyncCoroutine = null;
        }

        private bool TryMergeStoreSkinsJson(string rawJson)
        {
            try
            {
                string wrappedJson = rawJson.TrimStart().StartsWith("[")
                    ? $"{{\"success\":true,\"data\":{rawJson}}}"
                    : rawJson;

                StoreSkinsWrapper parsed = JsonUtility.FromJson<StoreSkinsWrapper>(wrappedJson);
                StoreSkinDto[] items = parsed != null
                    ? (parsed.data != null && parsed.data.Length > 0 ? parsed.data : parsed.skins)
                    : null;

                if (items == null || items.Length == 0)
                {
                    return false;
                }

                for (int i = 0; i < items.Length; i++)
                {
                    StoreSkinDto dto = items[i];
                    if (dto == null) continue;

                    if (!dto.isActive || string.Equals(dto.status, "hidden", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string key = FirstNonEmpty(dto.itemKey, dto.skinId, dto.id);
                    if (string.IsNullOrWhiteSpace(key)) continue;
                    key = key.Trim();

                    string name = FirstNonEmpty(dto.displayName, dto.name, key);
                    string role = FirstNonEmpty(dto.jobTitle, dto.role, dto.category);
                    string thumbUrl = FirstNonEmpty(
                        dto.thumbnailUrl,
                        dto.imageUrl,
                        dto.images != null && dto.images.Length > 0 ? dto.images[0] : null);

                    ShowcaseEntry existing = FindEntry(key);
                    if (existing != null)
                    {
                        if (!string.IsNullOrWhiteSpace(name)) existing.displayName = name.Trim();
                        if (!string.IsNullOrWhiteSpace(role)) existing.jobTitle = role.Trim();
                        if (!string.IsNullOrWhiteSpace(thumbUrl)) existing.remoteThumbnailUrl = thumbUrl.Trim();
                    }
                    else
                    {
                        CharacterDefinition matchedDef = catalog != null ? catalog.GetOrDefault(key) : null;
                        bool exactMatch = matchedDef != null && string.Equals(matchedDef.characterId, key, StringComparison.OrdinalIgnoreCase);

                        _entries.Add(new ShowcaseEntry
                        {
                            characterId = key,
                            displayName = name.Trim(),
                            jobTitle = string.IsNullOrWhiteSpace(role) ? GetDefaultJobTitle(key) : role.Trim(),
                            definition = exactMatch ? matchedDef : null,
                            remoteThumbnailUrl = thumbUrl != null ? thumbUrl.Trim() : null
                        });
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CharSelectCanvasController] Failed to parse /api/store/skins ({ex.Message}). Using local CharacterCatalog.", this);
                return false;
            }
        }

        private void TryMergePaidItemsJson(string rawJson)
        {
            try
            {
                PaidItemsApiResponse parsed = JsonUtility.FromJson<PaidItemsApiResponse>(rawJson);
                if (parsed == null || !parsed.success || parsed.data == null)
                {
                    return;
                }

                for (int i = 0; i < parsed.data.Length; i++)
                {
                    PaidItem item = parsed.data[i];
                    if (item == null || string.IsNullOrWhiteSpace(item.itemKey)) continue;

                    string key = item.itemKey.Trim();
                    ShowcaseEntry existing = FindEntry(key);
                    if (existing != null)
                    {
                        if (!string.IsNullOrWhiteSpace(item.name)) existing.displayName = item.name.Trim();
                    }
                    else
                    {
                        _entries.Add(new ShowcaseEntry
                        {
                            characterId = key,
                            displayName = string.IsNullOrWhiteSpace(item.name) ? key : item.name.Trim(),
                            jobTitle = GetDefaultJobTitle(key),
                            definition = null
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CharSelectCanvasController] Failed to parse /api/paid-items ({ex.Message}). Using local CharacterCatalog.", this);
            }
        }

        private IEnumerator DownloadThumbnailRoutine(ShowcaseEntry entry)
        {
            if (string.IsNullOrWhiteSpace(entry.remoteThumbnailUrl))
            {
                yield break;
            }

            using UnityWebRequest texReq = UnityWebRequestTexture.GetTexture(entry.remoteThumbnailUrl);
            texReq.timeout = Mathf.Max(3, Mathf.RoundToInt(storeRequestTimeoutSeconds));
            yield return texReq.SendWebRequest();

            if (this == null || texReq.result != UnityWebRequest.Result.Success)
            {
                yield break;
            }

            Texture2D tex = DownloadHandlerTexture.GetContent(texReq);
            if (tex == null)
            {
                yield break;
            }

            entry.loadedRemoteTexture = tex;
            _remoteTexturesToDispose.Add(tex);

            for (int i = 0; i < _slotItems.Count; i++)
            {
                if (string.Equals(_slotItems[i].CharacterId, entry.characterId, StringComparison.OrdinalIgnoreCase))
                {
                    _slotItems[i].SetPortrait(tex);
                    break;
                }
            }

            if (entry.definition == null && string.Equals(_viewedCharacterId, entry.characterId, StringComparison.OrdinalIgnoreCase))
            {
                UpdateCenterPreview(entry);
            }
        }

        private bool IsCharacterOwned(string characterId)
        {
            string defaultId = catalog != null ? catalog.DefaultId : CharacterSelection.DefaultId;
            if (!string.IsNullOrWhiteSpace(characterId) &&
                string.Equals(characterId.Trim(), defaultId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (AuthManager.Instance != null && AuthManager.Instance.IsLoggedIn)
            {
                return AuthManager.Instance.IsCharacterOwned(characterId, defaultId);
            }

            return false;
        }

        private string ResolveValidEquippedCharacterId()
        {
            string defaultId = catalog != null ? catalog.DefaultId : CharacterSelection.DefaultId;
            string saved = CharacterSelection.SelectedId;
            return IsCharacterOwned(saved) ? saved : defaultId;
        }

        private ShowcaseEntry FindEntry(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId)) return null;
            string normalized = characterId.Trim();

            for (int i = 0; i < _entries.Count; i++)
            {
                if (string.Equals(_entries[i].characterId, normalized, StringComparison.OrdinalIgnoreCase))
                    return _entries[i];
            }

            return null;
        }

        private bool ContainsEntry(string characterId) => FindEntry(characterId) != null;

        private void LoadCatalogIfNeeded()
        {
            if (catalog == null)
            {
                catalog = Resources.Load<CharacterCatalog>("Character/CharacterCatalog")
                    ?? Resources.Load<CharacterCatalog>("CharacterCatalog");
            }
        }

        private void AutoResolveSceneReferences()
        {
            if (verticalBannerScroll == null)
            {
                Transform bannerTf = transform.Find("PanelMiddleCenter/Bannel/BannerText");
                if (bannerTf != null) verticalBannerScroll = bannerTf.GetComponent<InfiniteVerticalTextScroll>();
            }

            if (statusOrJobSubLabel == null)
            {
                Transform tf = transform.Find("PanelMiddleCenter/PanelName/CharJob");
                if (tf != null) statusOrJobSubLabel = tf.GetComponent<TMP_Text>();
            }

            if (jobTitleLabel == null)
            {
                Transform tf = transform.Find("PanelMiddleCenter/PanelName/CharName (1)");
                if (tf != null) jobTitleLabel = tf.GetComponent<TMP_Text>();
            }

            if (shadowNameLabel == null)
            {
                Transform tf = transform.Find("PanelMiddleCenter/PanelName/CharName (2)");
                if (tf != null) shadowNameLabel = tf.GetComponent<TMP_Text>();
            }

            if (primaryNameLabel == null)
            {
                Transform tf = transform.Find("PanelMiddleCenter/PanelName/CharName (2)/CharName (3)");
                if (tf != null) primaryNameLabel = tf.GetComponent<TMP_Text>();
            }

            if (_uiFont == null && jobTitleLabel != null)
            {
                _uiFont = jobTitleLabel.font;
            }

            if (scrollRect == null)
            {
                Transform tf = transform.Find("PanelRight/ScrollChar");
                if (tf != null) scrollRect = tf.GetComponent<ScrollRect>();
            }

            if (slotContainer == null)
            {
                Transform tf = transform.Find("PanelRight/ScrollChar/CharSelect");
                if (tf != null) slotContainer = tf as RectTransform;
            }

            if (slotTemplate == null && slotContainer != null && slotContainer.childCount > 0)
            {
                Transform firstChild = slotContainer.Find("Char") ?? slotContainer.GetChild(0);
                if (firstChild != null) slotTemplate = firstChild.gameObject;
            }

            if (doneButton == null)
            {
                Transform tf = transform.Find("PanelTopLeft/ButtonDone");
                if (tf != null) doneButton = tf.GetComponent<Button>();
            }

            if (previewRenderer == null)
            {
                previewRenderer = GetComponent<CharSelectPreviewRenderer>();
                if (previewRenderer == null)
                {
                    previewRenderer = gameObject.AddComponent<CharSelectPreviewRenderer>();
                }
            }

            Transform previewTf = transform.Find("PanelRight/CharacterPreview");
            if (previewTf != null)
            {
                previewRenderer.ConfigureTarget(
                    previewTf.GetComponent<RawImage>(),
                    previewTf.GetComponent<VideoPlayer>());
            }

            if (canvasMainRoot == null && gameObject.scene.IsValid())
            {
                GameObject[] roots = gameObject.scene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    if (roots[i] != null && roots[i].name == "CanvasMain")
                    {
                        canvasMainRoot = roots[i];
                        break;
                    }
                }
            }

            if (canvasMainRoot != null && canvasMainPreviewImage == null)
            {
                Transform mainPreviewTf = canvasMainRoot.transform.Find("PanelMiddleCenter/CharacterPreview");
                if (mainPreviewTf != null)
                {
                    canvasMainPreviewImage = mainPreviewTf.GetComponent<RawImage>();
                    canvasMainPreviewVideo = mainPreviewTf.GetComponent<VideoPlayer>();
                }
            }
        }

        private static string FormatBannerName(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return "UNKNOWN";
            }

            return displayName.Trim().ToUpperInvariant();
        }

        private static string FormatDisplayNameTwoLines(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return "UNKNOWN";
            }

            string upper = displayName.Trim().ToUpperInvariant();
            string[] words = upper.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length <= 1)
            {
                return upper;
            }

            // Preserve the staggered 2-line typography ("CHAR\n\t NAME") from PanelName.
            int splitIndex = words.Length == 2 ? 1 : Mathf.CeilToInt(words.Length * 0.5f);
            string line1 = string.Join(" ", words, 0, splitIndex);
            string line2 = string.Join(" ", words, splitIndex, words.Length - splitIndex);
            return $"{line1}\n\t {line2}";
        }

        private static string ResolveJobTitle(CharacterDefinition def)
        {
            if (def != null && !string.IsNullOrWhiteSpace(def.jobTitle))
            {
                return def.jobTitle.Trim();
            }

            return GetDefaultJobTitle(def != null ? def.characterId : string.Empty);
        }

        private static string GetDefaultJobTitle(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId))
            {
                return "SURVIVOR";
            }

            switch (characterId.Trim().ToLowerInvariant())
            {
                case "kane": return "SURVIVOR";
                case "scientist": return "RESEARCHER";
                case "the_boss": return "SYNDICATE BOSS";
                case "vanguard": return "HEAVY VANGUARD";
                case "soldier": return "COMBAT SOLDIER";
                case "rotten_man": return "THE FORSAKEN";
                default: return "CHARACTER";
            }
        }

        private static string FirstNonEmpty(params string[] values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(values[i]))
                {
                    return values[i];
                }
            }
            return null;
        }
    }
}
