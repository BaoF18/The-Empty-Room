using UnityEngine;

namespace TER.TDKHOA.NPC
{
    public class NPCEmotionAnimation : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField, Min(0f)] private float fadeDuration = 0.15f;

        private void Awake()
        {
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
        }

        public void PlayHappy() => PlayState("Happy");
        public void PlaySad() => PlayState("Sad");
        public void PlayAngry() => PlayState("Angry");
        public void ReturnToIdle() => PlayState("Idle");

        private void PlayState(string stateName)
        {
            if (animator == null || !animator.isActiveAndEnabled ||
                animator.runtimeAnimatorController == null)
                return;

            int stateId = Animator.StringToHash("Base Layer." + stateName);

            if (!animator.HasState(0, stateId))
            {
                Debug.LogWarning(
                    $"Animator thiếu state Base Layer.{stateName}.", this);
                        // Bắt đầu lại clip kể cả khi chọn cùng cảm xúc liên tiếp.
                return;
            }

            animator.SetFloat("Speed", 0f);

            // Bắt đầu lại clip kể cả khi chọn cùng cảm xúc liên tiếp.
            animator.CrossFadeInFixedTime(
                stateId, fadeDuration, 0, 0f);
        }
    }
}