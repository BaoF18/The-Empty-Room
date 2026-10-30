using TER.Player.Core;
using UnityEngine;

namespace TER.Interaction
{
    /// <summary>
    /// Vùng đứng của người chơi. Giữ Alt thì thân và tầm nhìn quay về Look Target.
    /// Gắn lên object con, collider riêng. Đừng gắn lên collider đặc của cửa hoặc rương,
    /// vì tia tương tác đang xét cả trigger.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class LookFocusZone : MonoBehaviour
    {
        [SerializeField] private Transform lookTarget;
        [SerializeField] private string prompt = "Giữ Alt — Nhìn";
        [SerializeField] private int priority;
        [SerializeField] private bool requireLineOfSight;
        [SerializeField] private LayerMask occlusionMask = ~0;

        public Transform LookTarget => lookTarget != null ? lookTarget : transform;
        public string Prompt => string.IsNullOrWhiteSpace(prompt) ? "Giữ Alt — Nhìn" : prompt;
        public int Priority => priority;
        public bool RequireLineOfSight => requireLineOfSight;
        public LayerMask OcclusionMask => occlusionMask;

        private void Reset()
        {
            Collider zone = GetComponent<Collider>();
            if (zone != null)
                zone.isTrigger = true;
        }

        private void Awake()
        {
            Collider zone = GetComponent<Collider>();
            if (zone != null && !zone.isTrigger)
                zone.isTrigger = true;
        }

        private void OnDisable()
        {
            LookFocusController.ForgetZone(this);
        }

        private void OnTriggerEnter(Collider other)
        {
            Touch(other);
        }

        private void OnTriggerStay(Collider other)
        {
            Touch(other);
        }

        private void OnTriggerExit(Collider other)
        {
            if (other == null)
                return;

            PlayerInteractor interactor = other.GetComponentInParent<PlayerInteractor>();
            if (interactor == null)
                return;

            LookFocusController controller = interactor.GetComponent<LookFocusController>();
            controller?.Leave(this, other);
        }

        private void Touch(Collider other)
        {
            if (!isActiveAndEnabled || other == null)
                return;

            PlayerInteractor interactor = other.GetComponentInParent<PlayerInteractor>();
            if (interactor == null)
                return;

            LookFocusController.GetOrCreate(interactor.gameObject).Touch(this, other);
        }
    }
}
