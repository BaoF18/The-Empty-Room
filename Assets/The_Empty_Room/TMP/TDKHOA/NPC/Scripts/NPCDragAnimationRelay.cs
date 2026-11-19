using UnityEngine;

/// <summary>
/// Forwards the GetUpFinished animation event to <see cref="NPCMovement"/> when the Animator
/// sits on a child object. Unity only delivers clip events to the Animator GameObject.
/// NPCMovement adds this at runtime in that case.
/// </summary>
[DisallowMultipleComponent]
public class NPCDragAnimationRelay : MonoBehaviour
{
    public void GetUpFinished()
    {
        NPCMovement movement = GetComponentInParent<NPCMovement>();
        if (movement != null)
            movement.GetUpFinished();
    }
}
