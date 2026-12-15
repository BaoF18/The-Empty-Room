using UnityEngine;

namespace TER.Items
{
    public enum HoldHandMode
    {
        OneHandRight = 0,
        TwoHanded = 1
    }

    public enum GripPoseType
    {
        Default = 0,
        Cylinder = 1,
        Flat = 2,
        Pinch = 3,
        Box = 4
    }

    public enum ItemHoldStyle
    {
        Auto = 0,
        ToolForward = 1,
        InspectView = 2,
        CarrySmall = 3,
        CarryHeavyTwoHand = 4
    }

    public enum ItemForwardAxis
    {
        PlusZ = 0,
        MinusZ = 1,
        PlusX = 2,
        MinusX = 3,
        PlusY = 4,
        MinusY = 5
    }

    /// <summary>
    /// Lightweight resolved runtime hold parameters (zero GC allocation).
    /// Produced either from an explicit ItemHoldProfile override or auto-calculated
    /// from the item's measured physical bounds and basic ItemDefinition settings.
    /// </summary>
    public struct ResolvedHoldConfig
    {
        public HoldHandMode HandMode;
        public GripPoseType GripType;

        public Vector3 PositionOffset;
        public Vector3 RotationOffset;
        public float PitchFollowWeight;
        public float WristRotationWeight;
        public Vector3 RightElbowHintOffset;
        public Vector3 LeftElbowHintOffset;
        public float LeftWristRotationWeight;

        public float EquipDuration;
        public Vector3 EquipLowerOffset;

        public float PositionSmoothTime;
        public Vector2 SwayAmount;
        public Vector2 SwayMaxOffset;
        public float SwaySmoothTime;
        public float SwayRotationAmount;
        public float SwayMaxRotation;

        public float BobFrequency;
        public Vector2 BobAmplitude;
        public float SprintBobMultiplier;

        public bool EnableWallAvoidance;
        public float WallCheckDistance;
        public float WallCheckRadius;
        public float MaxWallPullback;
        public Vector3 WallPullbackRotation;

        // Self-clipping clearance derived from item physical size.
        public float ItemClearanceExtent;
        public float MaxDownwardPitch;
        public float MaxUpwardPitch;

        public static Quaternion GetForwardAxisRotation(ItemForwardAxis axis)
        {
            switch (axis)
            {
                case ItemForwardAxis.MinusZ: return Quaternion.Euler(0f, 180f, 0f);
                case ItemForwardAxis.PlusX: return Quaternion.Euler(0f, -90f, 0f);
                case ItemForwardAxis.MinusX: return Quaternion.Euler(0f, 90f, 0f);
                case ItemForwardAxis.PlusY: return Quaternion.Euler(90f, 0f, 0f);
                case ItemForwardAxis.MinusY: return Quaternion.Euler(-90f, 0f, 0f);
                default: return Quaternion.identity;
            }
        }

        public static ResolvedHoldConfig FromProfile(ItemHoldProfile profile, Vector3 physicalSize)
        {
            float halfExtent = Mathf.Clamp(physicalSize.magnitude * 0.35f, 0.04f, 0.35f);
            return new ResolvedHoldConfig
            {
                HandMode = profile.HandMode,
                GripType = profile.GripType,
                PositionOffset = profile.PositionOffset,
                RotationOffset = profile.RotationOffset,
                PitchFollowWeight = profile.PitchFollowWeight,
                WristRotationWeight = profile.WristRotationWeight,
                RightElbowHintOffset = profile.RightElbowHintOffset,
                LeftElbowHintOffset = profile.LeftElbowHintOffset,
                LeftWristRotationWeight = profile.LeftWristRotationWeight,
                EquipDuration = profile.EquipDuration,
                EquipLowerOffset = profile.EquipLowerOffset,
                PositionSmoothTime = profile.PositionSmoothTime,
                SwayAmount = profile.SwayAmount,
                SwayMaxOffset = profile.SwayMaxOffset,
                SwaySmoothTime = profile.SwaySmoothTime,
                SwayRotationAmount = profile.SwayRotationAmount,
                SwayMaxRotation = profile.SwayMaxRotation,
                BobFrequency = profile.BobFrequency,
                BobAmplitude = profile.BobAmplitude,
                SprintBobMultiplier = profile.SprintBobMultiplier,
                EnableWallAvoidance = profile.EnableWallAvoidance,
                WallCheckDistance = profile.WallCheckDistance,
                WallCheckRadius = profile.WallCheckRadius,
                MaxWallPullback = profile.MaxWallPullback,
                WallPullbackRotation = profile.WallPullbackRotation,
                ItemClearanceExtent = halfExtent,
                MaxDownwardPitch = 50f,
                MaxUpwardPitch = 65f
            };
        }

        /// <summary>
        /// Automatically calculates hold pose, hand mode, grip type, motion feel,
        /// and wall/body clearance from measured physical bounds and basic item settings.
        /// </summary>
        public static ResolvedHoldConfig AutoCalculate(ItemHoldStyle style, float weight, Vector3 physicalSize)
        {
            float w = Mathf.Clamp01(weight);
            float sx = Mathf.Max(0.02f, physicalSize.x);
            float sy = Mathf.Max(0.02f, physicalSize.y);
            float sz = Mathf.Max(0.02f, physicalSize.z);
            float maxDim = Mathf.Max(sx, Mathf.Max(sy, sz));
            float minDim = Mathf.Min(sx, Mathf.Min(sy, sz));
            float halfDepth = sz * 0.5f;
            float halfWidth = sx * 0.5f;
            float radiusApprox = Mathf.Clamp(physicalSize.magnitude * 0.35f, 0.04f, 0.35f);

            // Resolve Auto style from physical proportions.
            ItemHoldStyle resolvedStyle = style;
            if (resolvedStyle == ItemHoldStyle.Auto)
            {
                if (sx >= 0.32f || (maxDim >= 0.42f && minDim >= 0.14f))
                    resolvedStyle = ItemHoldStyle.CarryHeavyTwoHand;
                else if (maxDim >= 0.24f && minDim <= maxDim * 0.35f)
                    resolvedStyle = ItemHoldStyle.ToolForward;
                else if (minDim <= maxDim * 0.28f && maxDim >= 0.16f)
                    resolvedStyle = ItemHoldStyle.InspectView;
                else
                    resolvedStyle = ItemHoldStyle.CarrySmall;
            }

            // Infer hand mode and finger grip pose.
            HoldHandMode handMode = resolvedStyle == ItemHoldStyle.CarryHeavyTwoHand
                ? HoldHandMode.TwoHanded
                : HoldHandMode.OneHandRight;

            GripPoseType gripType;
            if (handMode == HoldHandMode.TwoHanded)
                gripType = GripPoseType.Box;
            else if (resolvedStyle == ItemHoldStyle.InspectView)
                gripType = GripPoseType.Flat;
            else if (resolvedStyle == ItemHoldStyle.ToolForward)
                gripType = GripPoseType.Cylinder;
            else if (maxDim <= 0.14f)
                gripType = GripPoseType.Pinch;
            else
                gripType = GripPoseType.Cylinder;

            // Compute base target pose relative to the look transform, scaling forward distance by item size.
            Vector3 posOffset;
            Vector3 rotOffset;
            float pitchWeight;
            Vector3 rightElbow = new Vector3(0.32f, -0.35f, -0.15f);
            Vector3 leftElbow = new Vector3(-0.32f, -0.35f, -0.15f);

            switch (resolvedStyle)
            {
                case ItemHoldStyle.ToolForward:
                    posOffset = new Vector3(0.24f, -0.20f, 0.42f + halfDepth * 0.55f);
                    rotOffset = Vector3.zero;
                    pitchWeight = 1f;
                    break;

                case ItemHoldStyle.InspectView:
                    posOffset = new Vector3(0.16f, -0.18f, 0.36f + halfDepth * 0.6f);
                    rotOffset = new Vector3(-18f, -14f, 0f);
                    pitchWeight = 0.85f;
                    break;

                case ItemHoldStyle.CarryHeavyTwoHand:
                    // Right hand sits on the right edge of the item while the item stays centered.
                    posOffset = new Vector3(Mathf.Clamp(halfWidth, 0.12f, 0.26f), -0.24f, 0.44f + halfDepth * 0.75f);
                    rotOffset = new Vector3(6f, 0f, 0f);
                    pitchWeight = 0.65f;
                    rightElbow = new Vector3(0.38f, -0.32f, -0.12f);
                    leftElbow = new Vector3(-0.38f, -0.32f, -0.12f);
                    break;

                default: // CarrySmall
                    posOffset = new Vector3(0.25f, -0.23f, 0.40f + halfDepth * 0.5f);
                    rotOffset = new Vector3(5f, -8f, 0f);
                    pitchWeight = 0.9f;
                    break;
            }

            // Clamp forward distance within natural human arm reach.
            posOffset.z = Mathf.Clamp(posOffset.z, 0.34f, 0.62f);

            // Derive inertia, sway, bobbing, and equip speed from the single Weight slider.
            float smoothTime = Mathf.Lerp(0.035f, 0.11f, w);
            float equipDuration = Mathf.Lerp(0.16f, 0.36f, w);
            Vector2 swayAmount = new Vector2(Mathf.Lerp(0.008f, 0.022f, w), Mathf.Lerp(0.007f, 0.018f, w));
            Vector2 swayMax = new Vector2(Mathf.Lerp(0.035f, 0.075f, w), Mathf.Lerp(0.03f, 0.06f, w));
            float swayRot = Mathf.Lerp(1.0f, 2.8f, w);
            float swayMaxRot = Mathf.Lerp(4f, 10f, w);

            float bobFreq = Mathf.Lerp(8.2f, 6.2f, w);
            Vector2 bobAmp = new Vector2(Mathf.Lerp(0.009f, 0.018f, w), Mathf.Lerp(0.01f, 0.022f, w));

            float wallDist = Mathf.Clamp(posOffset.z + halfDepth + 0.18f, 0.55f, 0.95f);
            float wallRadius = Mathf.Clamp(radiusApprox * 0.65f, 0.07f, 0.18f);

            return new ResolvedHoldConfig
            {
                HandMode = handMode,
                GripType = gripType,
                PositionOffset = posOffset,
                RotationOffset = rotOffset,
                PitchFollowWeight = pitchWeight,
                WristRotationWeight = 1f,
                RightElbowHintOffset = rightElbow,
                LeftElbowHintOffset = leftElbow,
                LeftWristRotationWeight = 1f,
                EquipDuration = equipDuration,
                EquipLowerOffset = new Vector3(0f, Mathf.Lerp(-0.14f, -0.24f, w), -0.08f),
                PositionSmoothTime = smoothTime,
                SwayAmount = swayAmount,
                SwayMaxOffset = swayMax,
                SwaySmoothTime = Mathf.Lerp(0.06f, 0.13f, w),
                SwayRotationAmount = swayRot,
                SwayMaxRotation = swayMaxRot,
                BobFrequency = bobFreq,
                BobAmplitude = bobAmp,
                SprintBobMultiplier = 1.45f,
                EnableWallAvoidance = true,
                WallCheckDistance = wallDist,
                WallCheckRadius = wallRadius,
                MaxWallPullback = Mathf.Clamp(0.22f + halfDepth * 0.35f, 0.18f, 0.35f),
                WallPullbackRotation = handMode == HoldHandMode.TwoHanded
                    ? new Vector3(-22f, 0f, 0f)
                    : new Vector3(-20f, -16f, 8f),
                ItemClearanceExtent = Mathf.Max(halfDepth, radiusApprox * 0.7f),
                MaxDownwardPitch = handMode == HoldHandMode.TwoHanded ? 42f : 52f,
                MaxUpwardPitch = 65f
            };
        }
    }

    /// <summary>
    /// Optional manual override for procedural holding configuration.
    /// Leave unassigned on ItemDefinition to let the system auto-calculate from mesh bounds.
    /// </summary>
    [CreateAssetMenu(fileName = "ItemHoldProfile", menuName = "TER/Items/Item Hold Profile")]
    public class ItemHoldProfile : ScriptableObject
    {
        [Header("Hand & Finger Pose")]
        public HoldHandMode HandMode = HoldHandMode.OneHandRight;
        public GripPoseType GripType = GripPoseType.Default;

        [Header("Pose & Aim")]
        [Tooltip("Target hand position offset in the look transform's local space.")]
        public Vector3 PositionOffset = new Vector3(0.24f, -0.22f, 0.45f);
        [Tooltip("Target hand rotation offset (Euler) relative to the look transform.")]
        public Vector3 RotationOffset = Vector3.zero;
        [Range(0f, 1f)]
        [Tooltip("How strongly the held pose follows camera pitch (0 = level with body, 1 = full camera pitch).")]
        public float PitchFollowWeight = 1f;
        [Range(0f, 1f)]
        [Tooltip("Blend weight for aligning the right wrist rotation to the target orientation.")]
        public float WristRotationWeight = 1f;
        [Tooltip("Right elbow pole hint offset in the player's local space.")]
        public Vector3 RightElbowHintOffset = new Vector3(0.32f, -0.35f, -0.15f);
        [Tooltip("Left elbow pole hint offset in the player's local space (used in TwoHanded mode).")]
        public Vector3 LeftElbowHintOffset = new Vector3(-0.32f, -0.35f, -0.15f);
        [Range(0f, 1f)]
        [Tooltip("Blend weight for aligning the left wrist rotation to LeftHandGrip (used in TwoHanded mode).")]
        public float LeftWristRotationWeight = 1f;

        [Header("Equip Transition")]
        [Min(0.01f)]
        public float EquipDuration = 0.22f;
        [Tooltip("Offset applied at the start of an equip transition before blending into the hold pose.")]
        public Vector3 EquipLowerOffset = new Vector3(0f, -0.18f, -0.08f);

        [Header("Weight & Camera Sway")]
        [Min(0.005f)]
        [Tooltip("Smoothing time for hand target tracking. Larger values feel heavier.")]
        public float PositionSmoothTime = 0.055f;
        public Vector2 SwayAmount = new Vector2(0.012f, 0.01f);
        public Vector2 SwayMaxOffset = new Vector2(0.05f, 0.04f);
        [Min(0.01f)]
        public float SwaySmoothTime = 0.08f;
        public float SwayRotationAmount = 1.5f;
        public float SwayMaxRotation = 6f;

        [Header("Movement Bobbing")]
        [Min(0f)]
        public float BobFrequency = 7.5f;
        public Vector2 BobAmplitude = new Vector2(0.012f, 0.014f);
        [Min(1f)]
        public float SprintBobMultiplier = 1.45f;

        [Header("Anti-Wall Clipping")]
        public bool EnableWallAvoidance = true;
        [Min(0.05f)]
        public float WallCheckDistance = 0.65f;
        [Min(0.02f)]
        public float WallCheckRadius = 0.09f;
        [Min(0f)]
        public float MaxWallPullback = 0.25f;
        [Tooltip("Additional local Euler rotation applied as the item pulls back from a wall.")]
        public Vector3 WallPullbackRotation = new Vector3(-18f, -12f, 0f);
    }
}
