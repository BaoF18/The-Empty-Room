using System.Collections.Generic;
using ItemPickup = TER.Items.ItemPickup;
using UnityEngine;

namespace TER.TDKHOA.Items
{
    [DefaultExecutionOrder(100)]
    public class HeldItemController : MonoBehaviour
    {
        [SerializeField] private Transform holdPoint;
        [SerializeField] private Vector3 localPosition = Vector3.zero;
        [SerializeField] private Vector3 localRotation;
        [SerializeField] private Vector3 localScale = Vector3.one * 0.25f;
        [SerializeField] private Vector3 handHoldPosition = new Vector3(0f, 0.08f, 0.05f);
        [Header("Arm Target")]
        [SerializeField] private float armAimDistance = 1f;
        [SerializeField] private Vector2 armAimScreenOffset = Vector2.zero;
        [SerializeField] private Vector3 armTargetRotation = Vector3.zero;

        private readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();
        private Inventory inventory;
        private GameObject heldObject;
        private Transform gripTarget;
        private Transform armTarget;
        private Transform armAnchor;
        private Transform cameraTransform;
        private string displayedItemId;

        public Transform HoldPoint => holdPoint;
        public Transform GripTarget => gripTarget;
        public Transform ArmTarget => armTarget;
        public bool IsHolding => heldObject != null;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            EnsureHoldPoint();
            EnsureArmTarget();
            BuildTemplateCatalog();

            if (GetComponent<FirstPersonArmRig>() == null)
                gameObject.AddComponent<FirstPersonArmRig>();
        }

        private void Update()
        {
            string selectedId = inventory != null && inventory.SelectedItem != null
                ? inventory.SelectedItem.Id
                : string.Empty;

            if (selectedId != displayedItemId)
                Show(selectedId);
        }

        private void LateUpdate()
        {
            if (holdPoint == null || armTarget == null)
                return;

            holdPoint.localPosition = handHoldPosition;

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

            GameObject template = Instantiate(pickup.gameObject, transform);
            template.name = $"HeldTemplate_{id}";
            PrepareVisual(template);
            template.SetActive(false);
            templates[id] = template;
            return true;
        }

        private void BuildTemplateCatalog()
        {
            ItemPickup[] pickups = FindObjectsByType<ItemPickup>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            for (int i = 0; i < pickups.Length; i++)
                RegisterTemplate(pickups[i]);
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
        }

        private void Show(string itemId)
        {
            if (heldObject != null)
                Destroy(heldObject);

            heldObject = null;
            gripTarget = null;
            displayedItemId = itemId;

            if (string.IsNullOrEmpty(itemId) || holdPoint == null)
                return;

            if (!templates.TryGetValue(itemId, out GameObject template) || template == null)
            {
                Debug.LogWarning($"No scene pickup visual found for item ID '{itemId}'.", this);
                return;
            }

            heldObject = Instantiate(template, holdPoint);
            heldObject.name = $"Held_{itemId}";
            heldObject.transform.localPosition = localPosition;
            heldObject.transform.localRotation = Quaternion.Euler(localRotation);
            heldObject.transform.localScale = localScale;
            heldObject.SetActive(true);
            gripTarget = FindChild(heldObject.transform, "RightHandGrip");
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
