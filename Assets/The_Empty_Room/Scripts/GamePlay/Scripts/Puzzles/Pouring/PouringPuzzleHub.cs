using System.Collections.Generic;
using TER.Flags;
using UnityEngine;

namespace TER.Puzzles.Pouring
{
    public class PouringPuzzleHub : MonoBehaviour
    {
        private readonly Dictionary<string, PouringPuzzleSession> sessions =
            new Dictionary<string, PouringPuzzleSession>();

        private GameFlagStore flags;

        private void Awake()
        {
            flags = GetComponent<GameFlagStore>();
        }

        public PouringPuzzleSession GetOrCreate(PouringPuzzleDefinition definition)
        {
            if (definition == null || string.IsNullOrEmpty(definition.Id))
                return null;

            if (sessions.TryGetValue(definition.Id, out PouringPuzzleSession existing))
                return existing;

            PouringPuzzleSession session = new PouringPuzzleSession(definition);
            session.BindFlags(flags);
            sessions[definition.Id] = session;
            return session;
        }
    }
}
