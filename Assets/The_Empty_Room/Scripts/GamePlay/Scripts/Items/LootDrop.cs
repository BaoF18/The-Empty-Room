using System.Collections.Generic;
using TER.Flags;
using UnityEngine;

namespace TER.Items
{
    [System.Serializable]
    public class WeightedLootEntry
    {
        public ItemDefinition item;
        [Tooltip("Prefab hiện trên map. Để trống thì dùng Loot Pickup Prefab, hoặc khối hộp tạm nếu prefab đó cũng trống.")]
        public GameObject prefab;
        [Tooltip("Trọng số rơi. Tỷ lệ thật = weight của món này / tổng weight trong list. 0 = không bao giờ rơi.")]
        [Min(0f)] public float weight = 1f;
    }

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

        [Header("Bảng loot ngẫu nhiên")]
        [Tooltip("Có ít nhất một dòng hợp lệ thì hòm roll một món theo weight. Để trống để giữ món cố định ở mục Chest.")]
        [SerializeField] private List<WeightedLootEntry> lootTable = new List<WeightedLootEntry>();

        private bool released;
        private bool lootGiven;
        private bool useSyncedLoot;
        private int syncedLootIndex = -1;

        public bool IsReleased => released;

        public string RequiredFlag => requiredFlag;

        public void SetRequiredFlag(string flag)
        {
            if (!string.IsNullOrEmpty(flag))
                requiredFlag = flag;
        }

        public ItemDefinition Loot
        {
            get => loot;
            set => loot = value;
        }

        public void Release(int lootIndex)
        {
            useSyncedLoot = true;
            syncedLootIndex = lootIndex;
            Release();
        }

        public int RollLootIndex()
        {
            if (lootTable == null || lootTable.Count == 0)
                return -1;

            float total = 0f;
            for (int i = 0; i < lootTable.Count; i++)
            {
                if (!IsRollable(lootTable[i]))
                    continue;

                total += lootTable[i].weight;
            }

            if (total <= 0f)
                return -1;

            float roll = Random.Range(0f, total);
            float accumulated = 0f;
            for (int i = 0; i < lootTable.Count; i++)
            {
                if (!IsRollable(lootTable[i]))
                    continue;

                accumulated += lootTable[i].weight;
                if (roll < accumulated)
                    return i;
            }

            return -1;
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

        private void Start()
        {
            ChestFlagAssigner.AssignUniqueFlags();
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

            WeightedLootEntry picked = ResolveLootEntry();
            ItemDefinition itemToGive = picked != null ? picked.item : loot;
            GameObject prefabToSpawn = picked != null ? picked.prefab : lootPickupPrefab;

            GameObject spawned = null;
            if (picked == null && lootObject != null)
            {
                spawned = SpawnFromLootObject(position, rotation);
            }
            else if (prefabToSpawn != null)
            {
                spawned = Instantiate(prefabToSpawn, position, rotation);
            }
            else if (picked != null && lootPickupPrefab != null)
            {
                spawned = Instantiate(lootPickupPrefab, position, rotation);
            }
            else if (itemToGive != null)
            {
                spawned = CreateFallbackPickup(position, rotation, itemToGive);
            }

            if (spawned == null)
                return;

            ItemPickup pickup = spawned.GetComponent<ItemPickup>();
            if (pickup == null)
                pickup = spawned.AddComponent<ItemPickup>();

            if (itemToGive != null)
                pickup.Item = itemToGive;

            EnsurePickupCollider(spawned);
            ApplyPop(spawned);
            RegisterHoldTemplate(pickup);
            lootGiven = true;
        }

        private WeightedLootEntry ResolveLootEntry()
        {
            if (useSyncedLoot)
            {
                if (lootTable != null && syncedLootIndex >= 0 && syncedLootIndex < lootTable.Count)
                    return lootTable[syncedLootIndex];

                return null;
            }

            int index = RollLootIndex();
            if (lootTable == null || index < 0 || index >= lootTable.Count)
                return null;

            return lootTable[index];
        }

        private static bool IsRollable(WeightedLootEntry entry)
        {
            return entry != null
                && entry.weight > 0f
                && (entry.item != null || entry.prefab != null);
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

        private GameObject CreateFallbackPickup(Vector3 position, Quaternion rotation, ItemDefinition item)
        {
            GameObject spawned = GameObject.CreatePrimitive(PrimitiveType.Cube);
            spawned.name = item != null ? item.DisplayName : "Loot";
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
