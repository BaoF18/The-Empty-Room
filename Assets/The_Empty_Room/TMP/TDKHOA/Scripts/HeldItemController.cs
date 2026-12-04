using System.Collections.Generic;
using UnityEngine;
using ItemPickup = TER.Items.ItemPickup;

namespace TER.TDKHOA.Items
{
    [DefaultExecutionOrder(100)]
    public class HeldItemController : MonoBehaviour
    {
        [SerializeField] private Transform holdPoint;
        [Header("Item-Specific Hold Points")]
        [Tooltip("Optional alternate hold point used only by the Radar item.")]
        [SerializeField] private Transform radarHoldPoint;
        [SerializeField] private string radarItemId = "R1";
        [SerializeField] private Vector3 localPosition = Vector3.zero;
        [SerializeField] private Vector3 localRotation;
        [SerializeField] private Vector3 handHoldPosition = new Vector3(0f, 0.08f, 0.05f);
        [Header("Arm Target")]
        [SerializeField] private float armAimDistance = 1f;
        [SerializeField] private Vector2 armAimScreenOffset = Vector2.zero;
        [SerializeField] private Vector3 armTargetRotation = Vector3.zero;
        [Header("Holding Animation")]
        [SerializeField] private string holdAnimationLayer = "HoldItemLayer";
        [SerializeField, Min(0.01f)] private float holdAnimationBlendSpeed = 6f;

        private Animator holdAnimator;
        private int holdLayerIndex = -1;
        private int pickupLayerIndex = -1;
        private static readonly int pickupStateHash = Animator.StringToHash("PickupLayer.PickupItem");
        private bool pickupPending;
        private float pickupStartDeadline;

        private readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, Vector3> templateWorldScales = new Dictionary<string, Vector3>();
        private Inventory inventory;
        private ItemDropController dropController;
        private GameObject heldObject;
        private Transform gripTarget;
        private Transform armTarget;
        private Transform armAnchor;
        private Transform cameraTransform;
        private string displayedItemId;
        private bool holdPoseSaved;
        private Vector3 savedHoldPosition;
        private Quaternion savedHoldRotation;
        private Vector3 savedHoldScale = Vector3.one;
        private Vector3 savedHoldHandScale = Vector3.one;
        private bool radarPoseSaved;
        private Vector3 savedRadarPosition;
        private Quaternion savedRadarRotation;
        private Vector3 savedRadarScale = Vector3.one;
        private Vector3 savedRadarHandScale = Vector3.one;

        private bool isRemoteControlled = false;
        private string remoteItemId = string.Empty;

        public string RadarItemId => string.IsNullOrWhiteSpace(radarItemId) ? "R1" : radarItemId;
        public string DisplayedItemId => displayedItemId ?? string.Empty;
        public void SetRemoteHeldItem(string itemId)
        {
            isRemoteControlled = true;
            remoteItemId = itemId ?? string.Empty;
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
        }

        public Transform HoldPoint => holdPoint;
        public Transform GripTarget => gripTarget;
        public Transform ArmTarget => armTarget;
        public bool IsHolding => heldObject != null;
        public GameObject HeldObject => heldObject;
        public string HeldItemId => isActiveAndEnabled && heldObject != null &&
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

        /*
        public void PlayPickupAnimation()
        {
            if (IsDropping) return;
            if (!isActiveAndEnabled || holdAnimator == null || !holdAnimator.isActiveAndEnabled
                || holdAnimator.runtimeAnimatorController == null
                || pickupLayerIndex < 0 || !holdAnimator.HasState(pickupLayerIndex, pickupStateHash))
                return;

            pickupPending = true;
            pickupStartDeadline = Time.unscaledTime + 1f;
            // Start immediately even when collecting from a crouch or during another pickup.
            holdAnimator.CrossFadeInFixedTime(pickupStateHash, 0.1f, pickupLayerIndex, 0f);
            if (holdLayerIndex >= 0)
                holdAnimator.SetLayerWeight(holdLayerIndex, 0f);
            if (heldObject != null)
                heldObject.SetActive(false);
        }*/

        public void PlayPickupAnimation()
        {
            if (IsDropping) return;
            if (!isActiveAndEnabled || holdAnimator == null || !holdAnimator.isActiveAndEnabled || pickupLayerIndex < 0) return;

            ExecutePickupVisuals();
        }

        private void ExecutePickupVisuals()
        {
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
            dropController = GetComponent<ItemDropController>();
            holdAnimator = GetComponentInChildren<Animator>();
            if (holdAnimator != null && holdAnimator.runtimeAnimatorController != null)
            {
                holdLayerIndex = holdAnimator.GetLayerIndex(holdAnimationLayer);
                pickupLayerIndex = holdAnimator.GetLayerIndex("PickupLayer");
                if (pickupLayerIndex < 0 || !holdAnimator.HasState(pickupLayerIndex, pickupStateHash))
                    Debug.LogWarning("Pickup requires a PickupLayer containing a PickupItem state on the player Animator.", this);
                else
                    holdAnimator.SetLayerWeight(pickupLayerIndex, 1f);
            }
            EnsureHoldPoint();
            EnsureArmTarget();
            BuildTemplateCatalog();

            if (GetComponent<FirstPersonArmRig>() == null)
                gameObject.AddComponent<FirstPersonArmRig>();

            if (GetComponent<TER.Radar.RadarScreenState>() == null)
                gameObject.AddComponent<TER.Radar.RadarScreenState>();
        }

        private void Update()
        {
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
            /*
            string selectedId = inventory != null && inventory.SelectedItem != null
                ? inventory.SelectedItem.Id
                : string.Empty;

            // Defer the equipped visual until pickup and its outgoing transition finish.
            if (!pickingUp && !IsDropping && selectedId != displayedItemId)
                Show(selectedId);*/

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
        }

        private void OnDisable()
        {
            pickupPending = false;
            if (holdAnimator != null && holdLayerIndex >= 0)
                holdAnimator.SetLayerWeight(holdLayerIndex, 0f);
        }

        private void LateUpdate()
        {
            // BỔ SUNG: Thêm cameraTransform và armAnchor vào lệnh chặn lỗi
            if (armTarget == null || cameraTransform == null || armAnchor == null) EnsureArmTarget();

            if (holdPoint == null || armTarget == null || cameraTransform == null || armAnchor == null)
                return;

            // holdPoint.localPosition = handHoldPosition;

            armTarget.position = armAnchor.position
                + cameraTransform.forward * armAimDistance
                + cameraTransform.right * armAimScreenOffset.x
                + cameraTransform.up * armAimScreenOffset.y;
            armTarget.rotation = cameraTransform.rotation * Quaternion.Euler(armTargetRotation);
        }

        public bool RegisterTemplate(ItemPickup pickup)
        {
            if (pickup == null || pickup.Item == null || string.IsNullOrWhiteSpace(pickup.Item.Id))
                return false;

            string id = pickup.Item.Id;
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


        /*
        private void EnsureArmTarget()
        {
            Animator animator = GetComponentInChildren<Animator>();
            Camera playerCamera = GetComponentInChildren<Camera>();
            armAnchor = animator != null
                ? animator.GetBoneTransform(HumanBodyBones.RightUpperArm)
                : null;
            cameraTransform = playerCamera != null ? playerCamera.transform : null;

            if (armAnchor == null || cameraTransform == null)
            {
                Debug.LogError("Right upper-arm bone or Player camera was not found for the arm target.", this);
                return;
            }

            GameObject target = new GameObject("RightArmTarget");
            armTarget = target.transform;
            armTarget.SetParent(transform, false);
            armTarget.position = armAnchor.position
                + cameraTransform.forward * armAimDistance;
            armTarget.rotation = cameraTransform.rotation * Quaternion.Euler(armTargetRotation);
        }*/

        private void EnsureArmTarget()
        {
            Animator animator = GetComponentInChildren<Animator>();
            Camera playerCamera = GetComponentInChildren<Camera>(true);
            if (playerCamera == null) playerCamera = Camera.main;

            armAnchor = animator != null ? animator.GetBoneTransform(HumanBodyBones.RightUpperArm) : null;
            cameraTransform = playerCamera != null ? playerCamera.transform : null;

            if (armAnchor == null || cameraTransform == null) return;
            if (armTarget != null) return;

            GameObject target = new GameObject("RightArmTarget");
            armTarget = target.transform;
            armTarget.SetParent(transform, false);
            armTarget.position = armAnchor.position + cameraTransform.forward * armAimDistance;
            armTarget.rotation = cameraTransform.rotation * Quaternion.Euler(armTargetRotation);
        }

        private void Show(string itemId)
        {
            if (heldObject != null)
                Destroy(heldObject);

            heldObject = null;
            gripTarget = null;
            displayedItemId = itemId;

            Transform targetHoldPoint = itemId == radarItemId && radarHoldPoint != null
                ? radarHoldPoint
                : holdPoint;

            if (string.IsNullOrEmpty(itemId) || targetHoldPoint == null)
                return;

            if (!templates.ContainsKey(itemId) || templates[itemId] == null)
            {
                BuildTemplateCatalog();
            }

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

            heldObject = Instantiate(template, targetHoldPoint);
            heldObject.name = $"Held_{itemId}";
            if (templateWorldScales.TryGetValue(itemId, out Vector3 worldScale))
                ApplyWorldScale(heldObject.transform, worldScale);
            gripTarget = FindChild(heldObject.transform, "RightHandGrip");
            AlignGrip(heldObject.transform, gripTarget);
            heldObject.SetActive(true);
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
            ParkPoint(radarHoldPoint, parkingParent, ref radarPoseSaved, ref savedRadarPosition, ref savedRadarRotation, ref savedRadarScale, ref savedRadarHandScale);
        }

        /// <summary>
        /// Parents the hand sockets onto the new skeleton and refreshes the arm aim bone.
        /// </summary>
        public void AttachHoldPoints(Animator animator)
        {
            if (animator == null)
                return;

            Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand == null)
            {
                Debug.LogError("Character swap could not find the right hand bone.", this);
                return;
            }

            PlacePoint(holdPoint, hand, holdPoseSaved, savedHoldPosition, savedHoldRotation, savedHoldScale, savedHoldHandScale);
            PlacePoint(radarHoldPoint, hand, radarPoseSaved, savedRadarPosition, savedRadarRotation, savedRadarScale, savedRadarHandScale);
            armAnchor = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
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
