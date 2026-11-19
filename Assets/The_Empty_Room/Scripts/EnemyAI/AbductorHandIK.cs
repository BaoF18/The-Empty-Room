using UnityEngine;

namespace TER.EnemyAI
{
    /// <summary>
    /// Humanoid hand IK for <see cref="AbductorEnemy"/>.
    /// Must live on the same GameObject as the Animator, and that layer needs IK Pass enabled.
    /// AbductorEnemy adds this at runtime when it is missing.
    /// Animation events GrabImpact and AttackFinished are forwarded from here, because Unity
    /// only sends clip events to the Animator object.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class AbductorHandIK : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float blendDuration = 0.2f;

        private Animator animator;
        private AbductorEnemy owner;
        private Transform leftGrip;
        private Transform rightGrip;
        private float weight;
        private float weightTarget;

        public float BlendDuration
        {
            get => blendDuration;
            set => blendDuration = Mathf.Max(0f, value);
        }

        private void Awake()
        {
            animator = GetComponent<Animator>();
            owner = GetComponentInParent<AbductorEnemy>();
            // Clip events must still fire while the mesh is hidden.
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        public void Grab(Transform left, Transform right)
        {
            leftGrip = left;
            rightGrip = right;
            weightTarget = left != null || right != null ? 1f : 0f;
        }

        public void Release()
        {
            weightTarget = 0f;
        }

        private void Update()
        {
            float step = blendDuration <= 0.0001f ? 1f : Time.deltaTime / blendDuration;
            weight = Mathf.MoveTowards(weight, weightTarget, step);
            if (weight <= 0f && weightTarget <= 0f)
            {
                leftGrip = null;
                rightGrip = null;
            }
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (animator == null) return;

            ApplyHand(AvatarIKGoal.LeftHand, leftGrip);
            ApplyHand(AvatarIKGoal.RightHand, rightGrip);
        }

        private void ApplyHand(AvatarIKGoal goal, Transform grip)
        {
            float handWeight = grip != null ? weight : 0f;
            animator.SetIKPositionWeight(goal, handWeight);
            animator.SetIKRotationWeight(goal, handWeight);
            if (grip == null || handWeight <= 0f) return;

            animator.SetIKPosition(goal, grip.position);
            animator.SetIKRotation(goal, grip.rotation);
        }

        // Called by Animation Events on the Jump Attack clip.
        public void GrabImpact()
        {
            if (owner == null) owner = GetComponentInParent<AbductorEnemy>();
            if (owner != null) owner.GrabImpact();
        }

        public void AttackFinished()
        {
            if (owner == null) owner = GetComponentInParent<AbductorEnemy>();
            if (owner != null) owner.AttackFinished();
        }
    }
}
