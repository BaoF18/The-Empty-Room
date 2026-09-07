using TER.Interaction;
using UnityEngine;

namespace TER.Puzzles.Pouring
{
    public class PouringPumpButton : MonoBehaviour, IInteractable
    {
        [SerializeField] private PouringPuzzleDefinition definition;
        [SerializeField] private string fromId;
        [SerializeField] private string toId;

        private PouringPuzzleHub hub;

        public PouringPuzzleDefinition Definition
        {
            get => definition;
            set => definition = value;
        }

        public string FromId
        {
            get => fromId;
            set => fromId = value;
        }

        public string ToId
        {
            get => toId;
            set => toId = value;
        }

        public string Prompt
        {
            get
            {
                PouringPuzzleSession session = GetSession();
                if (session == null || definition == null)
                    return "Nhấn E — Bơm nước";

                if (session.IsSolved)
                    return "Đã giải";

                string toName = definition.GetDisplayName(toId);
                string fromName = definition.GetDisplayName(fromId);
                int fromAmount = session.GetAmount(fromId);
                int fromCap = definition.GetCapacity(fromId);
                int toAmount = session.GetAmount(toId);
                int toCap = definition.GetCapacity(toId);

                if (!session.CanPump(fromId, toId))
                {
                    return $"Không bơm được tới {toName} ({toAmount}/{toCap} lít)";
                }

                return $"Nhấn E — Bơm {fromName} ({fromAmount}/{fromCap} lít) → {toName} ({toAmount}/{toCap} lít)";
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            PouringPuzzleSession session = GetSession();
            return session != null && !session.IsSolved && definition != null;
        }

        public void Interact(InteractionContext context)
        {
            PouringPuzzleSession session = GetSession();
            if (session == null || !session.CanPump(fromId, toId))
                return;

            if (context != null && context.Flags != null)
                session.BindFlags(context.Flags);

            session.Pump(fromId, toId);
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
