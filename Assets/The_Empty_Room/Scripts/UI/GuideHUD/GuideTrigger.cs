using UnityEngine;
using TER.Player.Input;

namespace TER.UI.Guide
{
    /// <summary>
    /// Optional standalone trigger component:
    /// Attach this script to a GameObject with a Trigger Collider if you want the collider
    /// and GuideHUD to sit on separate objects in the same group.
    /// Operates purely on physics events (OnTriggerEnter) with zero Update() overhead.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class GuideTrigger : MonoBehaviour
    {
        [Header("Target Guide HUD")]
        [Tooltip("Direct reference to GuideHUD, or leave empty to find it in the same group (parent/children)")]
        [SerializeField] private GuideHUD targetGuideHUD;

        [Header("Level Display Settings")]
        [Tooltip("Prefix for the level, e.g. 'Level ' or 'Tầng '")]
        [SerializeField] private string levelPrefix = "Level ";

        [Tooltip("Target level/floor number, e.g. 29 for 'Level 029'")]
        [SerializeField] private int levelNumber = 29;

        [Tooltip("Number of digits formatted with leading zeroes, e.g. 3 for '029'")]
        [SerializeField] private int digitCount = 3;

        [Header("Guide Information Settings")]
        [Tooltip("Title of the guide/rules popup")]
        [SerializeField] private string guideTitle = "HƯỚNG DẪN";

        [Tooltip("Detailed rules or instructions displayed in the panel")]
        [TextArea(3, 8)]
        [SerializeField] private string guideContent = "Nội dung luật chơi và hướng dẫn nhiệm vụ của tầng...";

        [Header("Trigger Behavior")]
        [Tooltip("If true, this trigger activates only once and then deactivates itself")]
        [SerializeField] private bool triggerOnce = true;

        [Tooltip("Tag used to identify the Player GameObject")]
        [SerializeField] private string playerTag = "Player";

        private bool hasTriggered = false;

        private void Awake()
        {
            if (triggerOnce && GuideHUD.ShouldSuppressForMinigameReturn(gameObject))
            {
                hasTriggered = true;
                Collider col = GetComponent<Collider>();
                if (col != null)
                {
                    col.enabled = false;
                }
            }
        }

        private void Reset()
        {
            Collider col = GetComponent<Collider>();
            if (col != null)
            {
                col.isTrigger = true;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (hasTriggered && triggerOnce) return;
            if (triggerOnce && GuideHUD.ShouldSuppressForMinigameReturn(gameObject))
            {
                hasTriggered = true;
                Collider col = GetComponent<Collider>();
                if (col != null)
                {
                    col.enabled = false;
                }
                return;
            }
            if (!other.CompareTag(playerTag)) return;

            // 1. Locate the GuideHUD (assigned directly, or in parent/children/group)
            GuideHUD hud = targetGuideHUD;
            if (hud == null) hud = GetComponent<GuideHUD>();
            if (hud == null) hud = GetComponentInParent<GuideHUD>();
            if (hud == null) hud = GetComponentInChildren<GuideHUD>();
            if (hud == null) hud = FindAnyObjectByType<GuideHUD>();

            if (hud == null)
            {
                Debug.LogWarning("[GuideTrigger] Không tìm thấy GuideHUD trong nhóm đối tượng hoặc Scene!", this);
                return;
            }

            // 2. Locate PlayerInputReader for the Tab-dismiss event
            PlayerInputReader inputReader = other.GetComponent<PlayerInputReader>();
            if (inputReader == null)
            {
                inputReader = other.GetComponentInParent<PlayerInputReader>();
            }

            // 3. Trigger the Guide HUD
            hasTriggered = true;
            hud.ShowGuide(levelPrefix, levelNumber, digitCount, guideTitle, guideContent, inputReader);

            // 4. Disable collider if triggerOnce
            if (triggerOnce)
            {
                Collider col = GetComponent<Collider>();
                if (col != null)
                {
                    col.enabled = false;
                }
            }
        }
    }
}
