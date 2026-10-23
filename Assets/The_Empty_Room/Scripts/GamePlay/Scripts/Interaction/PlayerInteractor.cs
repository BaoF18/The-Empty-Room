using System;
using TER.Flags;
using TER.Items;
using TER.Player.Core;
using TER.Player.Input;
using TER.Story;
using UnityEngine;

namespace TER.Interaction
{
    public class PlayerInteractor : MonoBehaviour
    {
        [SerializeField] private float range = 3f;
        [SerializeField] private LayerMask hitMask = ~0;
        [SerializeField] private Transform view;

        private PlayerInputReader inputReader;
        private Inventory inventory;
        private GameFlagStore flags;
        private InteractionPromptUI promptUi;
        private LootGlanceUI lootGlance;
        private StorySubtitleUI subtitleUi;
        private StoryInspectUI inspectUi;
        private InteractionContext context;
        private IInteractable current;

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();
            inventory = GetComponent<Inventory>();
            flags = GetComponent<GameFlagStore>();
            promptUi = GetComponent<InteractionPromptUI>();
            lootGlance = GetComponent<LootGlanceUI>();
            if (lootGlance == null)
                lootGlance = gameObject.AddComponent<LootGlanceUI>();
            inspectUi = GetComponent<StoryInspectUI>();

            subtitleUi = StoryFeedback.EnsureUi(gameObject);
            if (inspectUi == null)
                inspectUi = gameObject.AddComponent<StoryInspectUI>();

            if (view == null)
            {
                //Camera camera = GetComponentInChildren<Camera>();
                //if (camera != null)
                //view = camera.transform;

                if (Camera.main != null)
                {
                    view = Camera.main.transform;
                }
            }

            context = new InteractionContext(gameObject, inventory, flags);
        }

        private void OnEnable()
        {
            if (inputReader != null)
                inputReader.OnInteractPressed += HandleInteract;
        }

        private void OnDisable()
        {
            if (inputReader != null)
                inputReader.OnInteractPressed -= HandleInteract;
        }

        private void Update()
        {
            if (PlayerInteractionLock.IsBusy)
            {
                current = null;
                promptUi?.Hide();
                lootGlance?.Hide();
                return;
            }

            if (subtitleUi != null && subtitleUi.IsSequencePlaying)
            {
                current = null;
                promptUi?.Hide();
                lootGlance?.Hide();
                return;
            }

            current = FindInteractable(out Vector3 glancePoint);

            ItemPickup pickup = current as ItemPickup;
            if (pickup != null && pickup.CanInteract(context))
            {
                promptUi?.Hide();
                Camera camera = GlanceCamera();
                lootGlance?.Show(pickup.Item, glancePoint, camera);
                return;
            }

            lootGlance?.Hide();
            if (current != null && current.CanInteract(context))
                promptUi?.Show(current.Prompt);
            else
                promptUi?.Hide();
        }

        private void HandleInteract()
        {
            if (PlayerInteractionLock.IsBusy)
                return;

            if (subtitleUi != null && subtitleUi.TryAdvance())
                return;

            if (current != null && current.CanInteract(context))
            {
                current.Interact(context);
                return;
            }

            TryInspectSelectedStoryItem();
        }

        private void TryInspectSelectedStoryItem()
        {
            TER.TDKHOA.Items.Inventory hotbar = GetComponent<TER.TDKHOA.Items.Inventory>();
            ItemDefinition selected = hotbar != null ? hotbar.SelectedItem : null;
            if (selected == null || selected.Kind != ItemKind.Story || selected.Story == null)
                return;

            inspectUi?.Open(selected.Story);
        }

        private IInteractable FindInteractable(out Vector3 point)
        {
            point = Vector3.zero;
            if (view == null)
                return null;

            Ray ray = new Ray(view.position, view.forward);
            RaycastHit[] hits = Physics.RaycastAll(
                ray,
                range,
                hitMask,
                QueryTriggerInteraction.Collide);

            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            for (int i = 0; i < hits.Length; i++)
            {
                Collider collider = hits[i].collider;
                if (collider == null)
                    continue;

                if (collider.transform == transform || collider.transform.IsChildOf(transform))
                    continue;

                IInteractable interactable = collider.GetComponentInParent<IInteractable>();
                if (interactable == null)
                    continue;

                point = hits[i].point;
                return interactable;
            }

            return null;
        }

        private Camera GlanceCamera()
        {
            if (view != null)
            {
                Camera onView = view.GetComponent<Camera>();
                if (onView != null)
                    return onView;
            }

            return Camera.main;
        }
    }
}