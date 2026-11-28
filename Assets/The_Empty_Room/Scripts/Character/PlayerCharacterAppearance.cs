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

        public event Action<string> AppearanceChanged;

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
                CharacterDefinition definition = Resolve(CharacterSelection.SelectedId);
                if (definition != null && !string.IsNullOrWhiteSpace(definition.displayName))
                    return definition.displayName;

                return CharacterSelection.SelectedId;
            }
        }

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
                if (sceneName != HomeScene && sceneName != LobbyScene)
                    return false;

                PlayerSurvivalState survival = GetComponent<PlayerSurvivalState>();
                return survival == null || !survival.IsSpawned || survival.IsAlive;
            }
        }

        void OnEnable()
        {
            if (!Active.Contains(this))
                Active.Add(this);
        }

        void OnDisable()
        {
            Active.Remove(this);
        }

        void Awake()
        {
            if (catalog == null)
                catalog = Resources.Load<CharacterCatalog>("CharacterCatalog");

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

            ApplyCharacter(CharacterSelection.SelectedId);
        }

        public override void OnNetworkSpawn()
        {
            netCharacterId.OnValueChanged += HandleCharacterChanged;

            if (IsOwner)
                netCharacterId.Value = ToNetId(CharacterSelection.SelectedId);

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

        public void SelectStep(int direction)
        {
            if (!CanChangeAppearance)
                return;

            CharacterDefinition definition = catalog.Step(CharacterSelection.SelectedId, direction);
            if (definition == null || string.IsNullOrWhiteSpace(definition.characterId))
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

        void HandleCharacterChanged(FixedString32Bytes previousValue, FixedString32Bytes newValue)
        {
            ApplyCharacter(newValue.ToString());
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

            HeldItemController heldItems = GetComponent<HeldItemController>();
            heldItems?.ParkHoldPoints(transform);
            DetachCameraFromVisual();
            EnsureVisualRoot();

            if (currentVisual != null)
                DestroyImmediate(currentVisual);

            GameObject instance = Instantiate(definition.visualPrefab, visualRoot);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            SetLayerRecursively(instance.transform, gameObject.layer);
            DisableVisualAnimators(instance);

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
                catalog = Resources.Load<CharacterCatalog>("CharacterCatalog");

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

        void DetachCameraFromVisual()
        {
            if (currentVisual == null)
                return;

            Transform pivot = FindNamedChild(currentVisual.transform, "CameraMotionPivot");
            if (pivot == null || !pivot.IsChildOf(currentVisual.transform))
                return;

            pivot.SetParent(transform, true);
            GetComponent<PlayerCameraController>()?.RecacheMotionPivot();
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

        static Transform FindNamedChild(Transform root, string childName)
        {
            Transform[] children = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].name == childName)
                    return children[i];
            }

            return null;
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
