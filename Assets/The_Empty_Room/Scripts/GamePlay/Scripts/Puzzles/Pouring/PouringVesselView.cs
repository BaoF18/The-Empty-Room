using System.Collections;
using TER.Interaction;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Puzzles.Pouring
{
    public class PouringVesselView : MonoBehaviour
    {
        [SerializeField] private PouringPuzzleDefinition definition;
        [SerializeField] private string vesselId;
        [SerializeField] private Transform waterFill;
        [SerializeField] private float fillMaxHeight = 1f;
        [SerializeField] private Vector3 labelOffset = new Vector3(0f, 0.25f, 0f);
        [SerializeField] private bool alignAboveObject = true;
        [SerializeField] private float labelTopPadding = 0.25f;
        [SerializeField] private float labelWorldScale = 0.0045f;
        [SerializeField] private bool faceCamera = true;

        [Header("Water Effects")]
        [SerializeField] private float fillDuration = 0.38f;
        [SerializeField] private float wobbleAmplitude = 0.045f;
        [SerializeField] private ParticleSystem splashEffect;

        private PouringPuzzleHub hub;
        private Text titleText;
        private Text amountText;
        private Transform labelRoot;
        private Camera cachedCamera;

        private bool hasInitializedFill;
        private int lastAmount = -1;
        private Vector3 baseWaterScale = Vector3.one;
        private Coroutine fillCoroutine;
        private Coroutine streamCoroutine;
        private ParticleSystem runtimeSplash;
        private LineRenderer runtimeStream;
        private Material runtimeEffectMaterial;

        public string VesselId => vesselId;

        public PouringPuzzleDefinition Definition
        {
            get => definition;
            set => definition = value;
        }

        public void Bind(PouringPuzzleDefinition puzzle, string id, Transform fill)
        {
            definition = puzzle;
            vesselId = id;
            waterFill = fill;
            EnsureLabel();
            TryRegister();
        }

        private void Awake()
        {
            EnsureLabel();
            CacheBaseWaterScale();
        }

        private void OnEnable()
        {
            TryRegister();
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            fillCoroutine = null;
            streamCoroutine = null;
            if (runtimeStream != null)
                runtimeStream.enabled = false;

            PouringPuzzleSession session = GetSession();
            session?.Unregister(this);
        }

        private void OnDestroy()
        {
            if (runtimeEffectMaterial != null)
                Destroy(runtimeEffectMaterial);
        }

        private void LateUpdate()
        {
            if (labelRoot == null)
                return;

            if (alignAboveObject)
                UpdateLabelTransform();

            if (!faceCamera)
                return;

            if (cachedCamera == null)
                cachedCamera = Camera.main;

            if (cachedCamera == null)
                return;

            labelRoot.rotation = Quaternion.LookRotation(
                labelRoot.position - cachedCamera.transform.position,
                Vector3.up);
        }

        public void Refresh(PouringPuzzleSession session)
        {
            if (session == null || definition == null)
                return;

            int capacity = definition.GetCapacity(vesselId);
            int amount = session.GetAmount(vesselId);

            bool changed = hasInitializedFill && amount != lastAmount;
            lastAmount = amount;

            RefreshFill(capacity, amount, animate: changed && gameObject.activeInHierarchy);
            RefreshLabel(capacity, amount);
            hasInitializedFill = true;
        }

        public void PlayReceiveEffect(PouringVesselView fromView)
        {
            if (!gameObject.activeInHierarchy)
                return;

            PlaySplashBurst();

            if (fromView != null && fromView != this)
            {
                if (streamCoroutine != null)
                    StopCoroutine(streamCoroutine);

                streamCoroutine = StartCoroutine(AnimatePourStream(fromView));
            }
        }

        private void CacheBaseWaterScale()
        {
            if (waterFill != null)
                baseWaterScale = waterFill.localScale;
        }

        private void RefreshFill(int capacity, int amount, bool animate)
        {
            if (waterFill == null)
                return;

            if (!hasInitializedFill)
                CacheBaseWaterScale();

            float normalized = capacity <= 0 ? 0f : amount / (float)capacity;
            float targetHeight = Mathf.Max(0.02f, fillMaxHeight * Mathf.Clamp01(normalized));

            if (!animate || fillDuration <= 0.01f)
            {
                if (fillCoroutine != null)
                {
                    StopCoroutine(fillCoroutine);
                    fillCoroutine = null;
                }

                ApplyWaterHeight(targetHeight, 1f);
                return;
            }

            if (fillCoroutine != null)
                StopCoroutine(fillCoroutine);

            fillCoroutine = StartCoroutine(AnimateWaterHeight(targetHeight));
        }

        private IEnumerator AnimateWaterHeight(float targetHeight)
        {
            float startHeight = waterFill.localScale.y;
            float elapsed = 0f;
            float duration = Mathf.Max(0.05f, fillDuration);

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                float height = Mathf.Lerp(startHeight, targetHeight, eased);

                // Subtle damped horizontal ripple while liquid settles
                float wobble = 1f + Mathf.Sin(t * Mathf.PI * 5f) * wobbleAmplitude * (1f - t);
                ApplyWaterHeight(height, wobble);
                yield return null;
            }

            ApplyWaterHeight(targetHeight, 1f);
            fillCoroutine = null;
        }

        private void ApplyWaterHeight(float height, float xzMultiplier)
        {
            if (waterFill == null)
                return;

            Vector3 scale = baseWaterScale;
            scale.x *= xzMultiplier;
            scale.z *= xzMultiplier;
            scale.y = height;
            waterFill.localScale = scale;

            Vector3 local = waterFill.localPosition;
            local.y = height * 0.5f;
            waterFill.localPosition = local;
        }

        private void PlaySplashBurst()
        {
            ParticleSystem ps = splashEffect != null ? splashEffect : EnsureRuntimeSplash();
            if (ps == null)
                return;

            ps.transform.position = GetWaterSurfaceWorldPosition();
            ps.Play();
        }

        private IEnumerator AnimatePourStream(PouringVesselView fromView)
        {
            LineRenderer line = EnsureRuntimeStream();
            if (line == null)
                yield break;

            Vector3 startPos = fromView.GetPourOriginWorldPosition();
            Vector3 endPos = GetWaterSurfaceWorldPosition();
            Vector3 midPos = (startPos + endPos) * 0.5f + Vector3.up * Mathf.Max(0.35f, Vector3.Distance(startPos, endPos) * 0.25f);

            const int segments = 14;
            line.positionCount = segments;
            line.enabled = true;

            float duration = Mathf.Max(0.15f, fillDuration * 0.85f);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / duration);
                endPos = GetWaterSurfaceWorldPosition();

                for (int i = 0; i < segments; i++)
                {
                    float s = i / (float)(segments - 1);
                    float u = 1f - s;
                    Vector3 point = u * u * startPos + 2f * u * s * midPos + s * s * endPos;
                    line.SetPosition(i, point);
                }

                float width = 0.045f * Mathf.Sin(progress * Mathf.PI);
                line.startWidth = width;
                line.endWidth = width * 0.65f;
                yield return null;
            }

            line.enabled = false;
            streamCoroutine = null;
        }

        private Vector3 GetWaterSurfaceWorldPosition()
        {
            if (waterFill == null)
                return transform.position + Vector3.up * 0.5f;

            Vector3 localTop = waterFill.localPosition + Vector3.up * (waterFill.localScale.y * 0.5f);
            return waterFill.parent != null ? waterFill.parent.TransformPoint(localTop) : waterFill.position;
        }

        private Vector3 GetPourOriginWorldPosition()
        {
            if (waterFill == null)
                return transform.position + Vector3.up * fillMaxHeight;

            Vector3 localOrigin = new Vector3(
                waterFill.localPosition.x,
                Mathf.Max(waterFill.localScale.y, fillMaxHeight * 0.85f),
                waterFill.localPosition.z);
            return waterFill.parent != null ? waterFill.parent.TransformPoint(localOrigin) : waterFill.position;
        }

        private ParticleSystem EnsureRuntimeSplash()
        {
            if (runtimeSplash != null)
                return runtimeSplash;

            GameObject go = new GameObject("WaterSplashVFX");
            go.transform.SetParent(transform, false);

            runtimeSplash = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = runtimeSplash.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.45f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.42f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.gravityModifier = 0.85f;
            main.startColor = ResolveWaterColor();
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = runtimeSplash.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });

            ParticleSystem.ShapeModule shape = runtimeSplash.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = 0.12f;

            ParticleSystemRenderer psRenderer = go.GetComponent<ParticleSystemRenderer>();
            psRenderer.material = GetOrCreateEffectMaterial();

            return runtimeSplash;
        }

        private LineRenderer EnsureRuntimeStream()
        {
            if (runtimeStream != null)
                return runtimeStream;

            GameObject go = new GameObject("WaterPourStream");
            go.transform.SetParent(transform, false);

            runtimeStream = go.AddComponent<LineRenderer>();
            runtimeStream.useWorldSpace = true;
            runtimeStream.numCapVertices = 4;
            runtimeStream.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            runtimeStream.receiveShadows = false;
            runtimeStream.material = GetOrCreateEffectMaterial();

            Color waterColor = ResolveWaterColor();
            runtimeStream.startColor = waterColor;
            runtimeStream.endColor = new Color(waterColor.r, waterColor.g, waterColor.b, 0.55f);
            runtimeStream.enabled = false;

            return runtimeStream;
        }

        private Material GetOrCreateEffectMaterial()
        {
            if (runtimeEffectMaterial != null)
                return runtimeEffectMaterial;

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
                shader = Shader.Find("Unlit/Color");

            runtimeEffectMaterial = new Material(shader);
            runtimeEffectMaterial.color = ResolveWaterColor();
            return runtimeEffectMaterial;
        }

        private Color ResolveWaterColor()
        {
            if (waterFill != null)
            {
                Renderer r = waterFill.GetComponentInChildren<Renderer>();
                if (r != null && r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Color"))
                {
                    Color c = r.sharedMaterial.color;
                    c.a = 0.85f;
                    return c;
                }
            }

            return new Color(0.28f, 0.72f, 0.96f, 0.85f);
        }

        private void RefreshLabel(int capacity, int amount)
        {
            EnsureLabel();
            if (titleText == null || amountText == null)
                return;

            string name = definition.GetDisplayName(vesselId);
            titleText.text = $"{name}  ·  {capacity}L";
            amountText.text = $"{amount} / {capacity} lít";
            amountText.color = amount > 0
                ? new Color(0.62f, 0.91f, 1f)
                : new Color(0.75f, 0.78f, 0.82f);
        }

        private void EnsureLabel()
        {
            if (titleText != null)
                return;

            GameObject pivot = new GameObject("VesselLabel");
            pivot.transform.SetParent(transform, false);
            labelRoot = pivot.transform;
            UpdateLabelTransform();

            GameObject canvasObject = new GameObject("Canvas");
            canvasObject.transform.SetParent(pivot.transform, false);
            canvasObject.transform.localScale = Vector3.one * Mathf.Max(0.001f, labelWorldScale);

            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 20;

            RectTransform canvasRect = canvas.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(260f, 84f);

            Image background = canvasObject.AddComponent<Image>();
            background.color = new Color(0.05f, 0.08f, 0.12f, 0.82f);
            background.raycastTarget = false;

            Outline border = canvasObject.AddComponent<Outline>();
            border.effectColor = new Color(0.35f, 0.75f, 0.95f, 0.55f);
            border.effectDistance = new Vector2(2f, -2f);

            titleText = OverlayCanvas.CreateText(
                canvasObject.transform,
                "Title",
                26,
                TextAnchor.MiddleCenter);
            titleText.fontStyle = FontStyle.Bold;
            titleText.color = Color.white;
            SetRect(titleText.rectTransform, 0.06f, 0.50f, 0.94f, 0.94f);

            amountText = OverlayCanvas.CreateText(
                canvasObject.transform,
                "Amount",
                24,
                TextAnchor.MiddleCenter);
            amountText.color = new Color(0.62f, 0.91f, 1f);
            SetRect(amountText.rectTransform, 0.06f, 0.08f, 0.94f, 0.52f);
        }

        private void UpdateLabelTransform()
        {
            if (labelRoot == null)
                return;

            // Compensate for full hierarchy lossyScale (including negative FBX scales)
            Vector3 parentLossyScale = transform.lossyScale;
            labelRoot.localScale = new Vector3(
                SafeInverse(parentLossyScale.x),
                SafeInverse(parentLossyScale.y),
                SafeInverse(parentLossyScale.z));

            if (alignAboveObject)
            {
                labelRoot.position = GetLabelAnchorWorldPosition();
            }
            else
            {
                labelRoot.localPosition = labelOffset;
            }
        }

        private Vector3 GetLabelAnchorWorldPosition()
        {
            if (TryGetVesselBounds(out Bounds bounds))
            {
                return new Vector3(bounds.center.x, bounds.max.y + labelTopPadding, bounds.center.z);
            }

            return transform.position + Vector3.up * labelTopPadding;
        }

        private bool TryGetVesselBounds(out Bounds combinedBounds)
        {
            combinedBounds = default;
            bool hasBounds = false;

            Renderer[] renderers = GetComponentsInChildren<Renderer>(includeInactive: false);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer)
                    continue;

                if (labelRoot != null && r.transform.IsChildOf(labelRoot))
                    continue;

                if (!hasBounds)
                {
                    combinedBounds = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    combinedBounds.Encapsulate(r.bounds);
                }
            }

            if (hasBounds)
                return true;

            Collider[] colliders = GetComponentsInChildren<Collider>(includeInactive: false);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider c = colliders[i];
                if (c == null)
                    continue;

                if (!hasBounds)
                {
                    combinedBounds = c.bounds;
                    hasBounds = true;
                }
                else
                {
                    combinedBounds.Encapsulate(c.bounds);
                }
            }

            return hasBounds;
        }

        private static void SetRect(RectTransform rect, float xMin, float yMin, float xMax, float yMax)
        {
            rect.anchorMin = new Vector2(xMin, yMin);
            rect.anchorMax = new Vector2(xMax, yMax);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static float SafeInverse(float value)
        {
            return Mathf.Abs(value) < 0.0001f ? 1f : 1f / value;
        }

        private void TryRegister()
        {
            PouringPuzzleSession session = GetSession();
            session?.Register(this);
        }

        private PouringPuzzleSession GetSession()
        {
            if (definition == null)
                return null;

            if (hub == null)
                hub = FindFirstObjectByType<PouringPuzzleHub>();

            return hub != null ? hub.GetOrCreate(definition) : null;
        }
    }
}
