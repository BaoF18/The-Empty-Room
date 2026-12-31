using System.Collections.Generic;
using UnityEngine;
using GripPoseType = TER.Items.GripPoseType;
using HoldHandMode = TER.Items.HoldHandMode;
using ItemDefinition = TER.Items.ItemDefinition;
using ItemForwardAxis = TER.Items.ItemForwardAxis;
using ItemHoldProfile = TER.Items.ItemHoldProfile;
using ItemHoldStyle = TER.Items.ItemHoldStyle;
using ItemPickup = TER.Items.ItemPickup;
using ResolvedHoldConfig = TER.Items.ResolvedHoldConfig;

namespace TER.TDKHOA.Items
{
    [DefaultExecutionOrder(100)]
    public class HeldItemController : MonoBehaviour
    {
        [SerializeField] private Transform holdPoint;
        [SerializeField] private string radarItemId = "R1";
        [SerializeField] private Vector3 localPosition = Vector3.zero;
        [SerializeField] private Vector3 localRotation;
        [SerializeField] private Vector3 handHoldPosition = new Vector3(0f, 0.08f, 0.05f);
        [Header("Holding Animation")]
        [SerializeField] private string holdAnimationLayer = "HoldItemLayer";
        [SerializeField, Min(0.01f)] private float holdAnimationBlendSpeed = 6f;
        [Header("Procedural Arm Rig")]
        [SerializeField] private bool useProceduralArmRig = true;
        [SerializeField] private bool autoCalculateHoldFromBounds = true;
        [SerializeField, Min(0f)] private float palmSurfaceClearance = 0.014f;
        [SerializeField] private float palmForwardOffset = 0.03f;
        [SerializeField] private string gripTypeParameter = "GripType";
        [SerializeField] private ItemHoldProfile defaultHoldProfile;

        private Animator holdAnimator;
        private int holdLayerIndex = -1;
        private int pickupLayerIndex = -1;
        private int gripTypeParameterHash;
        private bool hasGripTypeParameter;
        private static readonly int pickupStateHash = Animator.StringToHash("PickupLayer.PickupItem");
        private bool pickupPending;
        private float pickupStartDeadline;

        private readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, Vector3> templateWorldScales = new Dictionary<string, Vector3>();
        private readonly Dictionary<string, ItemDefinition> itemDefinitions = new Dictionary<string, ItemDefinition>();
        private Inventory inventory;
        private InventoryCatalog inventoryCatalog;
        private ItemDropController dropController;
        private TER.Player.Core.PlayerMovementController movementController;
        private TER.Player.Survival.PlayerSurvivalState survivalState;
        private GameObject heldObject;
        private Transform gripTarget;
        private Transform leftGripTarget;
        private Transform autoLeftGripTarget;
        private ItemDefinition currentItemDefinition;
        private Bounds heldLocalBounds;
        private bool hasHeldBounds;
        private Vector3 heldWorldScale = Vector3.one;
        private Quaternion canonicalRightHandLocalRot = Quaternion.identity;
        private ItemForwardAxis appliedAutoForwardAxis;
        private HoldHandMode appliedAutoHandMode;
        private ResolvedHoldConfig cachedHoldConfig;
        private bool hasCachedHoldConfig;
        private Transform cameraTransform;
        private string displayedItemId;
        private bool holdPoseSaved;
        private Vector3 savedHoldPosition;
        private Quaternion savedHoldRotation;
        private Vector3 savedHoldScale = Vector3.one;
        private Vector3 savedHoldHandScale = Vector3.one;

        private bool isRemoteControlled = false;
        private string remoteItemId = string.Empty;

        public string RadarItemId => string.IsNullOrWhiteSpace(radarItemId) ? "R1" : radarItemId;
        public string DisplayedItemId => displayedItemId ?? string.Empty;
        public void SetRemoteHeldItem(string itemId)
        {
            bool becameRemote = !isRemoteControlled;
            isRemoteControlled = true;
            remoteItemId = itemId ?? string.Empty;

            // Ensure a remote player never stays bound to the local Camera.main.
            if (becameRemote && cameraTransform != null && !cameraTransform.IsChildOf(transform))
                cameraTransform = null;
        }

        /// <summary>
        /// Drops the in-hand mesh immediately. Does not wait for the next Update.
        /// </summary>
        public void ClearHeldImmediate()
        {
            pickupPending = false;
            remoteItemId = string.Empty;
            Show(string.Empty);
            if (holdAnimator != null && holdLayerIndex >= 0)
                holdAnimator.SetLayerWeight(holdLayerIndex, 0f);
            if (holdAnimator != null && hasGripTypeParameter)
                holdAnimator.SetInteger(gripTypeParameterHash, (int)GripPoseType.Default);
        }

        public Transform HoldPoint => holdPoint;
        public Transform LeftGripTarget => leftGripTarget != null ? leftGripTarget : autoLeftGripTarget;
        public Transform LookTransform => cameraTransform;
        public bool UseProceduralArmRig => useProceduralArmRig;
        public bool IsRemoteControlled => isRemoteControlled;

        public GameObject GetCanonicalSourcePrefab(string itemId)
        {
            if (dropController != null && !string.IsNullOrWhiteSpace(itemId))
                return dropController.GetPickupPrefabById(itemId);
            return null;
        }

        /// <summary>
        /// Returns the resolved hold configuration for the currently held item.
        /// Re-evaluates live in the Unity Editor for instant Play Mode tuning,
        /// and returns the per-item cached config in player builds.
        /// </summary>
        public ResolvedHoldConfig GetResolvedHoldConfig()
        {
#if UNITY_EDITOR
            cachedHoldConfig = ComputeResolvedHoldConfig();
            hasCachedHoldConfig = true;
            return cachedHoldConfig;
#else
            if (!hasCachedHoldConfig)
            {
                cachedHoldConfig = ComputeResolvedHoldConfig();
                hasCachedHoldConfig = true;
            }
            return cachedHoldConfig;
#endif
        }

        private ResolvedHoldConfig ComputeResolvedHoldConfig()
        {
            Vector3 physicalSize = GetOrientedPhysicalSize();

            if (currentItemDefinition != null && currentItemDefinition.HoldProfile != null)
                return ResolvedHoldConfig.FromProfile(currentItemDefinition.HoldProfile, physicalSize);

            if (autoCalculateHoldFromBounds)
            {
                ItemHoldStyle style = currentItemDefinition != null ? currentItemDefinition.HoldStyle : ItemHoldStyle.Auto;
                float weight = currentItemDefinition != null ? currentItemDefinition.HoldWeight : 0.3f;
                return ResolvedHoldConfig.AutoCalculate(style, weight, physicalSize);
            }

            if (defaultHoldProfile != null)
                return ResolvedHoldConfig.FromProfile(defaultHoldProfile, physicalSize);

            return ResolvedHoldConfig.AutoCalculate(ItemHoldStyle.Auto, 0.3f, physicalSize);
        }
        public bool IsSuppressedByDowned =>
            (movementController != null && movementController.IsDowned)
            || (survivalState != null && !survivalState.IsAlive);
        public bool IsHolding => heldObject != null;
        public GameObject HeldObject => heldObject;
        public string HeldItemId => !IsSuppressedByDowned && isActiveAndEnabled && heldObject != null &&
            heldObject.activeInHierarchy && !IsPickingUp && !IsDropping &&
            inventory != null && inventory.SelectedItem != null &&
            inventory.SelectedItem.Id == displayedItemId ? displayedItemId : string.Empty;
        public bool IsDropping => dropController != null && dropController.IsDropping;
        public bool IsPickingUp
        {
            get
            {
                if (holdAnimator == null || holdAnimator.runtimeAnimatorController == null || pickupLayerIndex < 0)
                    return false;

                return pickupPending
                    || holdAnimator.GetCurrentAnimatorStateInfo(pickupLayerIndex).fullPathHash == pickupStateHash
                    || (holdAnimator.IsInTransition(pickupLayerIndex)
                        && holdAnimator.GetNextAnimatorStateInfo(pickupLayerIndex).fullPathHash == pickupStateHash);
            }
        }

        public void PlayPickupAnimation()
        {
            if (IsDropping || IsSuppressedByDowned) return;
            if (!isActiveAndEnabled || holdAnimator == null || !holdAnimator.isActiveAndEnabled || pickupLayerIndex < 0) return;

            pickupPending = true;
            pickupStartDeadline = Time.unscaledTime + 1f;
            holdAnimator.CrossFadeInFixedTime(pickupStateHash, 0.1f, pickupLayerIndex, 0f);
            if (holdLayerIndex >= 0) holdAnimator.SetLayerWeight(holdLayerIndex, 0f);
            if (heldObject != null) heldObject.SetActive(false);
        }

        public bool UsesHoldAnimation => isActiveAndEnabled && holdAnimator != null && holdLayerIndex >= 0;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            inventoryCatalog = GetComponent<InventoryCatalog>();
            dropController = GetComponent<ItemDropController>();
            movementController = GetComponent<TER.Player.Core.PlayerMovementController>();
            survivalState = GetComponent<TER.Player.Survival.PlayerSurvivalState>();
            RefreshAnimatorBindings(GetComponentInChildren<Animator>());
            EnsureHoldPoint();
            EnsureLookTransform();
            BuildTemplateCatalog();

            if (GetComponent<FirstPersonArmRig>() == null)
                gameObject.AddComponent<FirstPersonArmRig>();

            if (GetComponent<TER.Radar.RadarScreenState>() == null)
                gameObject.AddComponent<TER.Radar.RadarScreenState>();
        }

        private void RefreshAnimatorBindings(Animator animator)
        {
            holdAnimator = animator;
            holdLayerIndex = -1;
            pickupLayerIndex = -1;
            hasGripTypeParameter = false;
            gripTypeParameterHash = string.IsNullOrWhiteSpace(gripTypeParameter)
                ? 0
                : Animator.StringToHash(gripTypeParameter);

            if (holdAnimator == null || holdAnimator.runtimeAnimatorController == null)
            {
                canonicalRightHandLocalRot = Quaternion.identity;
                return;
            }

            canonicalRightHandLocalRot = ProceduralFingerWrapper.ComputeCanonicalHandLocalRotation(holdAnimator, isRight: true);

            holdLayerIndex = holdAnimator.GetLayerIndex(holdAnimationLayer);
            pickupLayerIndex = holdAnimator.GetLayerIndex("PickupLayer");
            if (pickupLayerIndex < 0 || !holdAnimator.HasState(pickupLayerIndex, pickupStateHash))
                Debug.LogWarning("Pickup requires a PickupLayer containing a PickupItem state on the player Animator.", this);
            else
                holdAnimator.SetLayerWeight(pickupLayerIndex, 1f);

            if (gripTypeParameterHash != 0)
            {
                AnimatorControllerParameter[] parameters = holdAnimator.parameters;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (parameters[i].nameHash == gripTypeParameterHash &&
                        parameters[i].type == AnimatorControllerParameterType.Int)
                    {
                        hasGripTypeParameter = true;
                        break;
                    }
                }
            }
        }

        private void Update()
        {
            if (IsSuppressedByDowned)
            {
                pickupPending = false;
                if (!string.IsNullOrEmpty(displayedItemId) || heldObject != null)
                    Show(string.Empty);
                if (holdAnimator != null && holdLayerIndex >= 0)
                    holdAnimator.SetLayerWeight(holdLayerIndex, 0f);
                if (hasGripTypeParameter && holdAnimator != null && holdAnimator.isActiveAndEnabled)
                    holdAnimator.SetInteger(gripTypeParameterHash, (int)GripPoseType.Default);
                return;
            }

            if (pickupPending)
            {
                bool enteredPickup = holdAnimator != null && holdAnimator.runtimeAnimatorController != null && pickupLayerIndex >= 0
                    && (holdAnimator.GetCurrentAnimatorStateInfo(pickupLayerIndex).fullPathHash == pickupStateHash
                        || (holdAnimator.IsInTransition(pickupLayerIndex)
                            && holdAnimator.GetNextAnimatorStateInfo(pickupLayerIndex).fullPathHash == pickupStateHash));
                // Wait for Animator evaluation, not just the frame the request was made.
                if (enteredPickup || Time.unscaledTime >= pickupStartDeadline)
                    pickupPending = false;
            }

            bool pickingUp = IsPickingUp;
            string selectedId = isRemoteControlled
                ? remoteItemId
                : (inventory != null && inventory.SelectedItem != null ? inventory.SelectedItem.Id : string.Empty);

            if (!pickingUp && !IsDropping && selectedId != displayedItemId)
                Show(selectedId);

            if (heldObject != null)
                heldObject.SetActive(!pickingUp && !(IsDropping && dropController.HasReleased));

            if (UsesHoldAnimation)
            {
                float weight = Mathf.MoveTowards(holdAnimator.GetLayerWeight(holdLayerIndex),
                    IsHolding ? 1f : 0f, holdAnimationBlendSpeed * Time.deltaTime);
                holdAnimator.SetLayerWeight(holdLayerIndex, pickingUp || IsDropping ? 0f : weight);
            }

            if (IsHolding)
            {
                ResolvedHoldConfig config = GetResolvedHoldConfig();

#if UNITY_EDITOR
                ItemForwardAxis forwardAxis = currentItemDefinition != null
                    ? currentItemDefinition.ForwardAxis
                    : ItemForwardAxis.PlusZ;

                // Live re-alignment if ForwardAxis or HandMode is edited during Play Mode.
                if (autoCalculateHoldFromBounds && hasHeldBounds &&
                    (forwardAxis != appliedAutoForwardAxis || config.HandMode != appliedAutoHandMode))
                {
                    if (gripTarget == null)
                        ApplyAutoAlignment(heldObject.transform, config.HandMode, forwardAxis);
                    UpdateAutoLeftGrip(heldObject.transform, config.HandMode, forwardAxis);
                }
#endif

                if (hasGripTypeParameter && holdAnimator != null && holdAnimator.isActiveAndEnabled)
                {
                    int targetGrip = !pickingUp && !IsDropping
                        ? (int)config.GripType
                        : (int)GripPoseType.Default;
                    holdAnimator.SetInteger(gripTypeParameterHash, targetGrip);
                }
            }
            else if (hasGripTypeParameter && holdAnimator != null && holdAnimator.isActiveAndEnabled)
            {
                holdAnimator.SetInteger(gripTypeParameterHash, (int)GripPoseType.Default);
            }
        }

        private void OnDisable()
        {
            pickupPending = false;
            if (holdAnimator != null && holdLayerIndex >= 0)
                holdAnimator.SetLayerWeight(holdLayerIndex, 0f);
        }

        private void LateUpdate()
        {
            if (cameraTransform == null)
                EnsureLookTransform();
        }

        public bool RegisterTemplate(ItemPickup pickup)
        {
            if (pickup == null || pickup.Item == null || string.IsNullOrWhiteSpace(pickup.Item.Id))
                return false;

            string id = pickup.Item.Id;
            if (!itemDefinitions.ContainsKey(id) || itemDefinitions[id] == null)
                itemDefinitions[id] = pickup.Item;

            if (templates.ContainsKey(id) && templates[id] != null)
                return false;

            Vector3 worldScale = pickup.transform.lossyScale;
            GameObject template = Instantiate(pickup.gameObject, transform);
            template.name = $"HeldTemplate_{id}";
            PrepareVisual(template);
            template.SetActive(false);
            templates[id] = template;
            templateWorldScales[id] = worldScale;
            return true;
        }

        // >>> THÊM HÀM NÀY ĐỂ TẠO MẪU CẦM TAY TỪ PREFAB BẤT KỲ <<<
        public bool RegisterTemplateFromPrefab(string id, GameObject prefabObj)
        {
            if (string.IsNullOrWhiteSpace(id) || prefabObj == null)
                return false;

            if (!itemDefinitions.ContainsKey(id) || itemDefinitions[id] == null)
            {
                ItemPickup pickupComponent = prefabObj.GetComponentInChildren<ItemPickup>(true);
                if (pickupComponent != null && pickupComponent.Item != null)
                    itemDefinitions[id] = pickupComponent.Item;
            }

            if (templates.ContainsKey(id) && templates[id] != null)
                return false;

            Vector3 worldScale = prefabObj.transform.lossyScale;
            GameObject template = Instantiate(prefabObj, transform);
            template.name = $"HeldTemplate_{id}";
            PrepareVisual(template);
            template.SetActive(false);
            templates[id] = template;
            templateWorldScales[id] = worldScale;
            return true;
        }

        private void BuildTemplateCatalog()
        {
            // Prefer canonical prefabs configured on ItemDropController for core held tools
            // so legacy/placeholder pickups in other scenes cannot override their mesh or grip.
            RegisterCanonicalDropTemplate(RadarItemId);
            RegisterCanonicalDropTemplate("flashlight");

            ItemPickup[] pickups = FindObjectsByType<ItemPickup>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            for (int i = 0; i < pickups.Length; i++)
            {
                if (pickups[i] != null && pickups[i].transform.IsChildOf(transform))
                    continue;

                RegisterTemplate(pickups[i]);
            }
        }

        private void RegisterCanonicalDropTemplate(string itemId)
        {
            if (dropController == null || string.IsNullOrWhiteSpace(itemId))
                return;

            if (templates.ContainsKey(itemId) && templates[itemId] != null)
                return;

            GameObject canonicalPrefab = dropController.GetPickupPrefabById(itemId);
            if (canonicalPrefab != null)
                RegisterTemplateFromPrefab(itemId, canonicalPrefab);
        }

        private void EnsureHoldPoint()
        {
            if (holdPoint != null)
                return;

            Animator animator = GetComponentInChildren<Animator>();
            Transform rightHand = animator != null
                ? animator.GetBoneTransform(HumanBodyBones.RightHand)
                : null;

            if (rightHand == null)
                rightHand = FindChild(transform, "mixamorig:RightHand");

            if (rightHand == null)
            {
                Debug.LogError("Right hand bone was not found on the TDKHOA Player.", this);
                enabled = false;
                return;
            }

            GameObject point = new GameObject("RightHandHoldPoint");
            holdPoint = point.transform;
            holdPoint.SetParent(rightHand, false);
            holdPoint.localPosition = handHoldPosition;
        }


        private void EnsureLookTransform()
        {
            Camera playerCamera = GetComponentInChildren<Camera>(true);
            if (playerCamera == null && !isRemoteControlled)
                playerCamera = Camera.main;

            cameraTransform = playerCamera != null ? playerCamera.transform : null;
        }

        private void Show(string itemId)
        {
            if (heldObject != null)
                Destroy(heldObject);

            heldObject = null;
            gripTarget = null;
            leftGripTarget = null;
            autoLeftGripTarget = null;
            currentItemDefinition = null;
            hasHeldBounds = false;
            hasCachedHoldConfig = false;
            heldWorldScale = Vector3.one;
            displayedItemId = itemId;

            if (string.IsNullOrEmpty(itemId) || holdPoint == null)
                return;

            if (!templates.ContainsKey(itemId) || templates[itemId] == null)
            {
                BuildTemplateCatalog();

                if ((!templates.ContainsKey(itemId) || templates[itemId] == null) && dropController != null)
                {
                    GameObject fallbackPrefab = dropController.GetPickupPrefabById(itemId);
                    if (fallbackPrefab != null)
                        RegisterTemplateFromPrefab(itemId, fallbackPrefab);
                }
            }

            if (!templates.TryGetValue(itemId, out GameObject template) || template == null)
            {
                Debug.LogWarning($"No scene pickup visual found for item ID '{itemId}'.", this);
                return;
            }

            currentItemDefinition = ResolveItemDefinition(itemId);

            heldObject = Instantiate(template, holdPoint);
            heldObject.name = $"Held_{itemId}";
            heldObject.transform.localPosition = Vector3.zero;
            heldObject.transform.localRotation = Quaternion.identity;
            if (templateWorldScales.TryGetValue(itemId, out Vector3 worldScale))
            {
                heldWorldScale = worldScale;
                ApplyWorldScale(heldObject.transform, worldScale);
            }
            else
            {
                heldWorldScale = heldObject.transform.lossyScale;
            }

            hasHeldBounds = TryMeasureLocalBounds(heldObject.transform, out heldLocalBounds);
            gripTarget = FindChild(heldObject.transform, "RightHandGrip");
            leftGripTarget = FindChild(heldObject.transform, "LeftHandGrip");

            cachedHoldConfig = ComputeResolvedHoldConfig();
            hasCachedHoldConfig = true;
            ResolvedHoldConfig config = cachedHoldConfig;
            ItemForwardAxis forwardAxis = currentItemDefinition != null
                ? currentItemDefinition.ForwardAxis
                : ItemForwardAxis.PlusZ;

            if (gripTarget != null)
            {
                AlignGrip(heldObject.transform, gripTarget);
                appliedAutoForwardAxis = forwardAxis;
                appliedAutoHandMode = config.HandMode;
            }
            else if (autoCalculateHoldFromBounds && hasHeldBounds)
            {
                ApplyAutoAlignment(heldObject.transform, config.HandMode, forwardAxis);
            }
            else
            {
                AlignGrip(heldObject.transform, null);
                appliedAutoForwardAxis = forwardAxis;
                appliedAutoHandMode = config.HandMode;
            }

            UpdateAutoLeftGrip(heldObject.transform, config.HandMode, forwardAxis);
            heldObject.SetActive(true);
        }

        private ItemDefinition ResolveItemDefinition(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId))
                return null;

            if (!isRemoteControlled && inventory != null &&
                inventory.SelectedItem != null && inventory.SelectedItem.Id == itemId)
            {
                itemDefinitions[itemId] = inventory.SelectedItem;
                return inventory.SelectedItem;
            }

            if (itemDefinitions.TryGetValue(itemId, out ItemDefinition cached) && cached != null)
                return cached;

            if (inventoryCatalog != null && inventoryCatalog.TryFind(itemId, out ItemDefinition catalogDef))
            {
                itemDefinitions[itemId] = catalogDef;
                return catalogDef;
            }

            return null;
        }

        private Vector3 GetOrientedPhysicalSize()
        {
            if (!hasHeldBounds)
                return new Vector3(0.12f, 0.12f, 0.18f);

            Vector3 absScale = new Vector3(
                Mathf.Abs(heldWorldScale.x),
                Mathf.Abs(heldWorldScale.y),
                Mathf.Abs(heldWorldScale.z));
            Vector3 rawSize = Vector3.Scale(heldLocalBounds.size, absScale);

            ItemForwardAxis axis = currentItemDefinition != null
                ? currentItemDefinition.ForwardAxis
                : ItemForwardAxis.PlusZ;

            // Remap axes so returned (x, y, z) matches (width, height, depth) after ForwardAxis rotation.
            switch (axis)
            {
                case ItemForwardAxis.PlusX:
                case ItemForwardAxis.MinusX:
                    return new Vector3(rawSize.z, rawSize.y, rawSize.x);
                case ItemForwardAxis.PlusY:
                case ItemForwardAxis.MinusY:
                    return new Vector3(rawSize.x, rawSize.z, rawSize.y);
                default:
                    return rawSize;
            }
        }

        private void ApplyAutoAlignment(Transform held, HoldHandMode handMode, ItemForwardAxis forwardAxis)
        {
            appliedAutoForwardAxis = forwardAxis;
            appliedAutoHandMode = handMode;

            // Convert from HoldPoint's local space (which inherits raw hand bone axes) into canonical hand space
            // (+Z along fingers, +Y thumb up, -X palm inward) before applying the item's ForwardAxis correction.
            Quaternion holdToCanonical = Quaternion.Inverse(held.parent != null ? held.parent.localRotation : Quaternion.identity)
                * canonicalRightHandLocalRot;
            Quaternion axisRotation = ResolvedHoldConfig.GetForwardAxisRotation(forwardAxis);
            Quaternion targetLocalRot = holdToCanonical * axisRotation;
            held.localRotation = targetLocalRot;

            // Place the item's outer right (+X) surface against the right palm instead of burying its center inside the hand.
            Vector3 localGrip = heldLocalBounds.center;
            Vector3 extents = heldLocalBounds.extents;
            Vector3 absScale = new Vector3(
                Mathf.Max(0.0001f, Mathf.Abs(held.localScale.x)),
                Mathf.Max(0.0001f, Mathf.Abs(held.localScale.y)),
                Mathf.Max(0.0001f, Mathf.Abs(held.localScale.z)));

            Quaternion invAxis = Quaternion.Inverse(axisRotation);
            Vector3 orientedRightInLocal = invAxis * Vector3.right;
            Vector3 orientedDownInLocal = invAxis * Vector3.down;

            float rightExtentLocal = Mathf.Abs(Vector3.Dot(orientedRightInLocal, extents));
            float rightScale = Mathf.Abs(Vector3.Dot(orientedRightInLocal, absScale));
            float parentRightScale = held.parent != null ? Mathf.Max(0.0001f, held.parent.lossyScale.x) : 1f;
            float clearanceInItemLocal = DivideScale(palmSurfaceClearance, rightScale * parentRightScale);

            // Shift grip anchor to the outer right surface (+palm clearance) so the mesh rests in front of the palm.
            localGrip += orientedRightInLocal * (rightExtentLocal + clearanceInItemLocal);

            if (handMode != HoldHandMode.TwoHanded)
            {
                float verticalExtent = Mathf.Abs(Vector3.Dot(orientedDownInLocal, extents));
                localGrip += orientedDownInLocal * (verticalExtent * 0.2f);
            }

            Vector3 scaledGrip = Vector3.Scale(held.localScale, localGrip);
            Vector3 forwardNudge = holdToCanonical * new Vector3(0f, 0f, DivideScale(palmForwardOffset, parentRightScale));
            held.localPosition = -(targetLocalRot * scaledGrip) + forwardNudge;
        }

        private void UpdateAutoLeftGrip(Transform held, HoldHandMode handMode, ItemForwardAxis forwardAxis)
        {
            appliedAutoForwardAxis = forwardAxis;
            appliedAutoHandMode = handMode;

            if (leftGripTarget != null || !hasHeldBounds || handMode != HoldHandMode.TwoHanded)
            {
                if (autoLeftGripTarget != null)
                    autoLeftGripTarget.gameObject.SetActive(false);
                return;
            }

            if (autoLeftGripTarget == null)
            {
                GameObject gripObj = new GameObject("AutoLeftHandGrip");
                autoLeftGripTarget = gripObj.transform;
                autoLeftGripTarget.SetParent(held, false);
            }

            Quaternion axisRotation = ResolvedHoldConfig.GetForwardAxisRotation(forwardAxis);
            Quaternion invAxis = Quaternion.Inverse(axisRotation);
            Vector3 orientedLeftInLocal = invAxis * Vector3.left;

            Vector3 absScale = new Vector3(
                Mathf.Max(0.0001f, Mathf.Abs(held.localScale.x)),
                Mathf.Max(0.0001f, Mathf.Abs(held.localScale.y)),
                Mathf.Max(0.0001f, Mathf.Abs(held.localScale.z)));
            float leftExtentLocal = Mathf.Abs(Vector3.Dot(orientedLeftInLocal, heldLocalBounds.extents));
            float leftScale = Mathf.Abs(Vector3.Dot(orientedLeftInLocal, absScale));
            float parentScale = held.parent != null ? Mathf.Max(0.0001f, held.parent.lossyScale.x) : 1f;
            float clearanceInItemLocal = DivideScale(palmSurfaceClearance, leftScale * parentScale);

            // Place the left hand grip on the outer left surface (+palm clearance).
            autoLeftGripTarget.localPosition = heldLocalBounds.center
                + orientedLeftInLocal * (leftExtentLocal + clearanceInItemLocal);
            autoLeftGripTarget.localRotation = invAxis;
            autoLeftGripTarget.gameObject.SetActive(true);
        }

        private static bool TryMeasureLocalBounds(Transform root, out Bounds localBounds)
        {
            localBounds = default;
            bool initialized = false;

            MeshFilter[] meshFilters = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < meshFilters.Length; i++)
            {
                MeshFilter mf = meshFilters[i];
                if (mf == null || mf.sharedMesh == null)
                    continue;

                Renderer rend = mf.GetComponent<Renderer>();
                if (rend != null && !rend.enabled)
                    continue;

                EncapsulateMeshBounds(root, mf.transform, mf.sharedMesh.bounds, ref localBounds, ref initialized);
            }

            SkinnedMeshRenderer[] skinned = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinned.Length; i++)
            {
                SkinnedMeshRenderer smr = skinned[i];
                if (smr == null || !smr.enabled)
                    continue;

                EncapsulateMeshBounds(root, smr.transform, smr.localBounds, ref localBounds, ref initialized);
            }

            return initialized;
        }

        private static void EncapsulateMeshBounds(
            Transform root,
            Transform meshTransform,
            Bounds meshBounds,
            ref Bounds rootBounds,
            ref bool initialized)
        {
            Vector3 center = meshBounds.center;
            Vector3 ext = meshBounds.extents;

            for (int x = -1; x <= 1; x += 2)
            {
                for (int y = -1; y <= 1; y += 2)
                {
                    for (int z = -1; z <= 1; z += 2)
                    {
                        Vector3 localCorner = center + new Vector3(ext.x * x, ext.y * y, ext.z * z);
                        Vector3 worldCorner = meshTransform.TransformPoint(localCorner);
                        Vector3 inRoot = root.InverseTransformPoint(worldCorner);

                        if (!initialized)
                        {
                            rootBounds = new Bounds(inRoot, Vector3.zero);
                            initialized = true;
                        }
                        else
                        {
                            rootBounds.Encapsulate(inRoot);
                        }
                    }
                }
            }
        }

        private static void ApplyWorldScale(Transform held, Vector3 worldScale)
        {
            Vector3 parentScale = held.parent != null ? held.parent.lossyScale : Vector3.one;
            held.localScale = new Vector3(
                DivideScale(worldScale.x, parentScale.x),
                DivideScale(worldScale.y, parentScale.y),
                DivideScale(worldScale.z, parentScale.z));
        }

        private static float DivideScale(float value, float parent)
        {
            if (Mathf.Approximately(parent, 0f))
                return value;
            return value / parent;
        }

        private void AlignGrip(Transform held, Transform grip)
        {
            if (grip == null || grip == held)
            {
                held.localPosition = localPosition;
                held.localRotation = Quaternion.Euler(localRotation);
                return;
            }

            Vector3 gripInRoot = held.InverseTransformPoint(grip.position);
            Quaternion gripRotInRoot = Quaternion.Inverse(held.rotation) * grip.rotation;
            held.localRotation = Quaternion.Inverse(gripRotInRoot);

            Transform parent = held.parent;
            Vector3 worldOffset = held.rotation * Vector3.Scale(held.lossyScale, gripInRoot);
            Vector3 parentScale = parent != null ? parent.lossyScale : Vector3.one;
            Quaternion parentRotation = parent != null ? parent.rotation : Quaternion.identity;
            Vector3 offsetInParent = Quaternion.Inverse(parentRotation) * worldOffset;
            held.localPosition = new Vector3(
                -DivideScale(offsetInParent.x, parentScale.x),
                -DivideScale(offsetInParent.y, parentScale.y),
                -DivideScale(offsetInParent.z, parentScale.z));
        }

        private static void PrepareVisual(GameObject visual)
        {
            Collider[] colliders = visual.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
                colliders[i].enabled = false;

            Rigidbody[] rigidbodies = visual.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < rigidbodies.Length; i++)
                rigidbodies[i].isKinematic = true;

            ItemPickup[] pickups = visual.GetComponentsInChildren<ItemPickup>(true);
            for (int i = 0; i < pickups.Length; i++)
                pickups[i].enabled = false;

            // Strip radar beacons from held item visuals so equipped items do not ping on the player's hand.
            // Remove MissionRadarMarker immediately before RadarPing so RequireComponent(typeof(RadarPing)) is satisfied.
            TER.Radar.MissionRadarMarker[] missionMarkers =
                visual.GetComponentsInChildren<TER.Radar.MissionRadarMarker>(true);
            for (int i = 0; i < missionMarkers.Length; i++)
            {
                missionMarkers[i].enabled = false;
                DestroyImmediate(missionMarkers[i]);
            }

            TER.Radar.RadarPing[] radarPings =
                visual.GetComponentsInChildren<TER.Radar.RadarPing>(true);
            for (int i = 0; i < radarPings.Length; i++)
            {
                radarPings[i].enabled = false;
                DestroyImmediate(radarPings[i]);
            }
        }

        /// <summary>
        /// Moves the hand sockets off the current skeleton so a mesh swap does not destroy them.
        /// The first call remembers the local pose authored on the original hand bone.
        /// </summary>
        public void ParkHoldPoints(Transform parkingParent)
        {
            ParkPoint(holdPoint, parkingParent, ref holdPoseSaved, ref savedHoldPosition, ref savedHoldRotation, ref savedHoldScale, ref savedHoldHandScale);
        }

        /// <summary>
        /// Parents the hand socket onto the new skeleton and refreshes Animator bindings.
        /// </summary>
        public void AttachHoldPoints(Animator animator)
        {
            if (animator == null)
                return;

            RefreshAnimatorBindings(animator);

            Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand == null)
            {
                Debug.LogError("Character swap could not find the right hand bone.", this);
                return;
            }

            PlacePoint(holdPoint, hand, holdPoseSaved, savedHoldPosition, savedHoldRotation, savedHoldScale, savedHoldHandScale);
        }

        private static void ParkPoint(
            Transform point,
            Transform parkingParent,
            ref bool saved,
            ref Vector3 position,
            ref Quaternion rotation,
            ref Vector3 localScale,
            ref Vector3 handScale)
        {
            if (point == null || parkingParent == null)
                return;

            if (!saved)
            {
                position = point.localPosition;
                rotation = point.localRotation;
                localScale = point.localScale;
                handScale = point.parent != null ? point.parent.lossyScale : Vector3.one;
                saved = true;
            }

            if (point.parent != parkingParent)
                point.SetParent(parkingParent, false);
        }

        private static void PlacePoint(
            Transform point,
            Transform hand,
            bool saved,
            Vector3 position,
            Quaternion rotation,
            Vector3 localScale,
            Vector3 originalHandScale)
        {
            if (point == null || hand == null)
                return;

            point.SetParent(hand, false);
            if (saved)
            {
                Vector3 currentHandScale = hand.lossyScale;
                point.localPosition = new Vector3(
                    CompensateOffsetAxis(position.x, originalHandScale.x, currentHandScale.x),
                    CompensateOffsetAxis(position.y, originalHandScale.y, currentHandScale.y),
                    CompensateOffsetAxis(position.z, originalHandScale.z, currentHandScale.z));
                point.localRotation = rotation;
                point.localScale = localScale;
            }
        }

        private static float CompensateOffsetAxis(float localOffset, float originalHandScale, float currentHandScale)
        {
            if (Mathf.Approximately(originalHandScale, 0f) || Mathf.Approximately(currentHandScale, 0f))
                return localOffset;
            return localOffset * (originalHandScale / currentHandScale);
        }

        private static Transform FindChild(Transform root, string childName)
        {
            Transform[] children = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
                if (children[i].name == childName)
                    return children[i];
            return null;
        }
    }
}
