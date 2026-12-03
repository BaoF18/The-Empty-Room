using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using TER.Combat;
using TER.EnemyAI.Base;
using TER.Items.Network;
using TER.Player.Core;

using ItemDefinition = TER.Items.ItemDefinition;
using ItemPickup = TER.Items.ItemPickup;
using WeaponItemDefinition = TER.Items.WeaponItemDefinition;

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
        int nextThrowId;
        readonly Dictionary<int, GameObject> thrownCopies = new Dictionary<int, GameObject>();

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

        public void SpawnRemoteThrownItem(string itemId, Vector3 origin, Quaternion rotation, Vector3 velocity, int throwId)
        {
            if (dropController == null || !dropController.TryResolveDrop(itemId, out ItemDefinition item, out GameObject prefab))
                return;
            if (!CanThrowPrefab(prefab))
                return;

            SpawnProjectile(prefab, item, origin, rotation, velocity, throwId, false);
        }

        public void PlayRemoteImpact(int throwId, string itemId, Vector3 point)
        {
            if (TryGetWeapon(itemId, out WeaponItemDefinition weapon))
                PlayImpact(weapon, point);
            DestroyThrown(throwId);
        }

        public bool TryGetWeapon(string itemId, out WeaponItemDefinition weapon)
        {
            weapon = null;
            if (dropController == null || !dropController.TryResolveDrop(itemId, out ItemDefinition item, out _))
                return false;

            weapon = item as WeaponItemDefinition;
            return weapon != null;
        }

        public static bool WeaponHasEffect(WeaponItemDefinition weapon)
        {
            return weapon != null && (weapon.damageAmount > 0f || weapon.stunDuration > 0f);
        }

        public static bool IsEnemy(HealthComponent health)
        {
            if (health == null)
                return false;

            return health.GetComponentInParent<EnemyBase>() != null
                || health.GetComponentInParent<EnemyDeathReporter>() != null;
        }

        public bool ApplyThrownHit(int throwId, HealthComponent health, WeaponItemDefinition weapon)
        {
            if (!thrownCopies.TryGetValue(throwId, out GameObject projectile) || projectile == null)
                return false;

            ApplyWeaponHit(projectile, health, weapon);
            return true;
        }

        static void ApplyWeaponHit(GameObject projectile, HealthComponent health, WeaponItemDefinition weapon)
        {
            if (projectile == null || health == null || health.IsDead || !WeaponHasEffect(weapon))
                return;

            DamageDealer dealer = projectile.GetComponent<DamageDealer>();
            if (dealer == null)
                dealer = projectile.GetComponentInChildren<DamageDealer>(true);
            if (dealer == null)
                return;

            dealer.weaponData = weapon;
            dealer.DealDamageTo(health.gameObject);
        }

        public bool ReportEnemyHit(int throwId, HealthComponent health, WeaponItemDefinition weapon, Vector3 point)
        {
            if (!WeaponHasEffect(weapon) || health == null || health.IsDead || !IsEnemy(health))
                return false;

            bool networked = netSync != null && netSync.IsSpawned;
            if (networked)
            {
                NetworkObject enemyNet = health.GetComponentInParent<NetworkObject>();
                if (enemyNet == null || !enemyNet.IsSpawned)
                    return false;

                PlayImpact(weapon, point);
                // Host dùng cùng một bản với server, nên phải báo trong khi món còn tồn tại.
                netSync.NotifyThrownItemHit(throwId, weapon.Id, enemyNet.NetworkObjectId, point);
                DestroyThrown(throwId);
                return true;
            }

            ApplyThrownHit(throwId, health, weapon);
            PlayImpact(weapon, point);
            DestroyThrown(throwId);
            return true;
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

            GameObject prefab = ResolveThrowPrefab(item);
            if (!CanThrowPrefab(prefab))
            {
                Debug.LogWarning(
                    $"Cannot throw '{item.Id}'. The drop prefab needs a Rigidbody and a non-trigger collider.",
                    this);
                return;
            }

            GetThrowPose(out Vector3 origin, out Quaternion rotation, out Vector3 velocity, charge);

            float cookedRemainingFuse = -1f;
            var bombHandler = GetComponent<TER.Items.PlayerBombHandler>();
            if (bombHandler != null)
                cookedRemainingFuse = bombHandler.ConsumeCookedFuseOnThrow(item);

            // Server-authoritative path for registered NetworkObject prefabs in Multiplayer:
            // Client does NOT Instantiate locally; Server spawns and simulates the projectile.
            bool isNetworked = netSync != null && netSync.IsSpawned;
            if (isNetworked && TER.Player.Networking.PlayerNetworkSync.IsRegisteredNetworkPrefab(prefab))
            {
                if (!inventory.RemoveSelectedItem(out ItemDefinition removed) || removed != item)
                    return;

                netSync.RequestThrowNetworkItem(item.Id, origin, rotation, velocity, cookedRemainingFuse);

                if (toolbarUI != null)
                    toolbarUI.ShowTemporarily();
                return;
            }

            int throwId = ++nextThrowId;
            GameObject thrown = SpawnProjectile(prefab, item, origin, rotation, velocity, throwId, true, cookedRemainingFuse);
            if (thrown == null)
                return;

            if (!inventory.RemoveSelectedItem(out ItemDefinition removedLocal) || removedLocal != item)
            {
                DestroyThrown(throwId);
                return;
            }

            if (isNetworked)
                netSync.NotifyItemThrown(item.Id, origin, rotation, velocity, throwId);

            if (toolbarUI != null)
                toolbarUI.ShowTemporarily();
        }

        /// <summary>
        /// Server-only: instantiates a registered NetworkObject throwable prefab, spawns it via NGO,
        /// and initializes either ThrowableBomb (legacy) or NetworkItemSync + ThrownItemImpact (modular).
        /// </summary>
        public GameObject SpawnNetworkedProjectileOnServer(
            ItemDefinition item,
            GameObject prefab,
            Vector3 origin,
            Quaternion rotation,
            Vector3 velocity,
            float cookedRemainingFuse = -1f)
        {
            if (prefab == null || !CanThrowPrefab(prefab))
                return null;

            GameObject thrown = Instantiate(prefab, origin, rotation);
            if (thrown == null)
                return null;

            NetworkObject netObj = thrown.GetComponent<NetworkObject>();
            if (netObj == null)
            {
                Destroy(thrown);
                return null;
            }

            AttachDisabledDealer(thrown);

            Rigidbody body = thrown.GetComponentInChildren<Rigidbody>(true);
            if (body == null)
            {
                Destroy(thrown);
                return null;
            }

            body.gameObject.SetActive(true);

            Collider[] colliders = thrown.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null && !colliders[i].isTrigger)
                    colliders[i].enabled = true;
            }

            ItemPickup pickup = thrown.GetComponentInChildren<ItemPickup>(true);
            if (pickup != null && heldItems != null)
            {
                heldItems.RegisterTemplate(pickup);
            }

            var throwableBomb = thrown.GetComponentInChildren<TER.Items.ThrowableBomb>(true);
            NetworkItemSync itemSync = thrown.GetComponent<NetworkItemSync>();

            if (throwableBomb != null)
            {
                throwableBomb.SetThrower(gameObject);
                if (item is TER.Items.BombItemDefinition bombDef)
                {
                    throwableBomb.ConfigureStats(bombDef.explosionDamage, bombDef.explosionRadius);
                }
            }

            // Spawn on the network first so NetworkVariables and ClientRpcs are active.
            netObj.Spawn(true);

            if (itemSync != null)
            {
                itemSync.SetLifecycleOnServer(NetworkItemLifecycle.ThrownProjectile);
            }

            if (throwableBomb != null)
            {
                throwableBomb.ThrowWithVelocity(velocity, playerIgnoreDuration, cookedRemainingFuse);
                return thrown;
            }

            if (itemSync == null && thrown.GetComponent<Unity.Netcode.Components.NetworkTransform>() == null)
            {
                Debug.LogWarning(
                    $"[ItemThrowController] Networked prefab '{prefab.name}' has no NetworkItemSync or NetworkTransform. " +
                    "Attach NetworkItemSync to synchronize flight trajectory and impact VFX/SFX across clients.",
                    thrown);
            }

            ThrownItemImpact impact = body.GetComponent<ThrownItemImpact>();
            if (impact == null)
                impact = body.gameObject.AddComponent<ThrownItemImpact>();

            LayerMask ground = dropController != null ? dropController.GroundMask : (LayerMask)Physics.DefaultRaycastLayers;
            impact.LaunchServerAuthoritative(item, ground, velocity, gameObject, playerIgnoreDuration, itemSync);
            return thrown;
        }

        private GameObject ResolveThrowPrefab(ItemDefinition item)
        {
            if (item == null) return null;

            GameObject prefab = dropController != null ? dropController.GetDropPrefab(item) : null;
            if (prefab != null) return prefab;

            if (item is TER.Items.BombItemDefinition bombDef && bombDef.bombPrefab != null)
                return bombDef.bombPrefab;

            if (TER.Player.Networking.PlayerNetworkSync.TryFindRegisteredItemPrefabById(item.Id, out _, out GameObject netPrefab))
                return netPrefab;

            return null;
        }

        GameObject SpawnProjectile(
            GameObject prefab,
            ItemDefinition item,
            Vector3 origin,
            Quaternion rotation,
            Vector3 velocity,
            int throwId,
            bool reportHits,
            float cookedRemainingFuse = -1f)
        {
            GameObject thrown = Instantiate(prefab, origin, rotation);
            if (thrown == null)
                return null;

            AttachDisabledDealer(thrown);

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
            impact.Launch(item, ground, velocity, transform, playerIgnoreDuration, this, throwId, reportHits);
            thrownCopies[throwId] = thrown;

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

            var throwableBomb = thrown.GetComponent<TER.Items.ThrowableBomb>();
            if (throwableBomb == null)
                throwableBomb = thrown.GetComponentInChildren<TER.Items.ThrowableBomb>(true);

            if (throwableBomb != null)
            {
                throwableBomb.SetThrower(gameObject);
                if (item is TER.Items.BombItemDefinition bombDef)
                {
                    throwableBomb.ConfigureStats(bombDef.explosionDamage, bombDef.explosionRadius);
                }
                throwableBomb.ArmBomb();
                if (cookedRemainingFuse > 0f)
                {
                    throwableBomb.StartCookedCountdown(cookedRemainingFuse);
                }
                if (pickup != null)
                {
                    pickup.enabled = false;
                }
            }

            return thrown;
        }

        static void AttachDisabledDealer(GameObject thrown)
        {
            DamageDealer[] dealers = thrown.GetComponentsInChildren<DamageDealer>(true);
            for (int i = 0; i < dealers.Length; i++)
            {
                if (dealers[i] != null)
                {
                    // OnTriggerEnter still fires on disabled MonoBehaviours in Unity, so also disable trigger damage explicitly.
                    dealers[i].damageOnTriggerEnter = false;
                    dealers[i].enabled = false;
                }
            }

            DamageDealer dealer = thrown.GetComponent<DamageDealer>();
            if (dealer == null)
                dealer = thrown.AddComponent<DamageDealer>();
            dealer.damageOnTriggerEnter = false;
            dealer.enabled = false;
            dealer.weaponData = null;
        }

        public void DestroyThrown(int throwId)
        {
            if (!thrownCopies.TryGetValue(throwId, out GameObject thrown))
                return;

            thrownCopies.Remove(throwId);
            if (thrown != null)
                Destroy(thrown);
        }

        static void PlayImpact(WeaponItemDefinition weapon, Vector3 point)
        {
            if (weapon == null)
                return;

            if (weapon.impactSound != null && AudioManager.Instance != null)
                AudioManager.Instance.PlaySFX_3D(weapon.impactSound, point, 1f, AudioType.SFX);

            if (weapon.disappearVfxPrefab != null)
            {
                GameObject vfx = Instantiate(weapon.disappearVfxPrefab, point, Quaternion.identity);
                Destroy(vfx, Mathf.Max(0.1f, weapon.disappearVfxLifetime));
            }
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
