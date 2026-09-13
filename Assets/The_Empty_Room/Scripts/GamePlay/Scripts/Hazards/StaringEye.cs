using TER.Flags;
using TER.Flashlight;
using TER.Story;
using UnityEngine;
using UnityEngine.Events;

namespace TER.Hazards
{
    public class StaringEye : MonoBehaviour
    {
        [Header("Timing")]
        [SerializeField] private float attackDelay = 4f;
        [SerializeField] private float repressDuration = 2.2f;
        [SerializeField] private float spawnGrace = 0.6f;

        [Header("Detection")]
        [SerializeField] private Transform lookTarget;
        [SerializeField] private LayerMask occluders = ~0;
        [SerializeField] private float checkInterval = 0.08f;

        [Header("Outcome")]
        [SerializeField] private string repressedFlag = "staring_eye_gone";
        [SerializeField] private string failedFlag = "staring_eye_failed";
        [SerializeField] private bool disableOnRepress = true;
        [SerializeField] private float repressHideDelay = 0.8f;
        [SerializeField] private string appearHint = "Soi đèn pin vào mắt.";
        [SerializeField] private UnityEvent onAppeared;
        [SerializeField] private UnityEvent onRepressed;
        [SerializeField] private UnityEvent onAttacked;

        [Header("Optional Animator")]
        [SerializeField] private Animator animator;
        [SerializeField] private string repressTrigger = "Close";
        [SerializeField] private string attackTrigger = "Attack";

        private float darkTime;
        private float litTime;
        private float nextCheck;
        private bool lit;
        private bool resolved;
        private bool hinted;

        public bool IsResolved => resolved;
        public bool IsLit => lit;

        private void Awake()
        {
            if (lookTarget == null)
                lookTarget = transform;
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
        }

        private void OnEnable()
        {
            darkTime = -spawnGrace;
            litTime = 0f;
            resolved = false;
            hinted = false;
            onAppeared?.Invoke();
        }

        private void Update()
        {
            if (resolved)
                return;

            if (Time.time >= nextCheck)
            {
                nextCheck = Time.time + checkInterval;
                lit = IsBeingLit();
            }

            if (lit)
            {
                litTime += Time.deltaTime;
                darkTime = 0f;
                if (litTime >= repressDuration)
                    Resolve(repressed: true);
                return;
            }

            litTime = 0f;
            darkTime += Time.deltaTime;
            TryHint();
            if (darkTime >= attackDelay)
                Resolve(repressed: false);
        }

        private bool IsBeingLit()
        {
            FlashlightController light = FlashlightController.Local;
            if (light == null)
                return false;

            return light.IsIlluminating(lookTarget.position, transform, occluders);
        }

        private void TryHint()
        {
            if (hinted || string.IsNullOrWhiteSpace(appearHint))
                return;

            hinted = true;
            FlashlightController light = FlashlightController.Local;
            if (light == null)
                return;

            StoryFeedback.Notify(
                new TER.Interaction.InteractionContext(
                    light.gameObject,
                    light.GetComponent<TER.Items.Inventory>(),
                    light.GetComponent<GameFlagStore>()),
                appearHint);
        }

        private void Resolve(bool repressed)
        {
            if (resolved)
                return;

            resolved = true;
            GameFlagStore flags = FlashlightController.Local != null
                ? FlashlightController.Local.GetComponent<GameFlagStore>()
                : FindFirstObjectByType<GameFlagStore>();

            if (repressed)
            {
                PlayTrigger(repressTrigger);
                if (!string.IsNullOrEmpty(repressedFlag))
                    flags?.Set(repressedFlag);
                onRepressed?.Invoke();
                if (disableOnRepress)
                {
                    if (repressHideDelay <= 0f)
                        gameObject.SetActive(false);
                    else
                        Invoke(nameof(Hide), repressHideDelay);
                }
                return;
            }

            PlayTrigger(attackTrigger);
            if (!string.IsNullOrEmpty(failedFlag))
                flags?.Set(failedFlag);
            onAttacked?.Invoke();
        }

        private void Hide()
        {
            gameObject.SetActive(false);
        }

        private void PlayTrigger(string trigger)
        {
            if (animator == null || string.IsNullOrEmpty(trigger))
                return;

            animator.SetTrigger(trigger);
        }
    }
}
