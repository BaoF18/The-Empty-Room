using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace TER.UI
{
    /// <summary>
    /// Full-screen green flash VFX triggered when the local player successfully heals.
    /// Strict IsLocalPlayerOwner guard prevents teammates' heals from flashing the local screen.
    /// Supports both Inspector-assigned Image overlays and an automatic local ScreenSpaceOverlay fallback.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerHealFlashUI : MonoBehaviour
    {
        [Header("References (Auto-Resolved If Empty)")]
        [SerializeField] private HealthComponent healthComponent;
        [SerializeField] private Image greenFlashImage;

        [Header("Flash Settings")]
        [SerializeField] private Color flashColor = new Color(0.18f, 0.92f, 0.42f, 1f);
        [Range(0.05f, 1f)]
        [SerializeField] private float peakAlpha = 0.30f;
        [SerializeField] private float fadeDuration = 0.50f;

        [Header("Fallback Canvas")]
        [SerializeField] private bool createDefaultIfUnassigned = true;
        [SerializeField] private int canvasSortingOrder = 52;

        private Coroutine flashRoutine;
        private GameObject runtimeCanvasRoot;
        private bool isSubscribed;

        private void Awake()
        {
            ResolveHealthComponent();

            if (greenFlashImage != null)
            {
                greenFlashImage.raycastTarget = false;
                SetAlpha(0f);
                greenFlashImage.enabled = false;
            }
        }

        private void Start()
        {
            if (!IsLocalPlayerOwner())
            {
                enabled = false;
                return;
            }

            Subscribe();
        }

        private void OnEnable()
        {
            if (IsLocalPlayerOwner())
                Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
            StopAndHide();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            if (runtimeCanvasRoot != null)
                Destroy(runtimeCanvasRoot);
        }

        /// <summary>
        /// Ensures event subscription is active immediately (useful when added dynamically at runtime).
        /// </summary>
        public void EnsureReadyForLocalOwner()
        {
            if (!IsLocalPlayerOwner())
                return;

            ResolveHealthComponent();
            Subscribe();
        }

        /// <summary>
        /// Flashes a translucent green full-screen overlay (default alpha ~0.3) and smoothly fades out (~0.5s).
        /// Repeated triggers reset alpha and timer seamlessly without overlapping coroutines.
        /// </summary>
        public void TriggerHealFlash()
        {
            if (!isActiveAndEnabled || !IsLocalPlayerOwner())
                return;

            EnsureFlashImage();
            if (greenFlashImage == null)
                return;

            if (runtimeCanvasRoot != null && !runtimeCanvasRoot.activeSelf)
                runtimeCanvasRoot.SetActive(true);

            if (flashRoutine != null)
                StopCoroutine(flashRoutine);

            flashRoutine = StartCoroutine(FlashFadeRoutine());
        }

        private void HandleHealFeedback(float healedAmount)
        {
            if (healedAmount > 0f)
                TriggerHealFlash();
        }

        private IEnumerator FlashFadeRoutine()
        {
            greenFlashImage.enabled = true;
            SetAlpha(peakAlpha);

            float elapsed = 0f;
            float duration = Mathf.Max(0.05f, fadeDuration);

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                // Smooth ease-out curve for crisp visual feedback.
                float alpha = peakAlpha * (1f - t) * (1f - t);
                SetAlpha(alpha);
                yield return null;
            }

            SetAlpha(0f);
            greenFlashImage.enabled = false;
            flashRoutine = null;
        }

        private void SetAlpha(float a)
        {
            if (greenFlashImage == null) return;
            greenFlashImage.color = new Color(flashColor.r, flashColor.g, flashColor.b, a);
        }

        private void StopAndHide()
        {
            if (flashRoutine != null)
            {
                StopCoroutine(flashRoutine);
                flashRoutine = null;
            }

            if (greenFlashImage != null)
            {
                SetAlpha(0f);
                greenFlashImage.enabled = false;
            }
        }

        private void ResolveHealthComponent()
        {
            if (healthComponent == null)
                healthComponent = GetComponent<HealthComponent>() ?? GetComponentInParent<HealthComponent>();
        }

        private void Subscribe()
        {
            ResolveHealthComponent();
            if (isSubscribed || healthComponent == null) return;

            healthComponent.OnHealFeedback += HandleHealFeedback;
            isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!isSubscribed || healthComponent == null) return;

            healthComponent.OnHealFeedback -= HandleHealFeedback;
            isSubscribed = false;
        }

        private bool IsLocalPlayerOwner()
        {
            bool isMultiplayer = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            if (!isMultiplayer) return true;

            NetworkObject netObj = GetComponent<NetworkObject>() ?? GetComponentInParent<NetworkObject>();
            return netObj == null || netObj.IsOwner;
        }

        private void EnsureFlashImage()
        {
            if (greenFlashImage != null || !createDefaultIfUnassigned)
                return;

            GameObject canvasGo = new GameObject("PlayerHealFlash_Canvas");
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0)
                canvasGo.layer = uiLayer;
            canvasGo.transform.SetParent(transform, false);

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = canvasSortingOrder;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            GameObject imgGo = new GameObject("GreenFlashOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            imgGo.layer = canvasGo.layer;
            RectTransform rect = imgGo.GetComponent<RectTransform>();
            rect.SetParent(canvasGo.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            greenFlashImage = imgGo.GetComponent<Image>();
            greenFlashImage.raycastTarget = false;
            greenFlashImage.enabled = false;
            SetAlpha(0f);

            runtimeCanvasRoot = canvasGo;
        }
    }
}

