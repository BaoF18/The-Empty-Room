using System.Collections.Generic;
using UnityEngine;

namespace TER.EnemyAI.Base
{
    /// <summary>
    /// Anything an enemy can grab and drag (NPCs now, the player later).
    /// The enemy decides where the victim goes; the victim decides how it gives up and regains its own movement.
    /// </summary>
    public interface IDraggable
    {
        Transform Transform { get; }

        /// <summary>True when this object may be grabbed right now.</summary>
        bool CanBeDragged { get; }

        bool IsBeingDragged { get; }

        /// <summary>True while the victim is playing its get-up and must not be grabbed again.</summary>
        bool IsRecovering { get; }

        /// <summary>Grip on the victim's left ankle. The abductor's left hand reaches for this.</summary>
        Transform LeftGrip { get; }

        /// <summary>Grip on the victim's right ankle. The abductor's right hand reaches for this.</summary>
        Transform RightGrip { get; }

        /// <summary>Hands movement over to the abductor. Returns false if the grab is refused (e.g. already held).</summary>
        bool BeginDrag(Transform abductor);

        /// <summary>Called every frame by the abductor with a position that is already on the NavMesh.</summary>
        void DragTo(Vector3 worldPosition);

        /// <summary>Gives movement back to the victim. Safe to call when not being dragged.</summary>
        void EndDrag();
    }

    /// <summary>
    /// Every draggable currently active in the scene. Enemies scan this instead of searching the scene.
    /// </summary>
    public static class DraggableRegistry
    {
        private static readonly List<IDraggable> all = new List<IDraggable>();

        public static IReadOnlyList<IDraggable> All => all;

        public static void Register(IDraggable draggable)
        {
            if (draggable != null && !all.Contains(draggable))
                all.Add(draggable);
        }

        public static void Unregister(IDraggable draggable)
        {
            all.Remove(draggable);
        }
    }
}
