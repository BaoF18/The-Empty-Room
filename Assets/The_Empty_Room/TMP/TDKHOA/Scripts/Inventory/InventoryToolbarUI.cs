using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.TDKHOA.Items
{
    [RequireComponent(typeof(Inventory))]
    public class InventoryToolbarUI : MonoBehaviour
    {
        private const int SlotCount = 6;

        [Header("Toolbar")]
        [SerializeField] private Transform toolbar;
        [SerializeField] private Color selectedColor = new Color(0.72f, 0.5f, 0.12f, 0.95f);

        [Header("Visibility")]
        [SerializeField] private float visibleDuration = 1.5f;
        [SerializeField] private float fadeDuration = 0.35f;

        private readonly Image[] backgrounds = new Image[SlotCount];
        private readonly Image[] icons = new Image[SlotCount];
        private readonly TMP_Text[] labels = new TMP_Text[SlotCount];
        private readonly Color[] normalColors = new Color[SlotCount];

        private Inventory inventory;
        private CanvasGroup canvasGroup;
        private Coroutine fadeRoutine;
        private string lastSnapshot;
        private int lastItemCount;
        private bool isReady;

        // --- TRẠM THU PHÁT INPUT ---
        private TER.Player.Input.PlayerInputReader inputReader;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            inputReader = GetComponent<TER.Player.Input.PlayerInputReader>();

            TryInitialize();
        }

        // --- LẮNG NGHE SỰ KIỆN TỪ TRẠM INPUT ---
        private void OnEnable()
        {
            if (inputReader != null)
            {
                inputReader.OnSlotSelected += HandleSlotChangedViaInput;
            }
        }

        private void OnDisable()
        {
            if (inputReader != null)
            {
                inputReader.OnSlotSelected -= HandleSlotChangedViaInput;
            }
        }

        private void HandleSlotChangedViaInput(int index)
        {
            if (!isReady) return;
            Refresh();
            RevealTemporarily();
        }

        private void Update()
        {
            if (!isReady)
            {
                TryInitialize();
                return;
            }

            // ĐÃ XÓA HÀM ReadNumberKeys() CŨ Ở ĐÂY VÌ ĐÃ DÙNG EVENT Ở TRÊN

            if (CreateSnapshot() != lastSnapshot)
            {
                bool itemWasAdded = inventory.Items.Count > lastItemCount;
                Refresh();

                if (itemWasAdded)
                    RevealTemporarily();
            }
        }

        // --- LOGIC LƯỚT TÚI ĐỒ (CYCLING) KIỂU MỚI ---
        private void SelectPreviousSlot()
        {
            if (!isReady) return;
            int newIndex = inventory.SelectedSlot - 1;
            if (newIndex < 0) newIndex = SlotCount - 1; // Nếu lùi quá ô 0 thì vòng xuống ô cuối cùng
            Select(newIndex);
        }

        private void SelectNextSlot()
        {
            if (!isReady) return;
            int newIndex = inventory.SelectedSlot + 1;
            if (newIndex >= SlotCount) newIndex = 0; // Nếu tiến quá ô cuối thì vòng lại ô 0
            Select(newIndex);
        }

        private void Select(int index)
        {
            if (index == inventory.SelectedSlot)
                return;

            inventory.SelectSlot(index);
            Refresh();
            RevealTemporarily();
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
                Transform childToolbar = transform.Find("InventoryCanvas/Toolbar");
                if (childToolbar != null)
                {
                    toolbar = childToolbar;
                }
                else
                {
                    GameObject canvas = GameObject.Find("InventoryCanvas");
                    if (canvas != null) toolbar = canvas.transform.Find("Toolbar");
                }
            }

            if (toolbar == null) return false;

            canvasGroup = toolbar.GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = toolbar.gameObject.AddComponent<CanvasGroup>();
            }

            for (int i = 0; i < SlotCount; i++)
            {
                Transform slot = toolbar.Find($"Slot_{i + 1}");
                if (slot == null) return false;

                backgrounds[i] = slot.GetComponent<Image>();
                Transform icon = slot.Find("ItemIcon");
                Transform label = slot.Find("ItemName");

                icons[i] = icon != null ? icon.GetComponent<Image>() : null;
                labels[i] = label != null ? label.GetComponent<TMP_Text>() : null;

                if (backgrounds[i] == null || labels[i] == null) return false;

                normalColors[i] = backgrounds[i].color;
            }

            return true;
        }

        private void Refresh()
        {
            if (!isReady) return;

            for (int i = 0; i < SlotCount; i++)
            {
                bool hasItem = i < inventory.Items.Count && inventory.Items[i] != null;
                backgrounds[i].color = i == inventory.SelectedSlot ? selectedColor : normalColors[i];
                labels[i].text = hasItem ? inventory.Items[i].DisplayName : string.Empty;
                if (icons[i] != null) icons[i].enabled = false;
            }

            lastSnapshot = CreateSnapshot();
            lastItemCount = inventory.Items.Count;
        }

        private void HideImmediately()
        {
            if (canvasGroup == null) return;
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        private void RevealTemporarily()
        {
            if (canvasGroup == null) return;
            if (fadeRoutine != null) StopCoroutine(fadeRoutine);
            fadeRoutine = StartCoroutine(RevealAndFade());
        }

        private IEnumerator RevealAndFade()
        {
            canvasGroup.alpha = 1f;
            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;

            yield return new WaitForSeconds(visibleDuration);

            float elapsed = 0f;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.deltaTime;
                canvasGroup.alpha = 1f - Mathf.Clamp01(elapsed / fadeDuration);
                yield return null;
            }

            HideImmediately();
            fadeRoutine = null;
        }

        private string CreateSnapshot()
        {
            StringBuilder builder = new StringBuilder().Append(inventory.SelectedSlot).Append('|');
            int count = Mathf.Min(inventory.Items.Count, SlotCount);

            for (int i = 0; i < count; i++)
            {
                builder.Append(inventory.Items[i] != null ? inventory.Items[i].Id : string.Empty).Append('|');
            }

            return builder.ToString();
        }

        public void ShowTemporarily()
        {
            if (!isReady) TryInitialize();
            if (!isReady) return;

            Refresh();
            RevealTemporarily();
        }
    }
}
