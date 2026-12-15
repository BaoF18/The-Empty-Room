using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using TER.Player.Core;
using TER.TDKHOA.Items;

namespace TER.Items
{
    /// <summary>
    /// Quản lý cơ chế KÍCH HOẠT (ARM) quả bom khi đang cầm trên tay (bấm E để kích hoạt, click chuột trái để ném).
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerBombHandler : MonoBehaviour
    {
        [Header("Cooking Settings")]
        [Tooltip("Total fuse duration (seconds) counted from the moment Right-Click arms the bomb in hand.")]
        [SerializeField, Min(0.5f)] private float cookedFuseDuration = 5.0f;

        private TER.TDKHOA.Items.Inventory inventory;
        private HeldItemController heldController;
        private HealthComponent healthComponent;

        private Coroutine armCountdownRoutine;
        private bool isBombArmed = false;
        private float cookElapsed = 0f;
        private BombItemDefinition activeBombDef;

        public bool IsBombArmed => isBombArmed;
        public float RemainingCookTime => isBombArmed ? Mathf.Max(0.05f, cookedFuseDuration - cookElapsed) : -1f;

        private void Awake()
        {
            inventory = GetComponent<TER.TDKHOA.Items.Inventory>();
            heldController = GetComponent<HeldItemController>();
            healthComponent = GetComponent<HealthComponent>();
        }

        private void OnDisable()
        {
            CancelBombArming();
        }

        /// <summary>
        /// Kích hoạt ngòi nổ quả bom trên tay khi người chơi bấm E (chứ không ném).
        /// </summary>
        public void ActivateHeldBomb(BombItemDefinition bombDef)
        {
            if (isBombArmed)
                return; // Đã kích hoạt ngòi nổ rồi, không kích hoạt lặp lại

            isBombArmed = true;
            activeBombDef = bombDef;

            if (armCountdownRoutine != null)
                StopCoroutine(armCountdownRoutine);

            armCountdownRoutine = StartCoroutine(BombCookingRoutine(bombDef));
        }

        /// <summary>
        /// Called when the player throws an item with Left-Click (ItemThrowController).
        /// Returns remaining fuse seconds (> 0) if this exact bomb was pre-armed via Right-Click,
        /// or -1 if thrown uncooked (fuse will start on ground collision).
        /// </summary>
        public float ConsumeCookedFuseOnThrow(ItemDefinition thrownItem)
        {
            float remaining = -1f;
            if (isBombArmed && activeBombDef != null && thrownItem == activeBombDef)
            {
                remaining = Mathf.Max(0.05f, cookedFuseDuration - cookElapsed);
            }

            CancelBombArming();
            return remaining;
        }

        /// <summary>
        /// Gọi khi người chơi ném quả bom đi bằng Click Chuột Trái (ItemThrowController).
        /// </summary>
        public void OnBombThrown()
        {
            CancelBombArming();
        }

        /// <summary>
        /// Hủy trạng thái kích hoạt (khi đổi vũ khí, cất đồ vào túi hoặc đã ném).
        /// </summary>
        public void CancelBombArming()
        {
            if (armCountdownRoutine != null)
            {
                StopCoroutine(armCountdownRoutine);
                armCountdownRoutine = null;
            }
            isBombArmed = false;
            cookElapsed = 0f;
            activeBombDef = null;
        }

        private IEnumerator BombCookingRoutine(BombItemDefinition bombDef)
        {
            float totalTime = Mathf.Max(0.5f, cookedFuseDuration);
            cookElapsed = 0f;
            float beepInterval = 0.6f;
            float nextBeepTime = 0f;

            // Lấy Audio & VFX từ prefab bom nếu có
            AudioClip beepClip = null;
            AudioClip explodeClip = null;
            GameObject vfxPrefab = null;

            if (bombDef != null && bombDef.bombPrefab != null)
            {
                var tb = bombDef.bombPrefab.GetComponent<ThrowableBomb>();
                if (tb != null)
                {
                    beepClip = tb.BeepClip;
                    explodeClip = tb.ExplosionClip;
                    vfxPrefab = tb.ExplosionVFXPrefab;
                }
            }

            Debug.Log("<color=yellow>[BOMB]</color> Ngòi nổ đã được kích hoạt! Giữ Chuột Trái để gồng ném trước khi phát nổ!");

            while (cookElapsed < totalTime)
            {
                // Kiểm tra xem người chơi có còn cầm quả bom này trên tay không
                if (inventory == null || inventory.SelectedItem != bombDef)
                {
                    CancelBombArming();
                    yield break;
                }

                float progress = cookElapsed / totalTime;

                if (cookElapsed >= nextBeepTime)
                {
                    PlayHeldFeedback(progress, beepClip);
                    float currentInterval = Mathf.Lerp(beepInterval, 0.12f, progress * progress);
                    nextBeepTime = cookElapsed + currentInterval;
                }

                cookElapsed += Time.deltaTime;
                yield return null;
            }

            // HẾT THỜI GIAN MÀ NGƯỜI CHƠI KHÔNG NÉM: PHÁT NỔ NGAY TRÊN TAY!
            isBombArmed = false;
            cookElapsed = 0f;
            armCountdownRoutine = null;
            GetComponent<ItemThrowController>()?.CancelCharge();
            ExplodeInHands(bombDef, explodeClip, vfxPrefab);
        }

        private void PlayHeldFeedback(float progress, AudioClip beepClip)
        {
            GameObject heldObj = heldController != null ? heldController.HeldObject : null;
            if (heldObj != null)
            {
                AudioSource audio = heldObj.GetComponent<AudioSource>();
                if (audio != null)
                {
                    audio.pitch = Mathf.Lerp(1.0f, 1.8f, progress);
                    if (beepClip != null)
                        audio.PlayOneShot(beepClip);
                    else
                        audio.Play();
                }

                Light light = heldObj.GetComponentInChildren<Light>();
                if (light != null)
                {
                    StartCoroutine(BlinkLight(light));
                }
            }
        }

        private IEnumerator BlinkLight(Light light)
        {
            if (light == null) yield break;
            light.enabled = true;
            yield return new WaitForSeconds(0.04f);
            if (light != null) light.enabled = false;
        }

        private void ExplodeInHands(BombItemDefinition bombDef, AudioClip explodeClip, GameObject vfxPrefab)
        {
            Vector3 explosionPos = transform.position + Vector3.up * 1.2f;

            // 1. Remove the cooked bomb from local inventory immediately.
            if (inventory != null)
            {
                inventory.RemoveSelectedItem(out _);
            }

            // 2. Multiplayer path: delegate AoE damage and VFX/SFX broadcast to the authoritative Server.
            var netSync = GetComponent<TER.Player.Networking.PlayerNetworkSync>();
            if (netSync != null && netSync.IsSpawned)
            {
                string prefabName = bombDef != null && bombDef.bombPrefab != null
                    ? bombDef.bombPrefab.name
                    : string.Empty;
                float damage = bombDef != null ? bombDef.explosionDamage : 60f;
                float radius = bombDef != null ? bombDef.explosionRadius : 5f;

                netSync.RequestDetonateHeldBomb(prefabName, explosionPos, damage, radius);
                return;
            }

            // 3. Singleplayer (Offline) fallback: local VFX, SFX, and AoE damage.
            if (vfxPrefab != null)
            {
                GameObject vfx = Instantiate(vfxPrefab, explosionPos, Quaternion.identity);
                Destroy(vfx, 2.5f);
            }

            if (explodeClip != null)
            {
                AudioSource.PlayClipAtPoint(explodeClip, explosionPos, 1f);
            }

            float offlineRadius = bombDef != null ? bombDef.explosionRadius : 5f;
            float offlineDamage = bombDef != null ? bombDef.explosionDamage : 60f;
            TER.PlayerSystems.CameraShakeController.Instance?.PlayExplosionShake(explosionPos, offlineRadius, offlineDamage);

            if (healthComponent != null && !healthComponent.IsDead)
            {
                healthComponent.TakeDamage(bombDef.explosionDamage);
            }

            Collider[] hits = Physics.OverlapSphere(explosionPos, bombDef.explosionRadius);
            HashSet<HealthComponent> damaged = new HashSet<HealthComponent>();

            foreach (var col in hits)
            {
                HealthComponent hc = col.GetComponentInParent<HealthComponent>();
                if (hc != null && hc != healthComponent && !damaged.Contains(hc))
                {
                    damaged.Add(hc);
                    hc.TakeDamage(bombDef.explosionDamage);
                }
            }
        }
    }
}

