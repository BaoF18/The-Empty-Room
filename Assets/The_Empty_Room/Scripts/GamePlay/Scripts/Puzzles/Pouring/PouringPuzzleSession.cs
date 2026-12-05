using System;
using System.Collections.Generic;
using TER.Flags;
using UnityEngine;

namespace TER.Puzzles.Pouring
{
    public class PouringPuzzleSession
    {
        private readonly Dictionary<string, PouringVesselView> views =
            new Dictionary<string, PouringVesselView>();

        private GameFlagStore flags;
        private bool solved;

        public PouringPuzzleDefinition Definition { get; }
        public PouringPuzzleState State { get; }

        public bool IsSolved => solved;

        public event Action OnAmountsChanged;
        public event Action<string, string, int> OnPumped;
        public event Action OnSolved;

        public PouringPuzzleSession(PouringPuzzleDefinition definition)
        {
            Definition = definition;
            State = new PouringPuzzleState();
            State.ResetFrom(definition);
        }

        public void BindFlags(GameFlagStore flagStore)
        {
            flags = flagStore;
        }

        public void Register(PouringVesselView view)
        {
            if (view == null || string.IsNullOrEmpty(view.VesselId))
                return;

            views[view.VesselId] = view;
            view.Refresh(this);
        }

        public void Unregister(PouringVesselView view)
        {
            if (view == null || string.IsNullOrEmpty(view.VesselId))
                return;

            if (views.TryGetValue(view.VesselId, out PouringVesselView current) &&
                current == view)
            {
                views.Remove(view.VesselId);
            }
        }

        public bool CanPump(string fromId, string toId)
        {
            if (solved)
                return false;

            return State.CanPump(Definition, fromId, toId);
        }

        public int Pump(string fromId, string toId)
        {
            if (solved)
                return 0;

            int poured = State.Pump(Definition, fromId, toId);
            if (poured <= 0)
                return 0;

            Debug.Log(
                $"Pour {fromId}->{toId} +{poured} | " +
                DumpAmounts());

            OnAmountsChanged?.Invoke();
            OnPumped?.Invoke(fromId, toId, poured);
            RefreshViews();
            TriggerPourEffects(fromId, toId);
            TryComplete();
            return poured;
        }

        public void Reset(bool allowIfSolved = false)
        {
            if (solved && !allowIfSolved)
                return;

            solved = false;
            State.ResetFrom(Definition);
            OnAmountsChanged?.Invoke();
            RefreshViews();
        }

        public int GetAmount(string id)
        {
            return State.GetAmount(id);
        }

        private void TryComplete()
        {
            if (solved || !State.IsWin(Definition))
                return;

            solved = true;

            if (Definition != null &&
                !string.IsNullOrEmpty(Definition.UnlockFlag) &&
                flags != null)
            {
                flags.Set(Definition.UnlockFlag);
            }

            Debug.Log($"Pouring puzzle solved: {Definition?.Id}");
            OnSolved?.Invoke();
            OnAmountsChanged?.Invoke();
            RefreshViews();
        }

        private void RefreshViews()
        {
            foreach (PouringVesselView view in views.Values)
            {
                if (view != null)
                    view.Refresh(this);
            }
        }

        private void TriggerPourEffects(string fromId, string toId)
        {
            views.TryGetValue(fromId, out PouringVesselView fromView);
            if (views.TryGetValue(toId, out PouringVesselView toView) && toView != null)
            {
                toView.PlayReceiveEffect(fromView);
            }
        }

        private string DumpAmounts()
        {
            if (Definition == null || Definition.Vessels == null)
                return string.Empty;

            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            for (int i = 0; i < Definition.Vessels.Length; i++)
            {
                PouringVesselConfig vessel = Definition.Vessels[i];
                if (vessel == null)
                    continue;

                if (builder.Length > 0)
                    builder.Append(", ");

                builder.Append(vessel.Id);
                builder.Append('=');
                builder.Append(State.GetAmount(vessel.Id));
                builder.Append('/');
                builder.Append(vessel.Capacity);
            }

            return builder.ToString();
        }
    }
}
