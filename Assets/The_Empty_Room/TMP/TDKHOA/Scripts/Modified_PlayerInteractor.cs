using TER.Interaction;
using Photon.Pun;
using System;
using TER.Flags;
using TER.Items;
using TER.Player.Core;
using TER.TDKHOA.Input;
using UnityEngine;

namespace TER.TDKHOA.Gameplay
{
    public class Modified_PlayerInteractor : MonoBehaviourPun
    {
        [SerializeField] private float range = 3f;
        [SerializeField] private LayerMask hitMask = ~0;
        [SerializeField] private Transform view;

        private Modified_PlayerInputReader inputReader;
        private Inventory inventory;
        private GameFlagStore flags;
        private InteractionPromptUI promptUi;
        private InteractionContext context;
        private IInteractable current;

        private void Awake()
        {
            inputReader = GetComponent<Modified_PlayerInputReader>();
            inventory = GetComponent<Inventory>();
            flags = GetComponent<GameFlagStore>();
            promptUi = GetComponent<InteractionPromptUI>();

            if ((photonView != null && !photonView.IsMine)) return;

            if (view == null)
            {
                Camera camera = GetComponentInChildren<Camera>();
                if (camera != null)
                    view = camera.transform;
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
            if ((photonView != null && !photonView.IsMine)) return;

            if (PlayerInteractionLock.IsBusy)
            {
                current = null;
                promptUi?.Hide();
                return;
            }

            current = FindInteractable();

            if (current != null && current.CanInteract(context))
                promptUi?.Show(current.Prompt);
            else
                promptUi?.Hide();
        }

        private void HandleInteract()
        {
            if (PlayerInteractionLock.IsBusy)
                return;

            if (current == null || !current.CanInteract(context))
                return;

            current.Interact(context);
        }

        private IInteractable FindInteractable()
        {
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
                if (interactable != null)
                    return interactable;
            }

            return null;
        }
    }
}
