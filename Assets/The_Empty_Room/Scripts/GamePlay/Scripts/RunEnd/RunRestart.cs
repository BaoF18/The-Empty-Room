using System.Collections.Generic;
using TER.Player.Core;
using UnityEngine;

namespace TER.RunEnd
{
    public static class RunRestart
    {
        public static bool IsPending { get; private set; }

        public static bool RequiresSpawn => IsPending && lockCursorAfter;

        private static bool lockCursorAfter;
        private static bool holdingBody;
        private static readonly List<Collider> heldColliders = new List<Collider>();

        public static void Begin(bool lockCursorAfterRestart)
        {
            IsPending = true;
            lockCursorAfter = lockCursorAfterRestart;

            PlayerInteractionLock.SetBusy(true);
            PlayerCameraController.LookLocked = true;

            HoldPlayerBody(GameObject.FindGameObjectWithTag("Player"));
            LoseFlags.ClearFromPlayer();
        }

        public static void Finish()
        {
            if (!IsPending)
                return;

            IsPending = false;
            LoseFlags.ClearFromPlayer();
            ReleasePlayerBody();

            PlayerInteractionLock.SetBusy(false);
            PlayerCameraController.LookLocked = false;
            Cursor.lockState = lockCursorAfter ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !lockCursorAfter;
        }

        private static void HoldPlayerBody(GameObject player)
        {
            if (player == null || holdingBody)
                return;

            holdingBody = true;
            Collider[] colliders = player.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider collider = colliders[i];
                if (collider == null || !collider.enabled)
                    continue;

                collider.enabled = false;
                heldColliders.Add(collider);
            }
        }

        private static void ReleasePlayerBody()
        {
            for (int i = 0; i < heldColliders.Count; i++)
            {
                if (heldColliders[i] != null)
                    heldColliders[i].enabled = true;
            }

            heldColliders.Clear();
            holdingBody = false;
        }
    }
}
