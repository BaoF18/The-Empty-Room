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
        [SerializeField] private Vector3 labelOffset = new Vector3(0f, 10f, 0f);
        [SerializeField] private bool faceCamera = true;

        private PouringPuzzleHub hub;
        private Text titleText;
        private Text amountText;
        private Transform labelRoot;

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
        }

        private void OnEnable()
        {
            TryRegister();
        }

        private void OnDisable()
        {
            PouringPuzzleSession session = GetSession();
            session?.Unregister(this);
        }

        private void LateUpdate()
        {
            if (!faceCamera || labelRoot == null)
                return;

            Camera camera = Camera.main;
            if (camera == null)
                return;

            labelRoot.rotation = Quaternion.LookRotation(
                labelRoot.position - camera.transform.position,
                Vector3.up);
        }

        public void Refresh(PouringPuzzleSession session)
        {
            if (session == null || definition == null)
                return;

            int capacity = definition.GetCapacity(vesselId);
            int amount = session.GetAmount(vesselId);

            RefreshFill(capacity, amount);
            RefreshLabel(capacity, amount);
        }

        private void RefreshFill(int capacity, int amount)
        {
            if (waterFill == null)
                return;

            float normalized = capacity <= 0 ? 0f : amount / (float)capacity;

            Vector3 scale = waterFill.localScale;
            scale.y = Mathf.Max(0.02f, fillMaxHeight * Mathf.Clamp01(normalized));
            waterFill.localScale = scale;

            Vector3 local = waterFill.localPosition;
            local.y = scale.y * 0.5f;
            waterFill.localPosition = local;
        }

        private void RefreshLabel(int capacity, int amount)
        {
            EnsureLabel();
            if (titleText == null || amountText == null)
                return;

            string name = definition.GetDisplayName(vesselId);
            titleText.text = $"{name}  ·  {capacity} lít";
            amountText.text = $"Hiện tại: {amount} / {capacity} lít";
        }

        private void EnsureLabel()
        {
            if (titleText != null)
                return;

            GameObject pivot = new GameObject("VesselLabel");
            pivot.transform.SetParent(transform, false);
            pivot.transform.localPosition = labelOffset;
            Vector3 parentScale = transform.localScale;
            pivot.transform.localScale = new Vector3(
                SafeInverse(parentScale.x),
                SafeInverse(parentScale.y),
                SafeInverse(parentScale.z));
            labelRoot = pivot.transform;

            GameObject canvasObject = new GameObject("Canvas");
            canvasObject.transform.SetParent(pivot.transform, false);
            canvasObject.transform.localScale = Vector3.one * 0.008f;

            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 20;

            RectTransform canvasRect = canvas.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(280f, 90f);

            Image background = canvasObject.AddComponent<Image>();
            background.color = new Color(0f, 0f, 0f, 0.72f);
            background.raycastTarget = false;

            titleText = OverlayCanvas.CreateText(
                canvasObject.transform,
                "Title",
                28,
                TextAnchor.UpperCenter);
            SetRect(titleText.rectTransform, 0.04f, 0.48f, 0.96f, 0.96f);

            amountText = OverlayCanvas.CreateText(
                canvasObject.transform,
                "Amount",
                26,
                TextAnchor.LowerCenter);
            amountText.color = new Color(0.85f, 0.95f, 1f);
            SetRect(amountText.rectTransform, 0.04f, 0.06f, 0.96f, 0.52f);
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
