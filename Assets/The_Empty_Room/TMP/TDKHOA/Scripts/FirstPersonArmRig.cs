using TER.Items;
using TER.Player.Core;
using UnityEngine;

namespace TER.TDKHOA.Items
{
    [DefaultExecutionOrder(200)]
    [RequireComponent(typeof(HeldItemController))]
    public class FirstPersonArmRig : MonoBehaviour
    {
        [Header("Base IK Weights")]
        [SerializeField, Range(0f, 1f)] private float positionWeight = 1f;
        [SerializeField] private float blendSpeed = 6f;
        [SerializeField] private Vector3 defaultGripOffset = Vector3.zero;

        [Header("Procedural Settings")]
        [SerializeField] private LayerMask wallAvoidanceMask = ~0;
        [SerializeField, Min(0.01f)] private float wallPullbackSmoothSpeed = 14f;
        [SerializeField, Min(0.01f)] private float leftHandBlendSpeed = 10f;
        [SerializeField] private Vector3 fallbackLookAnchorOffset = new Vector3(0f, 1.45f, 0f);

        [Header("Anti-Self-Clipping")]
        [SerializeField] private bool enableBodyClearance = true;
        [SerializeField, Min(0.05f)] private float bodyClearanceRadius = 0.24f;
        [SerializeField, Min(0f)] private float bodyClearanceMargin = 0.03f;

        [Header("Wrist & Finger Wrapping")]
        [SerializeField] private bool enableFingerWrapping = true;
        [SerializeField, Min(0.002f)] private float fingerContactRadius = 0.009f;
        [SerializeField] private Vector3 rightWristAdjustmentEuler = Vector3.zero;
        [SerializeField] private Vector3 leftWristAdjustmentEuler = Vector3.zero;

        [Header("Procedural Throw Animation")]
        [SerializeField] private bool enableThrowAnimation = true;
        [SerializeField, Min(0.05f)] private float throwFollowThroughDuration = 0.24f;
        [SerializeField, Range(0.15f, 0.85f)] private float throwPeakNormalizedTime = 0.34f;
        [SerializeField, Min(0.01f)] private float throwWindupReturnSpeed = 10f;
        [SerializeField, Range(0f, 1f)] private float minThrowReleaseIntensity = 0.55f;

        [Header("Throw Pose — One-Handed (Overhand)")]
        [SerializeField] private Vector3 oneHandWindupPosOffset = new Vector3(0.14f, 0.22f, -0.16f);
        [SerializeField] private Vector3 oneHandWindupRotOffset = new Vector3(-42f, 14f, -18f);
        [SerializeField] private Vector3 oneHandWindupElbowOffset = new Vector3(0.18f, 0.24f, -0.10f);
        [SerializeField] private Vector3 oneHandReleasePosOffset = new Vector3(-0.08f, -0.14f, 0.28f);
        [SerializeField] private Vector3 oneHandReleaseRotOffset = new Vector3(52f, -18f, 12f);
        [SerializeField] private Vector3 oneHandReleaseElbowOffset = new Vector3(0.06f, -0.05f, 0.14f);

        [Header("Throw Pose — Two-Handed")]
        [SerializeField] private Vector3 twoHandWindupPosOffset = new Vector3(0f, 0.10f, -0.16f);
        [SerializeField] private Vector3 twoHandWindupRotOffset = new Vector3(-24f, 0f, 0f);
        [SerializeField] private Vector3 twoHandWindupElbowOffset = new Vector3(0.10f, 0.10f, -0.10f);
        [SerializeField] private Vector3 twoHandReleasePosOffset = new Vector3(0f, 0.04f, 0.26f);
        [SerializeField] private Vector3 twoHandReleaseRotOffset = new Vector3(28f, 0f, 0f);
        [SerializeField] private Vector3 twoHandReleaseElbowOffset = new Vector3(0.05f, 0.02f, 0.14f);

        private HeldItemController heldItems;
        private PlayerMovementController movementController;
        private readonly ProceduralFingerWrapper fingerWrapper = new ProceduralFingerWrapper();

        // Canonical wrist calibration offsets (auto-computed per Humanoid skeleton)
        private Quaternion rightHandToCanonical = Quaternion.identity;
        private Quaternion leftHandToCanonical = Quaternion.identity;

        // Finger wrapping cache tracking
        private GameObject fingerSolvedObject;
        private Vector3 lastHeldLocalPos;
        private Quaternion lastHeldLocalRot = Quaternion.identity;
        private bool fingerWrapDirty;
        private bool leftFingerSolved;

        // Right arm bones
        private Transform upperArm;
        private Transform forearm;
        private Transform hand;
        private float upperLength;
        private float lowerLength;

        // Left arm bones (optional, used in TwoHanded mode)
        private Transform leftUpperArm;
        private Transform leftForearm;
        private Transform leftHand;
        private float leftUpperLength;
        private float leftLowerLength;
        private bool hasLeftArm;

        // Runtime blend & smoothing state
        private float currentWeight;
        private float leftArmWeight;
        private Vector3 smoothedTarget;
        private Quaternion smoothedRotation = Quaternion.identity;
        private Vector3 targetVelocity;
        private bool targetInitialized;

        // Equip transition state
        private string lastItemId = string.Empty;
        private float equipProgress = 1f;

        // Camera sway state (local player only)
        private float lastLookYaw;
        private float lastLookPitch;
        private bool lookAngleInitialized;
        private Vector3 currentSwayOffset;
        private Vector3 swayVelocity;
        private float currentSwayRoll;
        private float swayRollVelocity;

        // Movement bobbing state (local player only)
        private float bobPhase;
        private Vector3 currentBobOffset;

        // Anti-wall clipping state (zero GC allocation)
        private readonly RaycastHit[] wallHits = new RaycastHit[8];
        private float currentWallPullback;

        // Procedural throw animation state (zero GC allocation)
        private bool throwChargeActive;
        private float throwChargeDuration = 1f;
        private float throwChargeElapsed;
        private float currentThrowChargeAlpha;
        private bool isThrowFollowThrough;
        private bool throwReleaseSawEmpty;
        private float throwReleaseElapsed;
        private float throwReleaseIntensity = 1f;
        private HoldHandMode throwReleaseHandMode;
        private string throwReleaseItemId = string.Empty;
        private ResolvedHoldConfig throwReleaseConfig;
        private Vector3 throwReleaseStartPosOffset;
        private Vector3 throwReleaseStartRotOffset;
        private Vector3 throwReleaseStartElbowOffset;
        private Vector3 throwReleaseLeftBaseLocalPos;
        private Quaternion throwReleaseLeftBaseLocalRot = Quaternion.identity;
        private bool throwReleaseHasLeftHand;
        private Vector3 currentThrowLeftPosDelta;
        private Vector3 currentThrowLeftRotDelta;
        private Vector3 currentThrowLeftElbowDelta;

        private void Awake()
        {
            heldItems = GetComponent<HeldItemController>();
            movementController = GetComponent<PlayerMovementController>();
            RebindRig(GetComponentInChildren<Animator>());
        }

        /// <summary>
        /// Recaches right and left arm bones after the character mesh is replaced.
        /// </summary>
        public void RebindRig(Animator animator)
        {
            if (animator == null)
                animator = GetComponentInChildren<Animator>();

            if (animator == null || !animator.isHuman)
            {
                Debug.LogError("FirstPersonArmRig requires a Humanoid Animator.", this);
                enabled = false;
                return;
            }

            upperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            forearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            hand = animator.GetBoneTransform(HumanBodyBones.RightHand);

            if (upperArm == null || forearm == null || hand == null)
            {
                Debug.LogError("FirstPersonArmRig could not find the right arm bones.", this);
                enabled = false;
                return;
            }

            upperLength = Vector3.Distance(upperArm.position, forearm.position);
            lowerLength = Vector3.Distance(forearm.position, hand.position);

            leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftForearm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            hasLeftArm = leftUpperArm != null && leftForearm != null && leftHand != null;
            if (hasLeftArm)
            {
                leftUpperLength = Vector3.Distance(leftUpperArm.position, leftForearm.position);
                leftLowerLength = Vector3.Distance(leftForearm.position, leftHand.position);
            }

            rightHandToCanonical = ProceduralFingerWrapper.ComputeCanonicalHandLocalRotation(animator, isRight: true);
            leftHandToCanonical = ProceduralFingerWrapper.ComputeCanonicalHandLocalRotation(animator, isRight: false);
            fingerWrapper.Rebind(animator);
            fingerSolvedObject = null;
            fingerWrapDirty = true;
            leftFingerSolved = false;

            currentWeight = 0f;
            leftArmWeight = 0f;
            targetInitialized = false;
            lookAngleInitialized = false;
            ResetThrowAnimation();
            enabled = true;
        }

        /// <summary>
        /// Updates procedural throw wind-up state for both local and remote players.
        /// </summary>
        public void SetThrowChargeState(bool charging, float duration = 1f)
        {
            if (!enableThrowAnimation)
                return;

            if (charging)
            {
                throwChargeActive = true;
                throwChargeDuration = Mathf.Max(0.05f, duration);
                throwChargeElapsed = 0f;
                isThrowFollowThrough = false;
                throwReleaseElapsed = 0f;
            }
            else
            {
                throwChargeActive = false;
                throwChargeElapsed = 0f;
            }
        }

        /// <summary>
        /// Triggers the post-release procedural follow-through swing without affecting the camera.
        /// </summary>
        public void PlayThrowRelease(float charge01, HoldHandMode handMode)
        {
            if (!enableThrowAnimation)
                return;

            bool twoHanded = handMode == HoldHandMode.TwoHanded;
            Vector3 windupPos = twoHanded ? twoHandWindupPosOffset : oneHandWindupPosOffset;
            Vector3 windupRot = twoHanded ? twoHandWindupRotOffset : oneHandWindupRotOffset;
            Vector3 windupElbow = twoHanded ? twoHandWindupElbowOffset : oneHandWindupElbowOffset;

            throwReleaseStartPosOffset = windupPos * currentThrowChargeAlpha;
            throwReleaseStartRotOffset = windupRot * currentThrowChargeAlpha;
            throwReleaseStartElbowOffset = windupElbow * currentThrowChargeAlpha;

            throwChargeActive = false;
            throwChargeElapsed = 0f;
            currentThrowChargeAlpha = 0f;

            isThrowFollowThrough = true;
            throwReleaseSawEmpty = heldItems == null || !heldItems.IsHolding;
            throwReleaseElapsed = 0f;
            throwReleaseIntensity = Mathf.Lerp(minThrowReleaseIntensity, 1f, Mathf.Clamp01(charge01));
            throwReleaseHandMode = handMode;
            throwReleaseItemId = heldItems != null ? heldItems.DisplayedItemId : string.Empty;
            throwReleaseConfig = heldItems != null
                ? heldItems.GetResolvedHoldConfig()
                : ResolvedHoldConfig.AutoCalculate(
                    twoHanded ? ItemHoldStyle.CarryHeavyTwoHand : ItemHoldStyle.CarrySmall,
                    0.3f,
                    Vector3.one * 0.2f);
            throwReleaseConfig.HandMode = handMode;

            // Cache left hand target in aim-local space so two-handed throws still push both arms after the item leaves the hand.
            throwReleaseHasLeftHand = false;
            if (twoHanded && hasLeftArm)
            {
                GetLookFrame(in throwReleaseConfig, out Vector3 lookOrigin, out Quaternion aimRotation, out _);
                Quaternion invAim = Quaternion.Inverse(aimRotation);
                Transform leftGrip = heldItems != null ? heldItems.LeftGripTarget : null;

                if (leftGrip != null && leftGrip.gameObject.activeInHierarchy)
                {
                    throwReleaseLeftBaseLocalPos = invAim * (leftGrip.position - lookOrigin) - throwReleaseStartPosOffset;
                    throwReleaseLeftBaseLocalRot = invAim * leftGrip.rotation;
                    throwReleaseHasLeftHand = true;
                }
                else
                {
                    Vector3 mirroredPos = throwReleaseConfig.PositionOffset + defaultGripOffset;
                    mirroredPos.x = -Mathf.Abs(mirroredPos.x);
                    throwReleaseLeftBaseLocalPos = mirroredPos;
                    throwReleaseLeftBaseLocalRot = Quaternion.Euler(throwReleaseConfig.RotationOffset);
                    throwReleaseHasLeftHand = true;
                }
            }
        }

        /// <summary>
        /// Clears all procedural throw wind-up and follow-through state immediately.
        /// </summary>
        public void ResetThrowAnimation()
        {
            throwChargeActive = false;
            throwChargeElapsed = 0f;
            currentThrowChargeAlpha = 0f;
            isThrowFollowThrough = false;
            throwReleaseSawEmpty = false;
            throwReleaseElapsed = 0f;
            throwReleaseHasLeftHand = false;
            throwReleaseItemId = string.Empty;
            currentThrowLeftPosDelta = Vector3.zero;
            currentThrowLeftRotDelta = Vector3.zero;
            currentThrowLeftElbowDelta = Vector3.zero;
        }

        /// <summary>
        /// Forces the procedural finger wrapper to re-solve finger contacts on the next LateUpdate.
        /// </summary>
        public void RequestFingerRewrap()
        {
            fingerWrapDirty = true;
            leftFingerSolved = false;
        }

        private void LateUpdate()
        {
            if (heldItems == null)
                return;

            bool isDowned = movementController != null && movementController.IsDowned;
            bool legacyAnimationOnly = !heldItems.UseProceduralArmRig && heldItems.UsesHoldAnimation;
            if (legacyAnimationOnly || heldItems.IsPickingUp || heldItems.IsDropping || isDowned)
            {
                currentWeight = 0f;
                leftArmWeight = 0f;
                targetInitialized = false;
                lookAngleInitialized = false;
                currentWallPullback = 0f;
                ResetThrowAnimation();
                return;
            }

            float dt = Time.deltaTime;
            bool isHolding = heldItems.IsHolding;

            // Cancel follow-through immediately if the player equips another item.
            if (isThrowFollowThrough)
            {
                if (!isHolding)
                {
                    throwReleaseSawEmpty = true;
                }
                else if (throwReleaseSawEmpty || heldItems.DisplayedItemId != throwReleaseItemId)
                {
                    isThrowFollowThrough = false;
                    throwReleaseSawEmpty = false;
                    throwReleaseElapsed = 0f;
                }
            }

            if (isThrowFollowThrough)
            {
                throwReleaseElapsed += dt;
                if (throwReleaseElapsed >= throwFollowThroughDuration)
                {
                    isThrowFollowThrough = false;
                    throwReleaseSawEmpty = false;
                    throwReleaseElapsed = 0f;
                }
            }

            float desiredWeight;
            float activeBlendSpeed = blendSpeed;
            if (isHolding && !isThrowFollowThrough)
            {
                desiredWeight = 1f;
            }
            else if (isThrowFollowThrough)
            {
                float normTime = Mathf.Clamp01(throwReleaseElapsed / Mathf.Max(0.05f, throwFollowThroughDuration));
                if (normTime <= throwPeakNormalizedTime)
                {
                    desiredWeight = 1f;
                }
                else
                {
                    float fadeT = (normTime - throwPeakNormalizedTime) / Mathf.Max(0.01f, 1f - throwPeakNormalizedTime);
                    desiredWeight = 1f - Mathf.SmoothStep(0f, 1f, fadeT);
                }

                activeBlendSpeed = Mathf.Max(blendSpeed, 20f);
            }
            else
            {
                desiredWeight = 0f;
            }

            currentWeight = Mathf.MoveTowards(currentWeight, desiredWeight, activeBlendSpeed * dt);

            if (currentWeight <= 0.0001f)
            {
                leftArmWeight = 0f;
                targetInitialized = false;
                lookAngleInitialized = false;
                lastItemId = string.Empty;
                if (!isHolding && !isThrowFollowThrough)
                    currentThrowChargeAlpha = 0f;
                return;
            }

            ResolvedHoldConfig config = isThrowFollowThrough
                ? throwReleaseConfig
                : heldItems.GetResolvedHoldConfig();

            if (!isThrowFollowThrough)
            {
                UpdateEquipTransition(isHolding ? heldItems.DisplayedItemId : string.Empty, in config, dt);
            }
            else
            {
                equipProgress = 1f;
            }

            // Resolve look frame with clamped pitch so looking straight down never pushes items into the torso.
            GetLookFrame(in config, out Vector3 lookOrigin, out Quaternion aimRotation, out Quaternion rawLookRotation);

            Vector3 localPos = config.PositionOffset + defaultGripOffset;
            Vector3 localEuler = config.RotationOffset;

            // Equip transition lift offset.
            float equipRemaining = 1f - Mathf.SmoothStep(0f, 1f, equipProgress);
            localPos += config.EquipLowerOffset * equipRemaining;

            // Procedural throw wind-up and release follow-through offsets.
            EvaluateThrowMotion(
                isHolding,
                in config,
                dt,
                out Vector3 throwPosOffset,
                out Vector3 throwRotOffset,
                out Vector3 throwElbowOffset);

            localPos += throwPosOffset;
            localEuler += throwRotOffset;

            // Local-only procedural motion: camera sway, movement bobbing, and smart wall avoidance.
            Quaternion extraLocalRot = Quaternion.identity;
            if (!heldItems.IsRemoteControlled && !isThrowFollowThrough)
            {
                UpdateCameraSway(rawLookRotation, in config, dt);
                UpdateMovementBobbing(in config, dt);
                UpdateWallAvoidance(lookOrigin, aimRotation, in config, dt);

                localPos += currentSwayOffset + currentBobOffset;
                localPos.z -= currentWallPullback * config.MaxWallPullback;

                extraLocalRot = Quaternion.Euler(config.WallPullbackRotation * currentWallPullback)
                    * Quaternion.Euler(0f, 0f, currentSwayRoll);
            }
            else
            {
                currentWallPullback = 0f;
                currentSwayOffset = Vector3.zero;
                currentBobOffset = Vector3.zero;
                currentSwayRoll = 0f;
            }

            Vector3 rawTargetPos = lookOrigin + aimRotation * localPos;
            if (enableBodyClearance)
                rawTargetPos = EnforceBodyClearance(rawTargetPos, config.ItemClearanceExtent);

            Quaternion rawTargetRot = aimRotation * Quaternion.Euler(localEuler) * extraLocalRot;

            float smoothTime = Mathf.Max(0.005f, config.PositionSmoothTime);
            if (isThrowFollowThrough)
                smoothTime = Mathf.Min(smoothTime, 0.022f);

            if (!targetInitialized)
            {
                smoothedTarget = rawTargetPos;
                smoothedRotation = rawTargetRot;
                targetVelocity = Vector3.zero;
                targetInitialized = true;
            }
            else
            {
                smoothedTarget = Vector3.SmoothDamp(smoothedTarget, rawTargetPos, ref targetVelocity, smoothTime);
                float rotLerp = 1f - Mathf.Exp(-dt / smoothTime);
                smoothedRotation = Quaternion.Slerp(smoothedRotation, rawTargetRot, rotLerp);
            }

            // Solve right arm Two-Bone IK and wrist orientation using canonical hand calibration.
            Vector3 rightHintWorld = transform.TransformPoint(config.RightElbowHintOffset + throwElbowOffset);
            Quaternion animatedRightHand = hand.rotation;
            SolveTwoBoneArm(upperArm, forearm, hand, upperLength, lowerLength, smoothedTarget, rightHintWorld, currentWeight * positionWeight);

            if (config.WristRotationWeight > 0.001f)
            {
                Quaternion desiredRightHand = smoothedRotation
                    * Quaternion.Euler(rightWristAdjustmentEuler)
                    * Quaternion.Inverse(rightHandToCanonical);
                hand.rotation = Quaternion.Slerp(animatedRightHand, desiredRightHand, currentWeight * config.WristRotationWeight);
            }

            // Solve left arm Two-Bone IK for two-handed items after the right hand places the item.
            SolveLeftHandSupport(in config, lookOrigin, aimRotation, dt);

            // Solve (once per item/edit) and apply surface-conforming finger wrapping.
            UpdateFingerWrapping();
        }

        private void EvaluateThrowMotion(
            bool isHolding,
            in ResolvedHoldConfig config,
            float dt,
            out Vector3 posOffset,
            out Vector3 rotOffset,
            out Vector3 elbowOffset)
        {
            posOffset = Vector3.zero;
            rotOffset = Vector3.zero;
            elbowOffset = Vector3.zero;
            currentThrowLeftPosDelta = Vector3.zero;
            currentThrowLeftRotDelta = Vector3.zero;
            currentThrowLeftElbowDelta = Vector3.zero;

            if (!enableThrowAnimation)
                return;

            if (isThrowFollowThrough)
            {
                bool twoHanded = throwReleaseHandMode == HoldHandMode.TwoHanded;
                Vector3 peakPos = (twoHanded ? twoHandReleasePosOffset : oneHandReleasePosOffset) * throwReleaseIntensity;
                Vector3 peakRot = (twoHanded ? twoHandReleaseRotOffset : oneHandReleaseRotOffset) * throwReleaseIntensity;
                Vector3 peakElbow = (twoHanded ? twoHandReleaseElbowOffset : oneHandReleaseElbowOffset) * throwReleaseIntensity;

                float normTime = Mathf.Clamp01(throwReleaseElapsed / Mathf.Max(0.05f, throwFollowThroughDuration));
                if (normTime <= throwPeakNormalizedTime)
                {
                    float u = normTime / Mathf.Max(0.01f, throwPeakNormalizedTime);
                    float eased = 1f - (1f - u) * (1f - u) * (1f - u);
                    posOffset = Vector3.LerpUnclamped(throwReleaseStartPosOffset, peakPos, eased);
                    rotOffset = Vector3.LerpUnclamped(throwReleaseStartRotOffset, peakRot, eased);
                    elbowOffset = Vector3.LerpUnclamped(throwReleaseStartElbowOffset, peakElbow, eased);
                }
                else
                {
                    float relaxT = (normTime - throwPeakNormalizedTime) / Mathf.Max(0.01f, 1f - throwPeakNormalizedTime);
                    float relax = Mathf.SmoothStep(0f, 1f, relaxT);
                    posOffset = Vector3.Lerp(peakPos, peakPos * 0.55f, relax);
                    rotOffset = Vector3.Lerp(peakRot, peakRot * 0.45f, relax);
                    elbowOffset = Vector3.Lerp(peakElbow, Vector3.zero, relax);
                }

                if (twoHanded)
                {
                    currentThrowLeftPosDelta = new Vector3(-posOffset.x, posOffset.y, posOffset.z);
                    currentThrowLeftRotDelta = new Vector3(rotOffset.x, -rotOffset.y, -rotOffset.z);
                    currentThrowLeftElbowDelta = new Vector3(-elbowOffset.x, elbowOffset.y, elbowOffset.z);
                }

                return;
            }

            if (throwChargeActive && isHolding)
            {
                throwChargeElapsed += dt;
                float raw01 = Mathf.Clamp01(throwChargeElapsed / Mathf.Max(0.05f, throwChargeDuration));
                float curved = 1f - (1f - raw01) * (1f - raw01);
                currentThrowChargeAlpha = Mathf.MoveTowards(currentThrowChargeAlpha, curved, dt * 12f);
            }
            else
            {
                currentThrowChargeAlpha = Mathf.MoveTowards(currentThrowChargeAlpha, 0f, dt * throwWindupReturnSpeed);
            }

            if (currentThrowChargeAlpha <= 0.0001f)
                return;

            bool isTwoHanded = config.HandMode == HoldHandMode.TwoHanded;
            posOffset = (isTwoHanded ? twoHandWindupPosOffset : oneHandWindupPosOffset) * currentThrowChargeAlpha;
            rotOffset = (isTwoHanded ? twoHandWindupRotOffset : oneHandWindupRotOffset) * currentThrowChargeAlpha;
            elbowOffset = (isTwoHanded ? twoHandWindupElbowOffset : oneHandWindupElbowOffset) * currentThrowChargeAlpha;

            if (isTwoHanded)
                currentThrowLeftElbowDelta = new Vector3(-elbowOffset.x, elbowOffset.y, elbowOffset.z);
        }

        private void UpdateFingerWrapping()
        {
            if (!enableFingerWrapping || heldItems == null || !heldItems.IsHolding || heldItems.HeldObject == null)
            {
                fingerSolvedObject = null;
                leftFingerSolved = false;
                return;
            }

            GameObject heldObj = heldItems.HeldObject;
            Transform heldTr = heldObj.transform;
            bool transformMoved = heldObj == fingerSolvedObject
                && ((heldTr.localPosition - lastHeldLocalPos).sqrMagnitude > 0.00000025f
                    || Quaternion.Angle(heldTr.localRotation, lastHeldLocalRot) > 0.1f);

            if (heldObj != fingerSolvedObject || fingerWrapDirty || transformMoved)
            {
                fingerWrapper.SolveHand(isRight: true, heldObj, fingerContactRadius);
                fingerSolvedObject = heldObj;
                lastHeldLocalPos = heldTr.localPosition;
                lastHeldLocalRot = heldTr.localRotation;
                fingerWrapDirty = false;
                leftFingerSolved = false;
            }

            if (leftArmWeight > 0.5f && !leftFingerSolved)
            {
                fingerWrapper.SolveHand(isRight: false, heldObj, fingerContactRadius);
                leftFingerSolved = true;
            }
            else if (leftArmWeight <= 0.01f)
            {
                leftFingerSolved = false;
            }

            fingerWrapper.ApplyHand(isRight: true, currentWeight);
            if (leftArmWeight > 0.001f)
                fingerWrapper.ApplyHand(isRight: false, leftArmWeight);
        }

        private void UpdateEquipTransition(string itemId, in ResolvedHoldConfig config, float dt)
        {
            if (itemId != lastItemId)
            {
                lastItemId = itemId;
                equipProgress = string.IsNullOrEmpty(itemId) ? 1f : 0f;
            }

            equipProgress = Mathf.MoveTowards(equipProgress, 1f, dt / Mathf.Max(0.01f, config.EquipDuration));
        }

        private void GetLookFrame(
            in ResolvedHoldConfig config,
            out Vector3 origin,
            out Quaternion aimRotation,
            out Quaternion rawLookRotation)
        {
            Transform look = heldItems.LookTransform;
            if (look != null)
            {
                origin = look.position;
                rawLookRotation = look.rotation;

                Vector3 flatForward = Vector3.ProjectOnPlane(look.forward, transform.up);
                if (flatForward.sqrMagnitude < 0.0001f)
                    flatForward = transform.forward;

                Quaternion levelRotation = Quaternion.LookRotation(flatForward.normalized, transform.up);
                float rawPitch = NormalizeAngle(rawLookRotation.eulerAngles.x);
                float clampedPitch = Mathf.Clamp(rawPitch, -config.MaxUpwardPitch, config.MaxDownwardPitch) * config.PitchFollowWeight;
                aimRotation = levelRotation * Quaternion.Euler(clampedPitch, 0f, 0f);
                return;
            }

            origin = transform.TransformPoint(fallbackLookAnchorOffset);
            rawLookRotation = transform.rotation;
            aimRotation = transform.rotation;
        }

        /// <summary>
        /// Keeps the held target outside a vertical clearance cylinder around the character torso
        /// so wall pullback, sway, or large items never clip into the player's chest or camera.
        /// </summary>
        private Vector3 EnforceBodyClearance(Vector3 worldTarget, float itemClearanceExtent)
        {
            Vector3 local = transform.InverseTransformPoint(worldTarget);
            float minRadius = bodyClearanceRadius + itemClearanceExtent + bodyClearanceMargin;

            // Keep the target in front of the torso plane and outside the radial clearance cylinder.
            if (local.z < 0.05f)
                local.z = 0.05f;

            float horizSqr = local.x * local.x + local.z * local.z;
            if (horizSqr < minRadius * minRadius)
            {
                float horizDist = Mathf.Sqrt(horizSqr);
                if (horizDist < 0.0001f)
                {
                    local.x = 0f;
                    local.z = minRadius;
                }
                else
                {
                    float scale = minRadius / horizDist;
                    local.x *= scale;
                    local.z *= scale;
                }
            }

            return transform.TransformPoint(local);
        }

        private void UpdateCameraSway(Quaternion lookRotation, in ResolvedHoldConfig config, float dt)
        {
            Vector3 euler = lookRotation.eulerAngles;
            float yaw = euler.y;
            float pitch = NormalizeAngle(euler.x);

            if (!lookAngleInitialized)
            {
                lastLookYaw = yaw;
                lastLookPitch = pitch;
                lookAngleInitialized = true;
                return;
            }

            float deltaYaw = Mathf.DeltaAngle(lastLookYaw, yaw);
            float deltaPitch = Mathf.DeltaAngle(lastLookPitch, pitch);
            lastLookYaw = yaw;
            lastLookPitch = pitch;

            Vector3 targetSway = new Vector3(
                Mathf.Clamp(-deltaYaw * config.SwayAmount.x, -config.SwayMaxOffset.x, config.SwayMaxOffset.x),
                Mathf.Clamp(deltaPitch * config.SwayAmount.y, -config.SwayMaxOffset.y, config.SwayMaxOffset.y),
                0f);

            currentSwayOffset = Vector3.SmoothDamp(currentSwayOffset, targetSway, ref swayVelocity, config.SwaySmoothTime);

            float targetRoll = Mathf.Clamp(-deltaYaw * config.SwayRotationAmount, -config.SwayMaxRotation, config.SwayMaxRotation);
            currentSwayRoll = Mathf.SmoothDamp(currentSwayRoll, targetRoll, ref swayRollVelocity, config.SwaySmoothTime);
        }

        private void UpdateMovementBobbing(in ResolvedHoldConfig config, float dt)
        {
            float speed = movementController != null ? movementController.CurrentAnimatorSpeed : 0f;
            bool grounded = movementController == null || movementController.IsGrounded;

            Vector3 targetBob = Vector3.zero;
            if (grounded && speed > 0.05f && config.BobFrequency > 0f)
            {
                float mult = speed > 1.5f ? config.SprintBobMultiplier : 1f;
                bobPhase += dt * config.BobFrequency * mult;
                float weight = Mathf.Clamp01(speed);
                targetBob.x = Mathf.Cos(bobPhase * 0.5f) * config.BobAmplitude.x * mult * weight;
                targetBob.y = Mathf.Abs(Mathf.Sin(bobPhase)) * config.BobAmplitude.y * mult * weight;
            }
            else
            {
                bobPhase = 0f;
            }

            float lerp = 1f - Mathf.Exp(-10f * dt);
            currentBobOffset = Vector3.Lerp(currentBobOffset, targetBob, lerp);
        }

        private void UpdateWallAvoidance(Vector3 origin, Quaternion aimRotation, in ResolvedHoldConfig config, float dt)
        {
            if (!config.EnableWallAvoidance)
            {
                currentWallPullback = Mathf.MoveTowards(currentWallPullback, 0f, wallPullbackSmoothSpeed * dt);
                return;
            }

            float checkDist = config.WallCheckDistance;
            float checkRadius = config.WallCheckRadius;
            Vector3 direction = aimRotation * Vector3.forward;

            int hitCount = Physics.SphereCastNonAlloc(
                origin,
                checkRadius,
                direction,
                wallHits,
                checkDist,
                wallAvoidanceMask,
                QueryTriggerInteraction.Ignore);

            float closestDist = checkDist;
            bool hitWall = false;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = wallHits[i].collider;
                if (col == null || col.transform.IsChildOf(transform))
                    continue;

                if (wallHits[i].distance < closestDist)
                {
                    closestDist = wallHits[i].distance;
                    hitWall = true;
                }
            }

            float targetPullback = hitWall ? 1f - Mathf.Clamp01(closestDist / checkDist) : 0f;
            float lerp = 1f - Mathf.Exp(-wallPullbackSmoothSpeed * dt);
            currentWallPullback = Mathf.Lerp(currentWallPullback, targetPullback, lerp);
        }

        private void SolveLeftHandSupport(
            in ResolvedHoldConfig config,
            Vector3 lookOrigin,
            Quaternion aimRotation,
            float dt)
        {
            if (isThrowFollowThrough && throwReleaseHandMode == HoldHandMode.TwoHanded && hasLeftArm && throwReleaseHasLeftHand)
            {
                leftArmWeight = Mathf.MoveTowards(leftArmWeight, currentWeight, Mathf.Max(leftHandBlendSpeed, 20f) * dt);
                if (leftArmWeight <= 0.0001f)
                    return;

                Vector3 leftTargetWorld = lookOrigin + aimRotation * (throwReleaseLeftBaseLocalPos + currentThrowLeftPosDelta);
                if (enableBodyClearance)
                    leftTargetWorld = EnforceBodyClearance(leftTargetWorld, config.ItemClearanceExtent);

                Vector3 leftHintWorld = transform.TransformPoint(config.LeftElbowHintOffset + currentThrowLeftElbowDelta);
                Quaternion animatedLeftHand = leftHand.rotation;
                SolveTwoBoneArm(
                    leftUpperArm,
                    leftForearm,
                    leftHand,
                    leftUpperLength,
                    leftLowerLength,
                    leftTargetWorld,
                    leftHintWorld,
                    leftArmWeight * positionWeight);

                if (config.LeftWristRotationWeight > 0.001f)
                {
                    Quaternion targetLeftRot = aimRotation * throwReleaseLeftBaseLocalRot * Quaternion.Euler(currentThrowLeftRotDelta);
                    Quaternion desiredLeftHand = targetLeftRot
                        * Quaternion.Euler(leftWristAdjustmentEuler)
                        * Quaternion.Inverse(leftHandToCanonical);
                    leftHand.rotation = Quaternion.Slerp(animatedLeftHand, desiredLeftHand, leftArmWeight * config.LeftWristRotationWeight);
                }

                return;
            }

            Transform leftGrip = heldItems.LeftGripTarget;
            bool wantsTwoHanded = hasLeftArm
                && config.HandMode == HoldHandMode.TwoHanded
                && leftGrip != null
                && leftGrip.gameObject.activeInHierarchy
                && heldItems.IsHolding;

            float desiredLeftWeight = wantsTwoHanded ? currentWeight : 0f;
            leftArmWeight = Mathf.MoveTowards(leftArmWeight, desiredLeftWeight, leftHandBlendSpeed * dt);
            if (leftArmWeight <= 0.0001f || leftGrip == null)
                return;

            Vector3 activeLeftHintWorld = transform.TransformPoint(config.LeftElbowHintOffset + currentThrowLeftElbowDelta);
            Quaternion activeAnimatedLeftHand = leftHand.rotation;
            SolveTwoBoneArm(
                leftUpperArm,
                leftForearm,
                leftHand,
                leftUpperLength,
                leftLowerLength,
                leftGrip.position,
                activeLeftHintWorld,
                leftArmWeight * positionWeight);

            if (config.LeftWristRotationWeight > 0.001f)
            {
                Quaternion desiredLeftHand = leftGrip.rotation
                    * Quaternion.Euler(leftWristAdjustmentEuler)
                    * Quaternion.Inverse(leftHandToCanonical);
                leftHand.rotation = Quaternion.Slerp(activeAnimatedLeftHand, desiredLeftHand, leftArmWeight * config.LeftWristRotationWeight);
            }
        }

        private void SolveTwoBoneArm(
            Transform upper,
            Transform lower,
            Transform end,
            float upperLen,
            float lowerLen,
            Vector3 target,
            Vector3 hint,
            float weight)
        {
            if (weight <= 0.0001f)
                return;

            Quaternion animatedUpper = upper.rotation;
            Quaternion animatedLower = lower.rotation;

            Vector3 root = upper.position;
            Vector3 toTarget = target - root;
            float distance = toTarget.magnitude;
            if (distance < 0.0001f)
                return;

            float minimumReach = Mathf.Abs(upperLen - lowerLen) + 0.001f;
            float maximumReach = (upperLen + lowerLen) * 0.98f;
            float clampedDistance = Mathf.Clamp(distance, minimumReach, maximumReach);
            Vector3 direction = toTarget / distance;
            Vector3 planeNormal = Vector3.Cross(direction, hint - root).normalized;
            if (planeNormal.sqrMagnitude < 0.0001f)
                planeNormal = Vector3.Cross(direction, transform.up).normalized;

            Vector3 bendDirection = Vector3.Cross(planeNormal, direction).normalized;
            float along = (upperLen * upperLen + clampedDistance * clampedDistance - lowerLen * lowerLen)
                / (2f * clampedDistance);
            float height = Mathf.Sqrt(Mathf.Max(0f, upperLen * upperLen - along * along));
            Vector3 elbowTarget = root + direction * along + bendDirection * height;

            RotateBoneToward(upper, lower.position - upper.position, elbowTarget - upper.position);
            RotateBoneToward(lower, end.position - lower.position, target - lower.position);

            Quaternion solvedUpper = upper.rotation;
            Quaternion solvedLower = lower.rotation;
            upper.rotation = Quaternion.Slerp(animatedUpper, solvedUpper, weight);
            lower.rotation = Quaternion.Slerp(animatedLower, solvedLower, weight);
        }

        private static void RotateBoneToward(Transform bone, Vector3 currentDirection, Vector3 targetDirection)
        {
            if (currentDirection.sqrMagnitude < 0.000001f || targetDirection.sqrMagnitude < 0.000001f)
                return;
            bone.rotation = Quaternion.FromToRotation(currentDirection, targetDirection) * bone.rotation;
        }

        private static float NormalizeAngle(float angle)
        {
            if (angle > 180f)
                angle -= 360f;
            return angle;
        }
    }
}
