using TER.Interaction;
using UnityEngine;

namespace TER.Story
{
    public class DialogueInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private string prompt = "Nhấn E — Nói chuyện";
        [SerializeField] private DialogueLine line;

        public string Prompt => prompt;

        private void Awake()
        {
            if (GetComponent<Collider>() == null && GetComponent<RectTransform>() == null)
                gameObject.AddComponent<BoxCollider>().size = Vector3.one;
        }

        public bool CanInteract(InteractionContext context)
        {
            return line.HasContent && context != null && context.Player != null;
        }

        public void Interact(InteractionContext context)
        {
            Dialogue.Show(context, line);
        }
    }
}
