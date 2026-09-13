using TER.Flags;
using UnityEngine;

namespace TER.Items
{
    public class LootDrop : MonoBehaviour
    {
        [Header("Unlock")]
        [Tooltip("Trùng Unlock Flag của lockpick / khóa số / minigame khác.")]
        [SerializeField] private string requiredFlag;

        [Header("Chest")]
        [SerializeField] private ItemDefinition loot;
        [SerializeField] private Animator animator;
        [SerializeField] private string openTrigger = "Open";
        [Tooltip("Item đặt sẵn trong hòm (tắt sẵn). Mở khóa sẽ bật và nhả ra.")]
        [SerializeField] private GameObject lootObject;
        [Tooltip("Nếu không có Loot Object thì spawn prefab này.")]
        [SerializeField] private GameObject lootPickupPrefab;
        [SerializeField] private Transform lootSpawnPoint;
        [SerializeField] private Vector3 lootSpawnOffset = new Vector3(0f, 0.35f, 0.25f);
        [SerializeField] private Vector3 lootPopVelocity = new Vector3(0f, 2.2f, 0.35f);
        [SerializeField] private float lootSpawnDelay = 2f;

        private bool released;
        private bool lootGiven;

        public bool IsReleased => released;

        public ItemDefinition Loot
        {
            get => loot;
            set => loot = value;
        }

        public void Release()
        {
            if (released)
                return;

            released = true;
            PlayOpenAnimation();

            if (lootSpawnDelay <= 0f)
                SpawnLoot();
            else
                Invoke(nameof(SpawnLoot), lootSpawnDelay);
        }

        private void Awake()
        {
            if (lootObject != null && IsSceneObject(lootObject))
                lootObject.SetActive(false);
        }

        private void OnEnable()
        {
            GameFlagStore.FlagSet += HandleFlagSet;
            TryReleaseIfFlagAlreadySet();
        }

        private void OnDisable()
        {
            GameFlagStore.FlagSet -= HandleFlagSet;
        }

        private void OnDestroy()
        {
            CancelInvoke(nameof(SpawnLoot));
        }

        private void HandleFlagSet(string flag)
        {
            if (string.IsNullOrEmpty(requiredFlag))
                return;

            if (flag == requiredFlag)
                Release();
        }

        private void TryReleaseIfFlagAlreadySet()
        {
            if (string.IsNullOrEmpty(requiredFlag) || released)
                return;

            GameFlagStore store = FindFirstObjectByType<GameFlagStore>();
            if (store != null && store.Has(requiredFlag))
                Release();
        }

        private void PlayOpenAnimation()
        {
            if (animator == null)
                animator = GetComponentInChildren<Animator>();

            if (animator == null || string.IsNullOrEmpty(openTrigger))
                return;

            animator.SetTrigger(openTrigger);
        }

        private void SpawnLoot()
        {
            if (lootGiven)
                return;

            GetSpawnPose(out Vector3 position, out Quaternion rotation);

            GameObject spawned = null;
            if (lootObject != null)
            {
                spawned = SpawnFromLootObject(position, rotation);
            }
            else if (lootPickupPrefab != null)
            {
                spawned = Instantiate(lootPickupPrefab, position, rotation);
            }
            else if (loot != null)
            {
                spawned = CreateFallbackPickup(position, rotation);
            }

            if (spawned == null)
                return;

            ItemPickup pickup = spawned.GetComponent<ItemPickup>();
            if (pickup == null)
                pickup = spawned.AddComponent<ItemPickup>();

            if (loot != null)
                pickup.Item = loot;

            EnsurePickupCollider(spawned);
            ApplyPop(spawned);
            RegisterHoldTemplate(pickup);
            lootGiven = true;
        }

        private GameObject SpawnFromLootObject(Vector3 position, Quaternion rotation)
        {
            if (!IsSceneObject(lootObject))
                return Instantiate(lootObject, position, rotation);

            lootObject.transform.SetParent(null, true);
            lootObject.transform.SetPositionAndRotation(position, rotation);
            lootObject.SetActive(true);
            return lootObject;
        }

        private static bool IsSceneObject(GameObject go)
        {
            return go != null && go.scene.IsValid();
        }

        private void GetSpawnPose(out Vector3 position, out Quaternion rotation)
        {
            if (lootSpawnPoint != null)
            {
                position = lootSpawnPoint.position;
                rotation = lootSpawnPoint.rotation;
                return;
            }

            position = transform.position + transform.TransformVector(lootSpawnOffset);
            rotation = transform.rotation;
        }

        private GameObject CreateFallbackPickup(Vector3 position, Quaternion rotation)
        {
            GameObject spawned = GameObject.CreatePrimitive(PrimitiveType.Cube);
            spawned.name = loot != null ? loot.DisplayName : "Loot";
            spawned.transform.SetPositionAndRotation(position, rotation);
            spawned.transform.localScale = Vector3.one * 0.2f;
            return spawned;
        }

        private static void EnsurePickupCollider(GameObject spawned)
        {
            if (spawned.GetComponentInChildren<Collider>() != null)
                return;

            SphereCollider sphere = spawned.AddComponent<SphereCollider>();
            sphere.radius = 0.25f;
        }

        private void ApplyPop(GameObject spawned)
        {
            if (lootPopVelocity.sqrMagnitude < 0.0001f)
                return;

            Rigidbody body = spawned.GetComponent<Rigidbody>();
            if (body == null)
                return;

            body.AddForce(transform.TransformDirection(lootPopVelocity), ForceMode.VelocityChange);
        }

        private static void RegisterHoldTemplate(ItemPickup pickup)
        {
            TER.TDKHOA.Items.HeldItemController held =
                FindFirstObjectByType<TER.TDKHOA.Items.HeldItemController>();
            held?.RegisterTemplate(pickup);
        }
    }
}
