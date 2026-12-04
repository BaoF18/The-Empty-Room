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
        private PouringPuzzleAudio puzzleAudio;

        private void Awake()
        {
            flags = GameFlagStore.FindActiveStore(GetComponent<GameFlagStore>());
            puzzleAudio = GetComponent<PouringPuzzleAudio>();
        }

        public PouringPuzzleAudio GetAudio()
        {
            if (puzzleAudio == null)
                puzzleAudio = GetComponent<PouringPuzzleAudio>();

            if (puzzleAudio == null)
                puzzleAudio = gameObject.AddComponent<PouringPuzzleAudio>();

            return puzzleAudio;
        }

        public PouringPuzzleSession GetOrCreate(PouringPuzzleDefinition definition)
        {
            if (definition == null || string.IsNullOrEmpty(definition.Id))
                return null;

            if (sessions.TryGetValue(definition.Id, out PouringPuzzleSession existing))
                return existing;

            if (flags == null)
                flags = GameFlagStore.FindActiveStore();

            PouringPuzzleSession session = new PouringPuzzleSession(definition);
            session.BindFlags(flags);
            sessions[definition.Id] = session;
            return session;
        }
    }
}
