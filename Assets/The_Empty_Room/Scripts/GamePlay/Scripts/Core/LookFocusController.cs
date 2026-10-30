using System.Collections.Generic;
using TER.Interaction;
using TER.Player.Input;
using TER.Story;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Player.Core
{
    /// <summary>
    /// Nhớ các LookFocusZone người chơi đang đứng trong, và đưa điểm nhìn cho camera khi giữ Alt.
    /// </summary>
    public class LookFocusController : MonoBehaviour
    {
        private sealed class Stay
        {
            public int order;
            public readonly HashSet<int> colliders = new HashSet<int>();
        }

        private static readonly List<LookFocusController> active = new List<LookFocusController>();

        private readonly Dictionary<LookFocusZone, Stay> inside = new Dictionary<LookFocusZone, Stay>();
        private readonly List<LookFocusZone> prune = new List<LookFocusZone>();
        private readonly List<LookFocusZone> ranked = new List<LookFocusZone>();

        private PlayerInputReader inputReader;
        private StorySubtitleUI subtitleUi;
        private TER.Player.Networking.PlayerNetworkSync netSync;
        private Text label;
        private Transform view;
        private int nextOrder;

        public static LookFocusController GetOrCreate(GameObject player)
        {
            LookFocusController controller = player.GetComponent<LookFocusController>();
            if (controller == null)
                controller = player.AddComponent<LookFocusController>();
            return controller;
        }

        public static void ForgetZone(LookFocusZone zone)
        {
            for (int i = 0; i < active.Count; i++)
                active[i].Forget(zone);
        }

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();
            subtitleUi = GetComponent<StorySubtitleUI>();
            netSync = GetComponent<TER.Player.Networking.PlayerNetworkSync>();
        }

        private void OnEnable()
        {
            if (!active.Contains(this))
                active.Add(this);
        }

        private void OnDisable()
        {
            active.Remove(this);
            inside.Clear();
            HidePrompt();
        }

        private void Update()
        {
            Prune();

            LookFocusZone zone = Pick();
            if (zone == null)
            {
                HidePrompt();
                return;
            }

            ShowPrompt(zone.Prompt);
        }

        public void Touch(LookFocusZone zone, Collider other)
        {
            if (zone == null || other == null)
                return;

            if (!inside.TryGetValue(zone, out Stay stay))
            {
                stay = new Stay { order = nextOrder++ };
                inside.Add(zone, stay);
            }

            stay.colliders.Add(other.GetInstanceID());
        }

        public void Leave(LookFocusZone zone, Collider other)
        {
            if (zone == null || other == null)
                return;
            if (!inside.TryGetValue(zone, out Stay stay))
                return;

            stay.colliders.Remove(other.GetInstanceID());
            if (stay.colliders.Count == 0)
                inside.Remove(zone);
        }

        public bool TryGetHoldTarget(out Vector3 worldPoint)
        {
            worldPoint = default;
            LookFocusZone zone = Pick();
            if (zone == null)
                return false;

            worldPoint = zone.LookTarget.position;
            return true;
        }

        private void Forget(LookFocusZone zone)
        {
            if (zone == null)
                return;
            inside.Remove(zone);
        }

        private void Prune()
        {
            prune.Clear();
            foreach (KeyValuePair<LookFocusZone, Stay> pair in inside)
            {
                if (pair.Key == null || !pair.Key.isActiveAndEnabled || pair.Value.colliders.Count == 0)
                    prune.Add(pair.Key);
            }

            for (int i = 0; i < prune.Count; i++)
                inside.Remove(prune[i]);
        }

        private LookFocusZone Pick()
        {
            if (!CanOffer())
                return null;

            ranked.Clear();
            foreach (KeyValuePair<LookFocusZone, Stay> pair in inside)
            {
                LookFocusZone zone = pair.Key;
                if (zone == null || !zone.isActiveAndEnabled || pair.Value.colliders.Count == 0)
                    continue;
                if (!CanSee(zone))
                    continue;
                ranked.Add(zone);
            }

            LookFocusZone best = null;
            int bestPriority = int.MinValue;
            int bestOrder = int.MinValue;
            for (int i = 0; i < ranked.Count; i++)
            {
                LookFocusZone zone = ranked[i];
                int order = inside[zone].order;
                if (best != null && (zone.Priority < bestPriority || (zone.Priority == bestPriority && order < bestOrder)))
                    continue;

                best = zone;
                bestPriority = zone.Priority;
                bestOrder = order;
            }

            return best;
        }

        private bool CanOffer()
        {
            if (PlayerInteractionLock.IsBusy || PlayerCameraController.LookLocked)
                return false;
            if (inputReader != null && inputReader.IsSensoryHolding)
                return false;
            if (subtitleUi == null)
                subtitleUi = GetComponent<StorySubtitleUI>();
            if (subtitleUi != null && subtitleUi.IsSequencePlaying)
                return false;

            PlayerCameraController camera = GetComponent<PlayerCameraController>();
            if (camera != null && !camera.enabled)
                return false;

            if (netSync != null && netSync.IsSpawned && !netSync.IsOwner)
                return false;

            return true;
        }

        private bool CanSee(LookFocusZone zone)
        {
            if (!zone.RequireLineOfSight)
                return true;

            Transform origin = View();
            if (origin == null)
                return true;

            Vector3 target = zone.LookTarget.position;
            Vector3 direction = target - origin.position;
            float distance = direction.magnitude;
            if (distance < 0.05f)
                return true;

            if (!Physics.Raycast(
                    origin.position,
                    direction / distance,
                    out RaycastHit hit,
                    distance - 0.02f,
                    zone.OcclusionMask,
                    QueryTriggerInteraction.Ignore))
                return true;

            Transform hitTransform = hit.transform;
            Transform lookTarget = zone.LookTarget;
            if (hitTransform == lookTarget)
                return true;
            if (hitTransform.IsChildOf(lookTarget) || lookTarget.IsChildOf(hitTransform))
                return true;
            if (hitTransform.IsChildOf(zone.transform) || zone.transform.IsChildOf(hitTransform))
                return true;

            return false;
        }

        private Transform View()
        {
            if (view != null)
                return view;

            Camera camera = GetComponentInChildren<Camera>();
            if (camera != null)
                view = camera.transform;
            else if (Camera.main != null)
                view = Camera.main.transform;

            return view;
        }

        private void ShowPrompt(string prompt)
        {
            EnsurePrompt();
            label.text = prompt;
            label.gameObject.SetActive(true);
        }

        private void HidePrompt()
        {
            if (label != null)
                label.gameObject.SetActive(false);
        }

        private void EnsurePrompt()
        {
            if (label != null)
                return;

            Canvas canvas = OverlayCanvas.Create("LookFocusPromptCanvas", 51);
            canvas.transform.SetParent(transform, false);
            label = OverlayCanvas.CreateText(canvas.transform, "LookFocusPrompt", 26, TextAnchor.LowerCenter);

            RectTransform rect = label.rectTransform;
            rect.anchorMin = new Vector2(0.2f, 0.2f);
            rect.anchorMax = new Vector2(0.8f, 0.3f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            label.gameObject.SetActive(false);
        }
    }
}
