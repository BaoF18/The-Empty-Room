using UnityEngine;
using UnityEngine.UI;
using TER.Player.Core;

using ItemDefinition = TER.Items.ItemDefinition;
using ItemPickup = TER.Items.ItemPickup;

namespace TER.TDKHOA.Items
{
    /// <summary>
    /// Giữ chuột trái để nạp lực, thả chuột để ném item đang chọn.
    /// Phím G vẫn đặt đồ xuống sàn qua ItemDropController.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Inventory))]
    public class ItemThrowController : MonoBehaviour
    {
        [Header("Throw")]
        [SerializeField] private float minThrowSpeed = 2f;
        [SerializeField] private float maxThrowSpeed = 10f;
        [SerializeField, Min(0.05f)] private float chargeDuration = 1f;
        [SerializeField] private float upwardBias = 0.2f;
        [SerializeField] private float spawnClearance = 0.2f;
        [SerializeField] private float playerIgnoreDuration = 0.2f;

        Inventory inventory;
        ItemDropController dropController;
        HeldItemController heldItems;
        InventoryToolbarUI toolbarUI;
        TER.Player.Input.PlayerInputReader inputReader;
        TER.Player.Networking.PlayerNetworkSync netSync;

        bool isCharging;
        float chargeStartTime;
        ItemDefinition chargedItem;

        GameObject barRoot;
        Image chargeFill;

        void Awake()
        {
            inventory = GetComponent<Inventory>();
            dropController = GetComponent<ItemDropController>();
            heldItems = GetComponent<HeldItemController>();
            toolbarUI = GetComponent<InventoryToolbarUI>();
            inputReader = GetComponent<TER.Player.Input.PlayerInputReader>();
            netSync = GetComponent<TER.Player.Networking.PlayerNetworkSync>();
        }

        void OnEnable()
        {
            if (inputReader == null)
                inputReader = GetComponent<TER.Player.Input.PlayerInputReader>();
            if (inputReader == null)
                return;

            inputReader.TryConsumeAttackForThrow += TryBeginCharge;
            inputReader.OnAttackReleased += ReleaseCharge;
        }

        void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.TryConsumeAttackForThrow -= TryBeginCharge;
                inputReader.OnAttackReleased -= ReleaseCharge;
            }

            CancelCharge();
        }

        void OnDestroy()
        {
            if (barRoot != null)
                Destroy(barRoot);
        }

        void Update()
        {
            if (!isCharging)
                return;

            if (!CanKeepCharging())
            {
                CancelCharge();
                return;
            }

            ShowBar(Charge01);
        }

        public void CancelCharge()
        {
            isCharging = false;
            chargedItem = null;
            HideBar();
        }

        public bool TryBeginCharge()
        {
            if (isCharging)
                return true;

            if (inventory == null || inventory.SelectedItem == null)
                return false;
            if (dropController != null && dropController.IsDropping)
                return false;
            if (heldItems != null && heldItems.IsPickingUp)
                return false;
            if (PlayerInteractionLock.IsBusy)
                return false;

            chargedItem = inventory.SelectedItem;
            chargeStartTime = Time.time;
            isCharging = true;
            ShowBar(0f);
            return true;
        }

        public void ReleaseCharge()
        {
            if (!isCharging)
                return;

            ItemDefinition item = chargedItem;
            float charge = Charge01;
            CancelCharge();

            if (!CanRelease(item))
                return;

            Throw(item, charge);
        }

        public void SpawnRemoteThrownItem(string itemId, Vector3 origin, Quaternion rotation, Vector3 velocity)
        {
            if (dropController == null || !dropController.TryResolveDrop(itemId, out ItemDefinition item, out GameObject prefab))
                return;
            if (!CanThrowPrefab(prefab))
                return;

            SpawnProjectile(prefab, item, origin, rotation, velocity);
        }

        float Charge01 => Mathf.Clamp01((Time.time - chargeStartTime) / chargeDuration);

        bool CanKeepCharging()
        {
            return chargedItem != null
                && inventory != null
                && inventory.SelectedItem == chargedItem
                && (dropController == null || !dropController.IsDropping)
                && (heldItems == null || !heldItems.IsPickingUp)
                && !PlayerInteractionLock.IsBusy;
        }

        bool CanRelease(ItemDefinition item)
        {
            return item != null
                && inventory != null
                && inventory.SelectedItem == item
                && (dropController == null || !dropController.IsDropping)
                && (heldItems == null || !heldItems.IsPickingUp)
                && !PlayerInteractionLock.IsBusy;
        }

        void Throw(ItemDefinition item, float charge)
        {
            if (dropController == null)
                return;

            GameObject prefab = dropController.GetDropPrefab(item);
            if (!CanThrowPrefab(prefab))
            {
                Debug.LogWarning(
                    $"Cannot throw '{item.Id}'. The drop prefab needs a Rigidbody and a non-trigger collider.",
                    this);
                return;
            }

            GetThrowPose(out Vector3 origin, out Quaternion rotation, out Vector3 velocity, charge);

            GameObject thrown = SpawnProjectile(prefab, item, origin, rotation, velocity);
            if (thrown == null)
                return;

            if (!inventory.RemoveSelectedItem(out ItemDefinition removed) || removed != item)
            {
                Destroy(thrown);
                return;
            }

            if (netSync != null && netSync.IsSpawned)
                netSync.NotifyItemThrown(item.Id, origin, rotation, velocity);

            if (toolbarUI != null)
                toolbarUI.ShowTemporarily();
        }

        GameObject SpawnProjectile(GameObject prefab, ItemDefinition item, Vector3 origin, Quaternion rotation, Vector3 velocity)
        {
            GameObject thrown = Instantiate(prefab, origin, rotation);
            if (thrown == null)
                return null;

            Rigidbody body = thrown.GetComponentInChildren<Rigidbody>(true);
            if (body == null)
            {
                Destroy(thrown);
                return null;
            }

            body.gameObject.SetActive(true);
            ThrownItemImpact impact = body.GetComponent<ThrownItemImpact>();
            if (impact == null)
                impact = body.gameObject.AddComponent<ThrownItemImpact>();

            LayerMask ground = dropController != null ? dropController.GroundMask : (LayerMask)Physics.DefaultRaycastLayers;
            impact.Launch(item, ground, velocity, transform, playerIgnoreDuration);

            Collider[] colliders = thrown.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null && !colliders[i].isTrigger)
                    colliders[i].enabled = true;
            }

            ItemPickup pickup = thrown.GetComponent<ItemPickup>();
            if (pickup == null)
                pickup = thrown.GetComponentInChildren<ItemPickup>(true);
            if (pickup != null)
            {
                pickup.enabled = true;
                if (heldItems != null)
                    heldItems.RegisterTemplate(pickup);
            }

            return thrown;
        }

        void GetThrowPose(out Vector3 origin, out Quaternion rotation, out Vector3 velocity, float charge)
        {
            Transform aim = dropController != null ? dropController.AimPoint : transform;
            if (aim == null)
                aim = transform;
            Vector3 look = aim.forward.sqrMagnitude > 0.0001f ? aim.forward.normalized : transform.forward;

            origin = heldItems != null && heldItems.HoldPoint != null
                ? heldItems.HoldPoint.position
                : aim.position;
            origin += look * spawnClearance;
            rotation = Mathf.Abs(Vector3.Dot(look, Vector3.up)) > 0.999f
                ? Quaternion.identity
                : Quaternion.LookRotation(look, Vector3.up);

            Vector3 direction = look + Vector3.up * upwardBias;
            if (direction.sqrMagnitude < 0.0001f)
                direction = look;
            direction.Normalize();

            float speed = Mathf.Lerp(minThrowSpeed, maxThrowSpeed, Mathf.Clamp01(charge));
            velocity = direction * speed;
        }

        static bool CanThrowPrefab(GameObject prefab)
        {
            if (prefab == null || prefab.GetComponentInChildren<Rigidbody>(true) == null)
                return false;

            Collider[] colliders = prefab.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null && !colliders[i].isTrigger)
                    return true;
            }

            return false;
        }

        void ShowBar(float charge)
        {
            EnsureBar();
            barRoot.SetActive(true);
            RectTransform fill = chargeFill.rectTransform;
            fill.sizeDelta = new Vector2(Mathf.Lerp(16f, 216f, Mathf.Clamp01(charge)), 10f);
        }

        void HideBar()
        {
            if (barRoot != null)
                barRoot.SetActive(false);
        }

        void EnsureBar()
        {
            if (barRoot != null)
                return;

            Canvas canvas = TER.Interaction.OverlayCanvas.Create("ThrowChargeCanvas", 46);
            canvas.transform.SetParent(transform, false);
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            RectTransform track = CreateBar(canvas.transform, "ChargeTrack", new Color(0f, 0f, 0f, 0.55f));
            track.anchorMin = new Vector2(0.5f, 0f);
            track.anchorMax = new Vector2(0.5f, 0f);
            track.pivot = new Vector2(0.5f, 0f);
            track.anchoredPosition = new Vector2(0f, 120f);
            track.sizeDelta = new Vector2(220f, 14f);

            RectTransform fill = CreateBar(track, "ChargeFill", new Color(0.93f, 0.78f, 0.32f, 0.95f));
            fill.anchorMin = new Vector2(0f, 0.5f);
            fill.anchorMax = new Vector2(0f, 0.5f);
            fill.pivot = new Vector2(0f, 0.5f);
            fill.anchoredPosition = new Vector2(2f, 0f);
            fill.sizeDelta = new Vector2(16f, 10f);
            chargeFill = fill.GetComponent<Image>();
            barRoot = canvas.gameObject;
        }

        static RectTransform CreateBar(Transform parent, string name, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Image image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image.rectTransform;
        }
    }
}
