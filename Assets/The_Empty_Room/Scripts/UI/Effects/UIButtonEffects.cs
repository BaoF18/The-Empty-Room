using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TER.UI.Effects
{
    /// <summary>
    /// Modular UI button effect host. Dispatches pointer lifecycle events only to
    /// the effects added to its list in the Inspector (no Update loop, no unused coroutines).
    /// All actual animations are implemented in UITextEffects and wrapped in UIButtonEffectBase subclasses.
    /// </summary>
    [DisallowMultipleComponent]
    public class UIButtonEffects : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        [Header("General")]
        [SerializeField] private bool useUnscaledTime = true;
        [SerializeField] private bool respectInteractable = true;

        [Header("Effects")]
        [SerializeReference] private List<UIButtonEffectBase> effects = new List<UIButtonEffectBase>();

        private Selectable _selectable;

        public bool UseUnscaledTime => useUnscaledTime;
        public List<UIButtonEffectBase> Effects => effects;

        private void Awake()
        {
            _selectable = GetComponent<Selectable>();

            if (effects == null)
            {
                effects = new List<UIButtonEffectBase>();
                return;
            }

            for (int i = 0; i < effects.Count; i++)
            {
                effects[i]?.OnInit(this);
            }
        }

        private void OnEnable()
        {
            if (effects == null) return;

            for (int i = 0; i < effects.Count; i++)
            {
                UIButtonEffectBase effect = effects[i];
                if (effect != null && effect.IsEnabled)
                {
                    effect.OnEnable(this);
                }
            }
        }

        private void OnDisable()
        {
            ResetAllEffects();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!CanAnimate() || effects == null) return;

            for (int i = 0; i < effects.Count; i++)
            {
                UIButtonEffectBase effect = effects[i];
                if (effect != null && effect.IsEnabled)
                {
                    effect.OnPointerEnter(this);
                }
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (effects == null) return;

            for (int i = 0; i < effects.Count; i++)
            {
                UIButtonEffectBase effect = effects[i];
                if (effect != null && effect.IsEnabled)
                {
                    effect.OnPointerExit(this);
                }
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!CanAnimate() || effects == null) return;

            for (int i = 0; i < effects.Count; i++)
            {
                UIButtonEffectBase effect = effects[i];
                if (effect != null && effect.IsEnabled)
                {
                    effect.OnPointerDown(this, eventData);
                }
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (effects == null) return;

            for (int i = 0; i < effects.Count; i++)
            {
                UIButtonEffectBase effect = effects[i];
                if (effect != null && effect.IsEnabled)
                {
                    effect.OnPointerUp(this, eventData);
                }
            }
        }

        /// <summary>
        /// Stops any active coroutine in slot and starts the new routine on this MonoBehaviour.
        /// </summary>
        public void RestartEffectCoroutine(ref Coroutine slot, IEnumerator routine)
        {
            StopEffectCoroutine(ref slot);
            if (isActiveAndEnabled && routine != null)
            {
                slot = StartCoroutine(routine);
            }
        }

        /// <summary>
        /// Stops an active coroutine slot if running and clears the reference.
        /// </summary>
        public void StopEffectCoroutine(ref Coroutine slot)
        {
            if (slot != null)
            {
                StopCoroutine(slot);
                slot = null;
            }
        }

        /// <summary>
        /// Stops all active effect coroutines and restores every effect to its idle state.
        /// </summary>
        public void ResetAllEffects()
        {
            if (effects == null) return;

            for (int i = 0; i < effects.Count; i++)
            {
                effects[i]?.OnReset(this);
            }
        }

        private bool CanAnimate()
        {
            return !respectInteractable || _selectable == null || _selectable.IsInteractable();
        }
    }
}
