using System.Collections.Generic;
using UnityEngine;

namespace TER.TDKHOA.Items
{
    /// <summary>
    /// Solves surface-conforming finger curl rotations once per held item (or grip edit)
    /// using binary search against the item's colliders, then applies cached local rotations
    /// in LateUpdate with zero per-frame physics calls or GC allocations.
    /// </summary>
    public class ProceduralFingerWrapper
    {
        private const int FingerCount = 5;
        private const int PhalanxCount = 3;
        private const int BinarySearchIterations = 7;

        private struct PhalanxData
        {
            public Transform Bone;
            public Transform ChildBone;
            public Vector3 LocalCurlAxis;
            public Quaternion OpenLocalRotation;
            public Quaternion SolvedLocalRotation;
            public float SegmentLength;
            public float MaxCurlAngle;
            public bool Valid;
        }

        private struct HandData
        {
            public Transform HandBone;
            public PhalanxData[,] Phalanges;
            public bool Initialized;
            public bool HasSolution;
        }

        private static readonly HumanBodyBones[,] RightFingerBones =
        {
            { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal },
            { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
            { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
            { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
            { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal }
        };

        private static readonly HumanBodyBones[,] LeftFingerBones =
        {
            { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal },
            { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal },
            { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
            { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal },
            { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal }
        };

        private static readonly float[] StandardMaxCurl = { 75f, 85f, 65f };
        private static readonly float[] ThumbMaxCurl = { 45f, 55f, 55f };

        private HandData rightHand;
        private HandData leftHand;

        // Reusable buffers to avoid GC allocations during solve.
        private readonly List<Collider> itemColliders = new List<Collider>(8);
        private readonly List<bool> colliderPrevStates = new List<bool>(8);

        /// <summary>
        /// Caches all finger bones and automatically computes anatomical curl axes
        /// for both hands from the Humanoid skeleton.
        /// </summary>
        public void Rebind(Animator animator)
        {
            rightHand = BuildHand(animator, isRight: true);
            leftHand = BuildHand(animator, isRight: false);
        }

        public void ClearSolutions()
        {
            rightHand.HasSolution = false;
            leftHand.HasSolution = false;
        }

        /// <summary>
        /// Computes canonical hand-space rotation offset relative to the raw Humanoid hand bone.
        /// Canonical space: +Z along fingers, +Y toward thumb, -X palm (right) / +X palm (left).
        /// </summary>
        public static Quaternion ComputeCanonicalHandLocalRotation(Animator animator, bool isRight)
        {
            if (animator == null || !animator.isHuman)
                return Quaternion.identity;

            Transform hand = animator.GetBoneTransform(isRight ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            Transform middle = animator.GetBoneTransform(isRight ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
            Transform index = animator.GetBoneTransform(isRight ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            Transform little = animator.GetBoneTransform(isRight ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);

            if (hand == null || middle == null)
                return Quaternion.identity;

            Vector3 forward = middle.position - hand.position;
            if (forward.sqrMagnitude < 0.000001f)
                return Quaternion.identity;
            forward.Normalize();

            Vector3 up;
            if (index != null && little != null)
            {
                up = index.position - little.position;
                up = Vector3.ProjectOnPlane(up, forward);
            }
            else
            {
                up = Vector3.ProjectOnPlane(animator.transform.up, forward);
            }

            if (up.sqrMagnitude < 0.000001f)
                return Quaternion.identity;
            up.Normalize();

            Quaternion canonicalWorld = Quaternion.LookRotation(forward, up);
            return Quaternion.Inverse(hand.rotation) * canonicalWorld;
        }

        /// <summary>
        /// Solves finger wrapping for the specified hand against the held item's colliders.
        /// Should be called right after the arm IK places the hand and item in their target pose.
        /// </summary>
        public void SolveHand(bool isRight, GameObject heldObject, float fingerRadius)
        {
            ref HandData hand = ref (isRight ? ref rightHand : ref leftHand);
            if (!hand.Initialized || heldObject == null)
            {
                hand.HasSolution = false;
                return;
            }

            GatherAndEnableColliders(heldObject);
            if (itemColliders.Count == 0)
            {
                hand.HasSolution = false;
                return;
            }

            try
            {
                Physics.SyncTransforms();
                float radius = Mathf.Max(0.003f, fingerRadius);

                for (int f = 0; f < FingerCount; f++)
                {
                    // Reset entire finger to its open pose before wrapping from proximal to distal.
                    for (int p = 0; p < PhalanxCount; p++)
                    {
                        ref PhalanxData ph = ref hand.Phalanges[f, p];
                        if (ph.Valid)
                            ph.Bone.localRotation = ph.OpenLocalRotation;
                    }

                    for (int p = 0; p < PhalanxCount; p++)
                    {
                        ref PhalanxData ph = ref hand.Phalanges[f, p];
                        if (!ph.Valid)
                            continue;

                        float solvedAngle = SolvePhalanxAngle(in ph, radius);
                        ph.SolvedLocalRotation = ph.OpenLocalRotation * Quaternion.AngleAxis(solvedAngle, ph.LocalCurlAxis);
                        ph.Bone.localRotation = ph.SolvedLocalRotation;
                    }
                }

                hand.HasSolution = true;
            }
            finally
            {
                RestoreColliders();
            }
        }

        /// <summary>
        /// Applies the cached finger rotations in LateUpdate (zero physics calls, zero GC).
        /// </summary>
        public void ApplyHand(bool isRight, float weight)
        {
            ref HandData hand = ref (isRight ? ref rightHand : ref leftHand);
            if (!hand.Initialized || !hand.HasSolution || weight <= 0.0001f)
                return;

            float w = Mathf.Clamp01(weight);
            for (int f = 0; f < FingerCount; f++)
            {
                for (int p = 0; p < PhalanxCount; p++)
                {
                    ref PhalanxData ph = ref hand.Phalanges[f, p];
                    if (!ph.Valid)
                        continue;

                    ph.Bone.localRotation = w >= 0.999f
                        ? ph.SolvedLocalRotation
                        : Quaternion.Slerp(ph.Bone.localRotation, ph.SolvedLocalRotation, w);
                }
            }
        }

        private float SolvePhalanxAngle(in PhalanxData ph, float fingerRadius)
        {
            // If already touching/inside at 0 degrees, stay open so the finger does not sink in.
            ph.Bone.localRotation = ph.OpenLocalRotation;
            if (IsPhalanxTouchingItem(in ph, fingerRadius))
                return 0f;

            float low = 0f;
            float high = ph.MaxCurlAngle;

            // Quick check: if even max curl does not touch, curl fully to a natural closed pose.
            ph.Bone.localRotation = ph.OpenLocalRotation * Quaternion.AngleAxis(high, ph.LocalCurlAxis);
            if (!IsPhalanxTouchingItem(in ph, fingerRadius))
                return high;

            for (int i = 0; i < BinarySearchIterations; i++)
            {
                float mid = (low + high) * 0.5f;
                ph.Bone.localRotation = ph.OpenLocalRotation * Quaternion.AngleAxis(mid, ph.LocalCurlAxis);

                if (IsPhalanxTouchingItem(in ph, fingerRadius))
                    high = mid;
                else
                    low = mid;
            }

            return low;
        }

        private bool IsPhalanxTouchingItem(in PhalanxData ph, float fingerRadius)
        {
            Vector3 startPos = ph.Bone.position;
            Vector3 endPos = ph.ChildBone != null
                ? ph.ChildBone.position
                : startPos + GetDistalTipDirection(in ph) * ph.SegmentLength;
            Vector3 midPos = (startPos + endPos) * 0.5f;

            float sqrRadius = fingerRadius * fingerRadius;

            for (int i = 0; i < itemColliders.Count; i++)
            {
                Collider col = itemColliders[i];
                if (col == null)
                    continue;

                if (PointTouchesCollider(col, endPos, sqrRadius) ||
                    PointTouchesCollider(col, midPos, sqrRadius))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool PointTouchesCollider(Collider col, Vector3 point, float sqrRadius)
        {
            Vector3 closest;
            if (col is MeshCollider mc && !mc.convex)
            {
                // ClosestPoint is unsupported on non-convex MeshColliders; fall back to bounds.
                closest = col.bounds.ClosestPoint(point);
            }
            else
            {
                closest = col.ClosestPoint(point);
            }

            // ClosestPoint returns the input point itself when inside a convex collider (sqrDist == 0).
            return (point - closest).sqrMagnitude <= sqrRadius;
        }

        private static Vector3 GetDistalTipDirection(in PhalanxData ph)
        {
            if (ph.Bone.parent != null)
            {
                Vector3 dir = ph.Bone.position - ph.Bone.parent.position;
                if (dir.sqrMagnitude > 0.000001f)
                    return dir.normalized;
            }

            return ph.Bone.forward;
        }

        private void GatherAndEnableColliders(GameObject heldObject)
        {
            itemColliders.Clear();
            colliderPrevStates.Clear();

            heldObject.GetComponentsInChildren(true, itemColliders);
            for (int i = itemColliders.Count - 1; i >= 0; i--)
            {
                Collider col = itemColliders[i];
                if (col == null || col.isTrigger)
                {
                    itemColliders.RemoveAt(i);
                    continue;
                }

                colliderPrevStates.Add(col.enabled);
                if (!col.enabled)
                    col.enabled = true;
            }

            // Reverse prevStates so indices match itemColliders.
            colliderPrevStates.Reverse();
        }

        private void RestoreColliders()
        {
            int count = Mathf.Min(itemColliders.Count, colliderPrevStates.Count);
            for (int i = 0; i < count; i++)
            {
                if (itemColliders[i] != null)
                    itemColliders[i].enabled = colliderPrevStates[i];
            }

            itemColliders.Clear();
            colliderPrevStates.Clear();
        }

        private static HandData BuildHand(Animator animator, bool isRight)
        {
            HandData data = new HandData
            {
                Phalanges = new PhalanxData[FingerCount, PhalanxCount]
            };

            if (animator == null || !animator.isHuman)
                return data;

            Transform hand = animator.GetBoneTransform(isRight ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            Transform middle = animator.GetBoneTransform(isRight ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
            Transform index = animator.GetBoneTransform(isRight ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            Transform little = animator.GetBoneTransform(isRight ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);

            if (hand == null || middle == null)
                return data;

            data.HandBone = hand;

            // Compute inward palm normal in world space at bind/current pose.
            Vector3 handForward = (middle.position - hand.position).normalized;
            Vector3 thumbSide = index != null && little != null
                ? Vector3.ProjectOnPlane(index.position - little.position, handForward).normalized
                : Vector3.ProjectOnPlane(animator.transform.up, handForward).normalized;

            // Right hand: Cross(handForward, thumbSide) points into palm (-X in canonical space).
            // Left hand: Cross(thumbSide, handForward) points into palm (+X in canonical space).
            Vector3 palmInward = isRight
                ? Vector3.Cross(handForward, thumbSide).normalized
                : Vector3.Cross(thumbSide, handForward).normalized;

            HumanBodyBones[,] table = isRight ? RightFingerBones : LeftFingerBones;
            bool anyValid = false;

            for (int f = 0; f < FingerCount; f++)
            {
                bool isThumb = f == 0;
                float prevLen = 0.03f;

                for (int p = 0; p < PhalanxCount; p++)
                {
                    Transform bone = animator.GetBoneTransform(table[f, p]);
                    if (bone == null)
                        continue;

                    Transform child = p + 1 < PhalanxCount
                        ? animator.GetBoneTransform(table[f, p + 1])
                        : (bone.childCount > 0 ? bone.GetChild(0) : null);

                    Vector3 boneDir;
                    float segLen;
                    if (child != null)
                    {
                        Vector3 diff = child.position - bone.position;
                        segLen = diff.magnitude;
                        boneDir = segLen > 0.0001f ? diff / segLen : handForward;
                    }
                    else
                    {
                        segLen = prevLen * 0.7f;
                        boneDir = bone.parent != null && (bone.position - bone.parent.position).sqrMagnitude > 0.000001f
                            ? (bone.position - bone.parent.position).normalized
                            : handForward;
                    }

                    prevLen = Mathf.Max(0.01f, segLen);

                    // Determine curl target direction (thumb curls inward toward index + palm).
                    Vector3 curlTargetDir = palmInward;
                    if (isThumb && index != null)
                    {
                        Vector3 towardIndex = (index.position - bone.position).normalized;
                        curlTargetDir = (palmInward * 0.65f + towardIndex * 0.75f).normalized;
                    }

                    Vector3 curlAxisWorld = Vector3.Cross(boneDir, curlTargetDir);
                    if (curlAxisWorld.sqrMagnitude < 0.000001f)
                        curlAxisWorld = thumbSide;
                    curlAxisWorld.Normalize();

                    Vector3 localAxis = bone.InverseTransformDirection(curlAxisWorld).normalized;

                    data.Phalanges[f, p] = new PhalanxData
                    {
                        Bone = bone,
                        ChildBone = child,
                        LocalCurlAxis = localAxis,
                        OpenLocalRotation = bone.localRotation,
                        SolvedLocalRotation = bone.localRotation,
                        SegmentLength = segLen,
                        MaxCurlAngle = isThumb ? ThumbMaxCurl[p] : StandardMaxCurl[p],
                        Valid = true
                    };
                    anyValid = true;
                }
            }

            data.Initialized = anyValid;
            return data;
        }
    }
}
