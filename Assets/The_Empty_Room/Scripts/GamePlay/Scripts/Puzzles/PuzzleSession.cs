using TER.Player.Core;
using TER.Player.Input;
using UnityEngine;

namespace TER.Puzzles
{
    public class PuzzleSession : MonoBehaviour
    {
        private PlayerInputReader inputReader;
        private CombinationLockPuzzle lockPuzzle;
        private PuzzleDefinition current;
        private System.Action<bool> onClosed;
        private int openedFrame = -1;

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();
            lockPuzzle = gameObject.AddComponent<CombinationLockPuzzle>();
            lockPuzzle.Hide();
            lockPuzzle.Solved += HandleSolved;
        }

        private void OnEnable()
        {
            if (inputReader != null)
                inputReader.OnCancelPressed += HandleCancel;
            PlayerInteractionLock.OnForceInterrupt += HandleForceInterrupt;
        }

        private void OnDisable()
        {
            if (inputReader != null)
                inputReader.OnCancelPressed -= HandleCancel;
            PlayerInteractionLock.OnForceInterrupt -= HandleForceInterrupt;
        }

        public void Begin(PuzzleDefinition definition, System.Action<bool> closed)
        {
            if (definition == null)
                return;

            current = definition;
            onClosed = closed;
            openedFrame = Time.frameCount;

            PlayerInteractionLock.SetBusy(true);
            SetCursor(true);
            lockPuzzle.Show(definition);
        }

        public void Close(bool solved)
        {
            if (current == null)
                return;

            lockPuzzle.Hide();
            PlayerInteractionLock.SetBusy(false);
            SetCursor(false);

            PuzzleDefinition definition = current;
            System.Action<bool> callback = onClosed;
            current = null;
            onClosed = null;

            callback?.Invoke(solved);
            Debug.Log($"Puzzle {definition.Id} closed. Solved={solved}");
        }

        private void HandleSolved()
        {
            Close(true);
        }

        private void HandleForceInterrupt()
        {
            Close(false);
        }

        private void HandleCancel()
        {
            if (current == null)
                return;

            if (Time.frameCount <= openedFrame)
                return;

            PlayerInteractionLock.ConsumeEscape();
            Close(false);
        }

        private static void SetCursor(bool visible)
        {
            Cursor.lockState = visible ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = visible;
        }
    }
}
