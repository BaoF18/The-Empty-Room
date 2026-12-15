using UnityEngine;

namespace TER.TDKHOA.Items
{
    /// <summary>
    /// Handles full-charge throw feedback using Inspector-assigned VFX prefabs and audio clips:
    /// - One-shot burst VFX prefab and looping aura VFX prefab at the held item when reaching 100%
    /// - Optional ready / release audio cues
    /// - Subtle drift-free hand tremor while holding at 100%
    /// - Brief camera release micro-kick and optional projectile trail prefab on full-charge throws
    /// </summary>
    [DisallowMultipleComponent]
    public class ThrowChargeFeedback : MonoBehaviour
    {
        [Header("VFX Prefabs (Assign in Inspector)")]
        [Tooltip("One-shot burst VFX prefab spawned at the held item when charge reaches 100%.")]
        [SerializeField] private GameObject fullChargeBurstPrefab;
        [Tooltip("Looping VFX prefab attached to the held item while holding at 100%.")]
        [SerializeField] private GameObject fullChargeLoopPrefab;
        [Tooltip("Trail VFX prefab attached to projectiles thrown at 100% charge.")]
        [SerializeField] private GameObject fullChargeTrailPrefab;
        [SerializeField, Min(0.1f)] private float burstDestroyDelay = 1.5f;
        [SerializeField, Min(0.1f)] private float trailDestroyDelay = 3.0f;

        [Header("Audio (Optional)")]
        [Tooltip("Optional sound played once when throw charge reaches 100%.")]
        [SerializeField] private AudioClip fullChargeReadyClip;
        [Tooltip("Optional whoosh sound played when releasing a 100% charged throw.")]
        [SerializeField] private AudioClip fullChargeReleaseClip;
        [SerializeField, Range(0f, 1f)] private float sfxVolume = 0.7f;

        [Header("Hand Tremor (Full Charge)")]
        [SerializeField] private bool enableHandTremor = true;
        [SerializeField, Min(0f)] private float tremorAmplitude = 0.0045f;
        [SerializeField, Min(1f)] private float tremorFrequency = 42f;

        [Header("Release Camera Kick")]
        [SerializeField] private bool enableReleaseCameraKick = true;
        [SerializeField, Range(0f, 0.5f)] private float releaseCameraKickIntensity = 0.16f;

        private GameObject activeLoopInstance;
        private Transform tremorTarget;
        private Vector3 lastTremorOffset;
        private float tremorTime;

        private void OnDisable()
        {
            OnChargeEnded();
        }

        private void OnDestroy()
        {
            OnChargeEnded();
        }

        /// <summary>
        /// Fires once on the frame throw charge reaches 100%.
        /// </summary>
        public void OnFullChargeReached(HeldItemController heldItems)
        {
            Transform anchor = ResolveVfxAnchor(heldItems);

            if (fullChargeBurstPrefab != null)
            {
                Vector3 pos = anchor != null ? anchor.position : transform.position + transform.forward * 0.5f;
                GameObject burst = Instantiate(fullChargeBurstPrefab, pos, Quaternion.identity, anchor);
                Destroy(burst, burstDestroyDelay);
            }

            if (fullChargeLoopPrefab != null && anchor != null)
            {
                if (activeLoopInstance != null)
                    Destroy(activeLoopInstance);

                activeLoopInstance = Instantiate(fullChargeLoopPrefab, anchor, false);
                activeLoopInstance.transform.localPosition = Vector3.zero;
                activeLoopInstance.transform.localRotation = Quaternion.identity;
            }

            PlayOneShotClip(fullChargeReadyClip);
            tremorTime = 0f;
        }

        /// <summary>
        /// Called each frame while holding at 100% charge to maintain subtle hand tremor.
        /// </summary>
        public void UpdateFullCharge(HeldItemController heldItems)
        {
            if (!enableHandTremor || tremorAmplitude <= 0f)
                return;

            GameObject heldObj = heldItems != null ? heldItems.HeldObject : null;
            if (heldObj == null || !heldObj.activeInHierarchy)
            {
                RestoreHandTremor();
                return;
            }

            Transform target = heldObj.transform;
            if (tremorTarget != target)
            {
                RestoreHandTremor();
                tremorTarget = target;
            }

            // Subtract previous frame's offset before applying the new one so localPosition never drifts.
            tremorTarget.localPosition -= lastTremorOffset;

            tremorTime += Time.deltaTime * tremorFrequency;
            float ox = (Mathf.PerlinNoise(11.3f, tremorTime) * 2f - 1f) * tremorAmplitude;
            float oy = (Mathf.PerlinNoise(27.7f, tremorTime) * 2f - 1f) * tremorAmplitude;
            float oz = (Mathf.PerlinNoise(43.1f, tremorTime) * 2f - 1f) * (tremorAmplitude * 0.5f);

            lastTremorOffset = new Vector3(ox, oy, oz);
            tremorTarget.localPosition += lastTremorOffset;
        }

        /// <summary>
        /// Stops looping full-charge VFX and restores hand tremor cleanly on cancel or release.
        /// </summary>
        public void OnChargeEnded()
        {
            RestoreHandTremor();

            if (activeLoopInstance != null)
            {
                Destroy(activeLoopInstance);
                activeLoopInstance = null;
            }
        }

        /// <summary>
        /// Triggers release feedback (camera micro-kick, release audio, and optional projectile trail prefab)
        /// when throwing an item at 100% charge.
        /// </summary>
        public void OnFullChargeReleased(GameObject thrownProjectile)
        {
            PlayOneShotClip(fullChargeReleaseClip);

            if (enableReleaseCameraKick && releaseCameraKickIntensity > 0f)
            {
                TER.PlayerSystems.CameraShakeController.Instance?.PlayThrowReleaseKick(releaseCameraKickIntensity);
            }

            if (thrownProjectile != null && fullChargeTrailPrefab != null)
            {
                Rigidbody body = thrownProjectile.GetComponentInChildren<Rigidbody>(true);
                Transform target = body != null ? body.transform : thrownProjectile.transform;
                GameObject trailObj = Instantiate(fullChargeTrailPrefab, target, false);
                trailObj.transform.localPosition = Vector3.zero;
                Destroy(trailObj, trailDestroyDelay);
            }
        }

        private void RestoreHandTremor()
        {
            if (tremorTarget != null && lastTremorOffset.sqrMagnitude > 0f)
            {
                tremorTarget.localPosition -= lastTremorOffset;
            }

            lastTremorOffset = Vector3.zero;
            tremorTarget = null;
        }

        private Transform ResolveVfxAnchor(HeldItemController heldItems)
        {
            if (heldItems != null)
            {
                if (heldItems.HeldObject != null && heldItems.HeldObject.activeInHierarchy)
                    return heldItems.HeldObject.transform;
                if (heldItems.HoldPoint != null)
                    return heldItems.HoldPoint;
            }

            return transform;
        }

        private void PlayOneShotClip(AudioClip clip)
        {
            if (clip == null || sfxVolume <= 0f)
                return;

            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySFX_3D(clip, transform.position, sfxVolume, AudioType.SFX);
            }
            else
            {
                AudioSource.PlayClipAtPoint(clip, transform.position, sfxVolume);
            }
        }
    }
}
