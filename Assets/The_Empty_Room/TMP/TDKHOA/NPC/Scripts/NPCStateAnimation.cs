using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace TER.TDKHOA.NPC
{
    [MovedFrom(true, sourceNamespace: "TER.TDKHOA.NPC", sourceAssembly: "Assembly-CSharp", sourceClassName: "NPCEmotionAnimation")]
    public class NPCStateAnimation : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField, Min(0f)] private float fadeDuration = 0.15f;

        [Header("Animation State Names (Base Layer)")]
        [SerializeField] private string idleState = "Idle";
        [SerializeField] private string arguingState = "Arguing";
        [SerializeField] private string happyState = "Happy";
        [SerializeField] private string sadState = "Sad";
        [SerializeField] private string angryState = "Angry";

        [Header("Talking Variations (Base Layer State Names)")]
        [SerializeField] private string[] talkingStates = new string[0];

        private bool CanAnimate => animator != null && animator.isActiveAndEnabled &&
            animator.runtimeAnimatorController != null;

        private void Awake()
        {
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
        }

        // public void PlayHappy() => PlayState("Happy");
        // public void PlaySad() => PlayState("Sad");
        // public void PlayAngry() => PlayState("Angry");
        // public void ReturnToIdle() => PlayState("Idle");
        public void PlayHappy() => PlayState(happyState);
        public void PlaySad() => PlayState(sadState);
        public void PlayAngry() => PlayState(angryState);
        public void ReturnToIdle() => PlayState(idleState);
        public void PlayArguing() => PlayState(arguingState);

        public void PlayTalking()
        {
            if (!CanAnimate)
                return;

            var validStates = new List<string>();
            if (talkingStates != null)
            {
                foreach (string stateName in talkingStates)
                {
                    if (string.IsNullOrWhiteSpace(stateName))
                        continue;
                    string candidate = stateName.Trim();
                    if (HasState(candidate) && !validStates.Contains(candidate))
                        validStates.Add(candidate);
                }
            }

            if (validStates.Count == 0)
            {
                ReturnToIdle();
                return;
            }
            PlayState(validStates[Random.Range(0, validStates.Count)]);
        }

        private int StateHash(string stateName) =>
            Animator.StringToHash("Base Layer." + stateName.Trim());

        private bool HasState(string stateName) =>
            !string.IsNullOrWhiteSpace(stateName) && animator.HasState(0, StateHash(stateName));

        private void PlayState(string stateName)
        {
            if (!CanAnimate)
                return;
            if (!HasState(stateName))
            {
                Debug.LogWarning($"{name}: Missing Base Layer state '{stateName}'; falling back to Idle.", this);
                stateName = idleState;
            }
            if (!HasState(stateName))
                return;
            animator.SetFloat("Speed", 0f);
            animator.CrossFadeInFixedTime(StateHash(stateName), fadeDuration, 0, 0f);
        }

        /* Previous animation playback.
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
        */
    }
}
