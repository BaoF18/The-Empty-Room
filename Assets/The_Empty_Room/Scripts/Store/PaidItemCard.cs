using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Auth
{
    public class PaidItemCard : MonoBehaviour
    {
        [SerializeField] private TMP_Text itemNameText;
        [SerializeField] private TMP_Text itemPriceText;
        [SerializeField] private Image itemImage;
        [SerializeField] private Button purchaseButton;
        [SerializeField] private TMP_Text purchaseButtonText;

        private string itemKey;
        private Action<string> purchaseAction;

        public void Configure(PaidItem item, Texture2D texture, Action<string> onPurchase)
        {
            itemKey = item.itemKey;
            purchaseAction = onPurchase;
            if (itemNameText != null) itemNameText.text = item.name;
            if (itemPriceText != null) itemPriceText.text = $"{item.price:N0} VND";
            if (itemImage != null && texture != null)
            {
                itemImage.sprite = Sprite.Create(texture,
                    new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
            }
            if (purchaseButton != null) purchaseButton.interactable = !item.owned;
            if (purchaseButtonText != null) purchaseButtonText.text = item.owned ? "Purchased" : "Purchase";
        }

        public void OnPurchaseButtonClicked()
        {
            if (purchaseButton != null && purchaseButton.interactable)
                purchaseAction?.Invoke(itemKey);
        }
    }
}