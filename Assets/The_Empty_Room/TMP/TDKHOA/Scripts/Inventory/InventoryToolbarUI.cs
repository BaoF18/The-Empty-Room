using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TER.TDKHOA.Items
{
    [RequireComponent(typeof(Inventory))]
    public class InventoryToolbarUI : MonoBehaviour
    {
        private const int SlotCount = 6;

        [Header("Toolbar")]
        [SerializeField]
        private Transform toolbar;

        [SerializeField]
        private Color selectedColor =
            new Color(0.72f, 0.5f, 0.12f, 0.95f);

        [Header("Visibility")]
        [SerializeField]
        private float visibleDuration = 1.5f;

        [SerializeField]
        private float fadeDuration = 0.35f;

        private readonly Image[] backgrounds =
            new Image[SlotCount];

        private readonly Image[] icons =
            new Image[SlotCount];

        private readonly TMP_Text[] labels =
            new TMP_Text[SlotCount];

        private readonly Color[] normalColors =
            new Color[SlotCount];

        private Inventory inventory;
        private CanvasGroup canvasGroup;
        private Coroutine fadeRoutine;
        private string lastSnapshot;
        private int lastItemCount;
        private bool isReady;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();

            Photon.Pun.PhotonView view =
                GetComponent<Photon.Pun.PhotonView>();

            if (view != null && !view.IsMine)
            {
                enabled = false;
                return;
            }

            TryInitialize();
        }

        private void Update()
        {
            if (!isReady)
            {
                TryInitialize();
                return;
            }

            ReadNumberKeys();

            if (CreateSnapshot() != lastSnapshot)
            {
                bool itemWasAdded = inventory.Items.Count > lastItemCount;
                Refresh();

                if (itemWasAdded)
                    RevealTemporarily();
            }
        }

        private void TryInitialize()
        {
            if (!FindSceneToolbar())
                return;

            isReady = true;
            Refresh();
            lastItemCount = inventory.Items.Count;
            HideImmediately();
        }

        private bool FindSceneToolbar()
        {
            if (toolbar == null)
            {
                GameObject canvas =
                    GameObject.Find("InventoryCanvas");

                if (canvas != null)
                    toolbar = canvas.transform.Find("Toolbar");
            }

            if (toolbar == null)
                return false;

            canvasGroup =
                toolbar.GetComponent<CanvasGroup>();

            if (canvasGroup == null)
            {
                canvasGroup =
                    toolbar.gameObject.AddComponent<CanvasGroup>();
            }

            for (int i = 0; i < SlotCount; i++)
            {
                Transform slot =
                    toolbar.Find($"Slot_{i + 1}");

                if (slot == null)
                    return false;

                backgrounds[i] =
                    slot.GetComponent<Image>();

                Transform icon = slot.Find("ItemIcon");
                Transform label = slot.Find("ItemName");

                icons[i] = icon != null
                    ? icon.GetComponent<Image>()
                    : null;

                labels[i] = label != null
                    ? label.GetComponent<TMP_Text>()
                    : null;

                if (backgrounds[i] == null ||
                    labels[i] == null)
                {
                    return false;
                }

                normalColors[i] = backgrounds[i].color;
            }

            return true;
        }

        private void ReadNumberKeys()
        {
            Keyboard keyboard = Keyboard.current;

            if (keyboard == null)
                return;

            if (keyboard.digit1Key.wasPressedThisFrame)
                Select(0);
            else if (keyboard.digit2Key.wasPressedThisFrame)
                Select(1);
            else if (keyboard.digit3Key.wasPressedThisFrame)
                Select(2);
            else if (keyboard.digit4Key.wasPressedThisFrame)
                Select(3);
            else if (keyboard.digit5Key.wasPressedThisFrame)
                Select(4);
            else if (keyboard.digit6Key.wasPressedThisFrame)
                Select(5);
        }

        private void Select(int index)
        {
            if (index == inventory.SelectedSlot)
                return;

            inventory.SelectSlot(index);
            Refresh();
            RevealTemporarily();
        }

        private void Refresh()
        {
            if (!isReady)
                return;

            for (int i = 0; i < SlotCount; i++)
            {
                bool hasItem =
                    i < inventory.Items.Count &&
                    inventory.Items[i] != null;

                backgrounds[i].color =
                    i == inventory.SelectedSlot
                        ? selectedColor
                        : normalColors[i];

                labels[i].text = hasItem
                    ? inventory.Items[i].DisplayName
                    : string.Empty;

                if (icons[i] != null)
                    icons[i].enabled = false;
            }

            lastSnapshot = CreateSnapshot();
            lastItemCount = inventory.Items.Count;
        }

        private void HideImmediately()
        {
            if (canvasGroup == null)
                return;

            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        private void RevealTemporarily()
        {
            if (canvasGroup == null)
                return;

            if (fadeRoutine != null)
                StopCoroutine(fadeRoutine);

            fadeRoutine =
                StartCoroutine(RevealAndFade());
        }

        private IEnumerator RevealAndFade()
        {
            canvasGroup.alpha = 1f;
            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;

            yield return new WaitForSeconds(
                visibleDuration);

            float elapsed = 0f;

            while (elapsed < fadeDuration)
            {
                elapsed += Time.deltaTime;

                canvasGroup.alpha =
                    1f - Mathf.Clamp01(
                        elapsed / fadeDuration);

                yield return null;
            }

            HideImmediately();
            fadeRoutine = null;
        }

        private string CreateSnapshot()
        {
            StringBuilder builder =
                new StringBuilder()
                    .Append(inventory.SelectedSlot)
                    .Append('|');

            int count = Mathf.Min(
                inventory.Items.Count,
                SlotCount);

            for (int i = 0; i < count; i++)
            {
                builder
                    .Append(
                        inventory.Items[i] != null
                            ? inventory.Items[i].Id
                            : string.Empty)
                    .Append('|');
            }

            return builder.ToString();
        }
        public void ShowTemporarily()
        {
            // Try to locate and initialize the scene toolbar
            // if it was not available during Awake().
            if (!isReady)
                TryInitialize();

            if (!isReady)
                return;

            // Immediately update names and selected-slot colors.
            Refresh();

            // Display the toolbar and begin its fade timer.
            RevealTemporarily();
        }
    }
}
