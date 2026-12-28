using System;
using System.Collections.Generic;
using TER.Player.Core;
using TER.Player.Survival;
using TER.Player.Visibility;
using TER.TDKHOA.Items;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TER.Player.Character
{
    /// <summary>
    /// Swaps the child visual on the shared player prefab and replicates the choice to the room.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class PlayerCharacterAppearance : NetworkBehaviour
    {
        public static readonly List<PlayerCharacterAppearance> Active = new List<PlayerCharacterAppearance>(4);

        const string HomeScene = "Home";
        const string LobbyScene = "Multiplayer";

        [SerializeField] private CharacterCatalog catalog;
        [SerializeField] private Transform visualRoot;

        readonly NetworkVariable<FixedString32Bytes> netCharacterId = new NetworkVariable<FixedString32Bytes>(
            CharacterSelection.DefaultId,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        readonly List<string> hiddenPartNames = new List<string>(8);
        readonly List<Renderer> matchedRenderers = new List<Renderer>(8);

        GameObject currentVisual;
        string appliedId = string.Empty;

        public static event Action OnAnyCharacterAppearanceChanged;
        public event Action<string> AppearanceChanged;

        /// <summary>
        /// Returns the current character key synchronized for this player instance (falls back to default).
        /// </summary>
        public string SyncedCharacterKey
        {
            get
            {
                if (IsSpawned)
                {
                    string netId = netCharacterId.Value.ToString();
                    if (!string.IsNullOrWhiteSpace(netId))
                        return netId;
                }

                if (!string.IsNullOrWhiteSpace(appliedId))
                    return appliedId;

                return CharacterSelection.DefaultId;
            }
        }

        public static PlayerCharacterAppearance Local
        {
            get
            {
                for (int i = 0; i < Active.Count; i++)
                {
                    PlayerCharacterAppearance candidate = Active[i];
                    if (candidate != null && candidate.IsLocalPlayer)
                        return candidate;
                }

                return null;
            }
        }

        public string CurrentDisplayName
        {
            get
            {
                string effectiveId = ResolveEffectiveLocalCharacterId();
                CharacterDefinition definition = Resolve(effectiveId);
                if (definition != null && !string.IsNullOrWhiteSpace(definition.displayName))
                    return definition.displayName;

                return effectiveId;
            }
        }

        public int AllowedCharacterCount => catalog != null ? catalog.CountAllowed(IsCharacterAllowed) : 0;

        public bool IsLocalPlayer
        {
            get
            {
                if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                    return IsSpawned && IsOwner;

                return true;
            }
        }

        public bool CanChangeAppearance
        {
            get
            {
                if (!IsLocalPlayer || catalog == null || catalog.Count == 0)
                    return false;

                string sceneName = SceneManager.GetActiveScene().name;
                bool inMenuOrLobby = sceneName == HomeScene || sceneName == "Home 1"
                    || sceneName == LobbyScene || sceneName == "Multiplayer 1"
                    || sceneName == "CharSelect";
                if (!inMenuOrLobby)
                    return false;

                PlayerSurvivalState survival = GetComponent<PlayerSurvivalState>();
                return survival == null || !survival.IsSpawned || survival.IsAlive;
            }
        }

        void OnEnable()
        {
            if (!Active.Contains(this))
                Active.Add(this);

            if (TER.Auth.AuthManager.Instance != null)
                TER.Auth.AuthManager.Instance.OnOwnedCharactersUpdated += HandleOwnedCharactersUpdated;
        }

        void OnDisable()
        {
            Active.Remove(this);

            if (TER.Auth.AuthManager.Instance != null)
                TER.Auth.AuthManager.Instance.OnOwnedCharactersUpdated -= HandleOwnedCharactersUpdated;
        }

        void Awake()
        {
            if (catalog == null)
                catalog = Resources.Load<CharacterCatalog>("Character/CharacterCatalog")
                    ?? Resources.Load<CharacterCatalog>("CharacterCatalog");

            PlayerVisibilityController visibility = GetComponent<PlayerVisibilityController>();
            visibility?.CopyHiddenPartNames(hiddenPartNames);

            AdoptBakedVisual();
        }

        void Start()
        {
            if (IsNetworkSession)
                return;

            if (SceneManager.GetActiveScene().name == HomeScene)
            {
                PlayerVisibilityController visibility = GetComponent<PlayerVisibilityController>();
                if (visibility != null)
                {
                    visibility.isInLobby = true;
                    visibility.ApplyVisibility();
                }
            }

            ApplyCharacter(ResolveEffectiveLocalCharacterId());
        }

        public override void OnNetworkSpawn()
        {
            netCharacterId.OnValueChanged += HandleCharacterChanged;

            if (IsOwner)
                netCharacterId.Value = ToNetId(ResolveEffectiveLocalCharacterId());

            ApplyCharacter(netCharacterId.Value.ToString());
        }

        public override void OnNetworkDespawn()
        {
            netCharacterId.OnValueChanged -= HandleCharacterChanged;
        }

        public void ShowNext()
        {
            SelectStep(1);
        }

        public void ShowPrevious()
        {
            SelectStep(-1);
        }

        /// <summary>
        /// Returns true if the local user is allowed to select this character based on backend ownedItemKeys
        /// (the free default character is always permitted).
        /// </summary>
        public bool IsCharacterAllowed(string characterId)
        {
            string defaultId = catalog != null ? catalog.DefaultId : CharacterSelection.DefaultId;
            if (!string.IsNullOrWhiteSpace(characterId) &&
                string.Equals(characterId.Trim(), defaultId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (TER.Auth.AuthManager.Instance != null && TER.Auth.AuthManager.Instance.IsLoggedIn)
            {
                return TER.Auth.AuthManager.Instance.IsCharacterOwned(characterId, defaultId);
            }

            return false;
        }

        /// <summary>
        /// Re-validates the local player's active character against the latest ownedItemKeys from /api/Users/me.
        /// Reverts unauthorized PlayerPrefs selections to the default character and restores valid ones once loaded.
        /// </summary>
        public void EnforceOwnedSelection()
        {
            if (!IsLocalPlayer || catalog == null)
                return;

            string effectiveId = ResolveEffectiveLocalCharacterId();

            if (IsNetworkSession && IsSpawned)
            {
                if (IsOwner)
                {
                    FixedString32Bytes targetNetId = ToNetId(effectiveId);
                    if (!netCharacterId.Value.Equals(targetNetId))
                        netCharacterId.Value = targetNetId;
                }
            }
            else
            {
                ApplyCharacter(effectiveId);
            }

            AppearanceChanged?.Invoke(CurrentDisplayName);
        }

        public void SelectStep(int direction)
        {
            if (!CanChangeAppearance)
                return;

            string currentEffectiveId = ResolveEffectiveLocalCharacterId();
            CharacterDefinition definition = catalog.StepFiltered(currentEffectiveId, direction, IsCharacterAllowed);
            if (definition == null || string.IsNullOrWhiteSpace(definition.characterId))
                return;

            if (string.Equals(definition.characterId, currentEffectiveId, StringComparison.OrdinalIgnoreCase))
                return;

            CharacterSelection.SelectedId = definition.characterId;

            if (IsNetworkSession && IsSpawned)
            {
                if (IsOwner)
                    netCharacterId.Value = ToNetId(definition.characterId);
            }
            else
            {
                ApplyCharacter(definition.characterId);
            }

            AppearanceChanged?.Invoke(CurrentDisplayName);
        }

        private void HandleOwnedCharactersUpdated()
        {
            EnforceOwnedSelection();
        }

        private string ResolveEffectiveLocalCharacterId()
        {
            string defaultId = catalog != null ? catalog.DefaultId : CharacterSelection.DefaultId;
            string selectedId = CharacterSelection.SelectedId;

            if (IsCharacterAllowed(selectedId))
                return selectedId;

            // Only overwrite persisted PlayerPrefs once /api/Users/me has finished loading so an
            // in-flight auto-login fetch does not discard a validly owned selection prematurely.
            if (TER.Auth.AuthManager.Instance != null &&
                TER.Auth.AuthManager.Instance.IsLoggedIn &&
                TER.Auth.AuthManager.Instance.HasLoadedUserProfile)
            {
                CharacterSelection.SelectedId = defaultId;
            }

            return defaultId;
        }

        void HandleCharacterChanged(FixedString32Bytes previousValue, FixedString32Bytes newValue)
        {
            ApplyCharacter(newValue.ToString());
            OnAnyCharacterAppearanceChanged?.Invoke();
        }

        void ApplyCharacter(string characterId)
        {
            CharacterDefinition definition = Resolve(characterId);
            string resolvedId = definition != null && !string.IsNullOrWhiteSpace(definition.characterId)
                ? definition.characterId
                : CharacterSelection.DefaultId;

            if (currentVisual != null && appliedId == resolvedId)
                return;

            if (definition == null || definition.visualPrefab == null)
            {
                Debug.LogWarning("No character visual is available for id '" + resolvedId + "'.", this);
                return;
            }

            if (currentVisual != null && HasPlayerCameraInside(currentVisual.transform))
                return;

            HeldItemController heldItems = GetComponent<HeldItemController>();
            heldItems?.ParkHoldPoints(transform);
            EnsureVisualRoot();

            if (currentVisual != null)
                DestroyImmediate(currentVisual);

            GameObject instance = Instantiate(definition.visualPrefab, visualRoot);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            float scaleMultiplier = definition.visualScale > 0f ? definition.visualScale : 1f;
            instance.transform.localScale = definition.visualPrefab.transform.localScale * scaleMultiplier;
            SetLayerRecursively(instance.transform, gameObject.layer);
            DisableVisualAnimators(instance);
            WarnIfVisualHasCameraObjects(instance, resolvedId);

            currentVisual = instance;
            appliedId = resolvedId;

            Animator rootAnimator = GetComponent<Animator>();
            if (rootAnimator != null)
            {
                if (definition.humanoidAvatar != null)
                    rootAnimator.avatar = definition.humanoidAvatar;

                rootAnimator.Rebind();
                rootAnimator.Update(0f);
            }

            heldItems?.AttachHoldPoints(rootAnimator);
            GetComponent<FirstPersonArmRig>()?.RebindRig(rootAnimator);
            BindVisibility(instance);
            GetComponent<PlayerCameraController>()?.InvalidateHeadCache();

            if (IsLocalPlayer)
                AppearanceChanged?.Invoke(definition.displayName);
        }

        CharacterDefinition Resolve(string characterId)
        {
            if (catalog == null)
                catalog = Resources.Load<CharacterCatalog>("Character/CharacterCatalog")
                    ?? Resources.Load<CharacterCatalog>("CharacterCatalog");

            return catalog != null ? catalog.GetOrDefault(characterId) : null;
        }

        void EnsureVisualRoot()
        {
            if (visualRoot != null)
                return;

            Transform existing = transform.Find("CharacterVisualRoot");
            if (existing != null)
            {
                visualRoot = existing;
                return;
            }

            var rootObject = new GameObject("CharacterVisualRoot");
            rootObject.layer = gameObject.layer;
            visualRoot = rootObject.transform;
            visualRoot.SetParent(transform, false);
        }

        void AdoptBakedVisual()
        {
            Transform baked = FindBakedVisualRoot();
            if (baked == null)
                return;

            currentVisual = baked.gameObject;
            appliedId = catalog != null ? catalog.DefaultId : CharacterSelection.DefaultId;
        }

        Transform FindBakedVisualRoot()
        {
            SkinnedMeshRenderer[] meshes = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Transform found = null;
            for (int i = 0; i < meshes.Length; i++)
            {
                Transform node = meshes[i].transform;
                while (node.parent != null && node.parent != transform && node.parent != visualRoot)
                    node = node.parent;

                if (node.parent != transform && node.parent != visualRoot)
                    continue;

                if (found == null)
                    found = node;
                else if (found != node)
                    break;
            }

            return found;
        }

        bool HasPlayerCameraInside(Transform visualTransform)
        {
            PlayerVisibilityController visibility = GetComponent<PlayerVisibilityController>();
            Camera mainCamera = visibility != null ? visibility.ViewCamera : null;
            if (mainCamera == null || !mainCamera.transform.IsChildOf(visualTransform))
                return false;

            Debug.LogError(
                $"[PlayerCharacterAppearance] Cannot swap visual: player Camera '{mainCamera.name}' is still a child of '{visualTransform.name}'. Move CameraMotionPivot directly under Player on the prefab.",
                this);
            return true;
        }

        static void WarnIfVisualHasCameraObjects(GameObject visual, string characterId)
        {
            Camera[] cameras = visual.GetComponentsInChildren<Camera>(true);
            for (int i = 0; i < cameras.Length; i++)
            {
                if (cameras[i] != null)
                {
                    Debug.LogWarning(
                        $"[PlayerCharacterAppearance] Visual '{characterId}' contains Camera on '{cameras[i].name}'. Remove it from the visual prefab.",
                        cameras[i]);
                }
            }

            AudioListener[] listeners = visual.GetComponentsInChildren<AudioListener>(true);
            for (int i = 0; i < listeners.Length; i++)
            {
                if (listeners[i] != null)
                {
                    Debug.LogWarning(
                        $"[PlayerCharacterAppearance] Visual '{characterId}' contains AudioListener on '{listeners[i].name}'. Remove it from the visual prefab.",
                        listeners[i]);
                }
            }

            Transform[] children = visual.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i] != null && children[i].name == "CameraMotionPivot")
                {
                    Debug.LogWarning(
                        $"[PlayerCharacterAppearance] Visual '{characterId}' contains '{children[i].name}'. Remove it from the visual prefab.",
                        children[i]);
                }
            }
        }

        void BindVisibility(GameObject visual)
        {
            PlayerVisibilityController visibility = GetComponent<PlayerVisibilityController>();
            if (visibility == null || visual == null)
                return;

            CharacterVisualAnchor anchor = visual.GetComponentInChildren<CharacterVisualAnchor>(true);
            if (anchor != null && anchor.FirstPersonHiddenParts.Count > 0)
            {
                visibility.SetBodyPartsToHide(anchor.FirstPersonHiddenParts);
                visibility.ApplyVisibility();
                return;
            }

            matchedRenderers.Clear();
            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer != null && hiddenPartNames.Contains(renderer.name))
                    matchedRenderers.Add(renderer);
            }

            if (matchedRenderers.Count == 0)
            {
                Debug.LogWarning("Add a CharacterVisualAnchor and list the head and body renderers to hide in first person.", visual);
                return;
            }

            visibility.SetBodyPartsToHide(matchedRenderers);
            visibility.ApplyVisibility();
        }

        static void DisableVisualAnimators(GameObject visual)
        {
            Animator[] animators = visual.GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                if (animators[i] != null)
                    animators[i].enabled = false;
            }
        }

        static void SetLayerRecursively(Transform node, int layer)
        {
            node.gameObject.layer = layer;
            for (int i = 0; i < node.childCount; i++)
                SetLayerRecursively(node.GetChild(i), layer);
        }

        static bool IsNetworkSession =>
            NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        static FixedString32Bytes ToNetId(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId))
                characterId = CharacterSelection.DefaultId;

            characterId = characterId.Trim();
            if (characterId.Length > 24)
                characterId = characterId.Substring(0, 24);

            return new FixedString32Bytes(characterId);
        }
    }
}
