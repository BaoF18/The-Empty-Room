using UnityEngine;

namespace TER.TDKHOA.Items
{
    [DefaultExecutionOrder(200)]
    [RequireComponent(typeof(HeldItemController))]
    public class FirstPersonArmRig : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] private float positionWeight = 1f;
        [SerializeField, Range(0f, 1f)] private float wristLockWeight = 1f;
        [SerializeField] private float blendSpeed = 6f;
        [SerializeField] private float targetSmoothTime = 0.06f;
        [SerializeField] private Vector3 defaultGripOffset = Vector3.zero;
        [SerializeField] private Vector3 elbowHintOffset = new Vector3(0.28f, -0.3f, -0.12f);

        private HeldItemController heldItems;
        private Transform upperArm;
        private Transform forearm;
        private Transform hand;
        private Transform middleFinger;
        private float upperLength;
        private float lowerLength;
        private float currentWeight;
        private Vector3 smoothedTarget;
        private Vector3 targetVelocity;
        private bool targetInitialized;

        private void Awake()
        {
            heldItems = GetComponent<HeldItemController>();
            RebindRig(GetComponent<Animator>());
        }

        /// <summary>
        /// Recaches the right-arm bones after the character mesh is replaced.
        /// </summary>
        public void RebindRig(Animator animator)
        {
            if (animator == null)
                animator = GetComponent<Animator>();

            if (animator == null || !animator.isHuman)
            {
                Debug.LogError("FirstPersonArmRig requires a Humanoid Animator.", this);
                enabled = false;
                return;
            }

            upperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            forearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            middleFinger = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            if (middleFinger == null)
                middleFinger = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);

            if (upperArm == null || forearm == null || hand == null)
            {
                Debug.LogError("FirstPersonArmRig could not find the right arm bones.", this);
                enabled = false;
                return;
            }

            upperLength = Vector3.Distance(upperArm.position, forearm.position);
            lowerLength = Vector3.Distance(forearm.position, hand.position);
            currentWeight = 0f;
            targetInitialized = false;
            enabled = true;
        }

        private void LateUpdate()
        {
            // Let the authored hold pose control the arm when its layer is available.
            if (heldItems != null && (heldItems.UsesHoldAnimation || heldItems.IsPickingUp || heldItems.IsDropping))
            {
                currentWeight = 0f;
                targetInitialized = false;
                return;
            }

            float desiredWeight = heldItems != null && heldItems.IsHolding ? 1f : 0f;
            currentWeight = Mathf.MoveTowards(currentWeight, desiredWeight, blendSpeed * Time.deltaTime);
            if (currentWeight <= 0f || heldItems == null || heldItems.ArmTarget == null)
                return;

            Transform target = heldItems.ArmTarget;
            Vector3 rawTarget = target.TransformPoint(defaultGripOffset);
            if (!targetInitialized)
            {
                smoothedTarget = rawTarget;
                targetInitialized = true;
            }
            smoothedTarget = Vector3.SmoothDamp(smoothedTarget, rawTarget, ref targetVelocity, targetSmoothTime);

            Vector3 hintPosition = target.parent.TransformPoint(elbowHintOffset);
            SolveTwoBone(smoothedTarget, hintPosition);
        }

        private void SolveTwoBone(Vector3 target, Vector3 hint)
        {
            Quaternion animatedUpper = upperArm.rotation;
            Quaternion animatedForearm = forearm.rotation;
            Quaternion animatedHandRotation = hand.rotation;

            Vector3 root = upperArm.position;
            Vector3 toTarget = target - root;
            float distance = toTarget.magnitude;
            if (distance < 0.0001f)
                return;

            float minimumReach = Mathf.Abs(upperLength - lowerLength) + 0.001f;
            float maximumReach = (upperLength + lowerLength) * 0.98f;
            float clampedDistance = Mathf.Clamp(distance, minimumReach, maximumReach);
            Vector3 direction = toTarget / distance;
            Vector3 planeNormal = Vector3.Cross(direction, hint - root).normalized;
            if (planeNormal.sqrMagnitude < 0.0001f)
                planeNormal = Vector3.Cross(direction, transform.up).normalized;

            Vector3 bendDirection = Vector3.Cross(planeNormal, direction).normalized;
            float along = (upperLength * upperLength + clampedDistance * clampedDistance - lowerLength * lowerLength)
                / (2f * clampedDistance);
            float height = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
            Vector3 elbowTarget = root + direction * along + bendDirection * height;

            RotateBoneToward(upperArm, forearm.position - upperArm.position, elbowTarget - upperArm.position);
            RotateBoneToward(forearm, hand.position - forearm.position, target - forearm.position);

            Quaternion solvedUpper = upperArm.rotation;
            Quaternion solvedForearm = forearm.rotation;
            upperArm.rotation = Quaternion.Slerp(animatedUpper, solvedUpper, currentWeight * positionWeight);
            forearm.rotation = Quaternion.Slerp(animatedForearm, solvedForearm, currentWeight * positionWeight);
            LockWristStraight(animatedHandRotation);
        }

        private void LockWristStraight(Quaternion animatedHandRotation)
        {
            if (middleFinger == null)
                return;

            Vector3 handDirection = middleFinger.position - hand.position;
            Vector3 forearmDirection = hand.position - forearm.position;
            if (handDirection.sqrMagnitude < 0.000001f || forearmDirection.sqrMagnitude < 0.000001f)
                return;

            Quaternion straightRotation = Quaternion.FromToRotation(handDirection, forearmDirection) * hand.rotation;
            hand.rotation = Quaternion.Slerp(
                animatedHandRotation,
                straightRotation,
                currentWeight * wristLockWeight);
        }

        private static void RotateBoneToward(Transform bone, Vector3 currentDirection, Vector3 targetDirection)
        {
            if (currentDirection.sqrMagnitude < 0.000001f || targetDirection.sqrMagnitude < 0.000001f)
                return;
            bone.rotation = Quaternion.FromToRotation(currentDirection, targetDirection) * bone.rotation;
        }
    }
}
