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
        private const int SlotCount = 8;

        [SerializeField] private Transform toolbar;
        [SerializeField] private Color selectedColor = new Color(0.72f, 0.5f, 0.12f, 0.95f);

        private readonly Image[] backgrounds = new Image[SlotCount];
        private readonly Image[] icons = new Image[SlotCount];
        private readonly TMP_Text[] labels = new TMP_Text[SlotCount];
        private readonly Color[] normalColors = new Color[SlotCount];

        private Inventory inventory;
        private string lastSnapshot;
        private bool isReady;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            isReady = FindSceneToolbar();

            if (!isReady)
            {
                Debug.LogError("Inventory toolbar not found. Expected InventoryCanvas/Toolbar/Slot_1...Slot_8.", this);
                enabled = false;
                return;
            }

            Refresh();
        }

        private void Update()
        {
            ReadNumberKeys();
            if (CreateSnapshot() != lastSnapshot)
                Refresh();
        }

        private bool FindSceneToolbar()
        {
            if (toolbar == null)
            {
                GameObject canvas = GameObject.Find("InventoryCanvas");
                if (canvas != null)
                    toolbar = canvas.transform.Find("Toolbar");
            }

            if (toolbar == null)
                return false;

            for (int i = 0; i < SlotCount; i++)
            {
                Transform slot = toolbar.Find($"Slot_{i + 1}");
                if (slot == null)
                    return false;

                backgrounds[i] = slot.GetComponent<Image>();
                Transform icon = slot.Find("ItemIcon");
                Transform label = slot.Find("ItemName");
                icons[i] = icon != null ? icon.GetComponent<Image>() : null;
                labels[i] = label != null ? label.GetComponent<TMP_Text>() : null;

                if (backgrounds[i] == null || labels[i] == null)
                    return false;

                normalColors[i] = backgrounds[i].color;
            }

            return true;
        }

        private void ReadNumberKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            if (keyboard.digit1Key.wasPressedThisFrame) Select(0);
            else if (keyboard.digit2Key.wasPressedThisFrame) Select(1);
            else if (keyboard.digit3Key.wasPressedThisFrame) Select(2);
            else if (keyboard.digit4Key.wasPressedThisFrame) Select(3);
            else if (keyboard.digit5Key.wasPressedThisFrame) Select(4);
            else if (keyboard.digit6Key.wasPressedThisFrame) Select(5);
            else if (keyboard.digit7Key.wasPressedThisFrame) Select(6);
            else if (keyboard.digit8Key.wasPressedThisFrame) Select(7);
        }

        private void Select(int index)
        {
            inventory.SelectSlot(index);
            Refresh();
        }

        private void Refresh()
        {
            if (!isReady)
                return;

            for (int i = 0; i < SlotCount; i++)
            {
                bool hasItem = i < inventory.Items.Count && inventory.Items[i] != null;
                backgrounds[i].color = i == inventory.SelectedSlot ? selectedColor : normalColors[i];
                labels[i].text = hasItem ? inventory.Items[i].DisplayName : string.Empty;

                // ItemDefinition has no icon field yet, so hide the placeholder Image.
                if (icons[i] != null)
                    icons[i].enabled = false;
            }

            lastSnapshot = CreateSnapshot();
        }

        private string CreateSnapshot()
        {
            StringBuilder builder = new StringBuilder().Append(inventory.SelectedSlot).Append('|');
            for (int i = 0; i < inventory.Items.Count && i < SlotCount; i++)
                builder.Append(inventory.Items[i] != null ? inventory.Items[i].Id : string.Empty).Append('|');
            return builder.ToString();
        }
    }
}
