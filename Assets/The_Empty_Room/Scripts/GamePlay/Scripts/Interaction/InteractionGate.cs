using System;
using TER.Items;
using UnityEngine;

namespace TER.Interaction
{
    [Serializable]
    public struct InteractionGate
    {
        [Tooltip("Chìa khóa / xà beng / vật phẩm cần có.")]
        public ItemDefinition requiredItem;

        [Tooltip("Flag từ minigame hoặc sự kiện. Đủ flag HOẶC đủ item thì mở.")]
        public string requiredFlag;

        [Tooltip("Chữ prompt khi nhìn vào object còn khóa. Trống thì tự ghép từ tên item.")]
        public string lockedPrompt;

        [TextArea(1, 3)]
        [Tooltip("Thông báo khi bấm E nhưng chưa đủ điều kiện.")]
        public string failMessage;

        public bool HasAnyCondition =>
            requiredItem != null || !string.IsNullOrEmpty(requiredFlag);

        public bool IsSatisfied(InteractionContext context)
        {
            if (!string.IsNullOrEmpty(requiredFlag) &&
                context != null &&
                context.Flags != null &&
                context.Flags.Has(requiredFlag))
            {
                return true;
            }

            return requiredItem != null &&
                   context != null &&
                   context.Inventory != null &&
                   context.Inventory.Has(requiredItem);
        }

        public void ConsumeItemIfNeeded(InteractionContext context)
        {
            if (requiredItem == null || !requiredItem.ConsumedOnUse)
                return;

            if (context == null || context.Inventory == null || !context.Inventory.Has(requiredItem))
                return;

            if (!string.IsNullOrEmpty(requiredFlag) &&
                context.Flags != null &&
                context.Flags.Has(requiredFlag))
            {
                return;
            }

            context.Inventory.Remove(requiredItem);
        }

        public string ResolveLockedPrompt(string fallback)
        {
            if (!string.IsNullOrEmpty(lockedPrompt))
                return lockedPrompt;

            if (requiredItem != null && !string.IsNullOrEmpty(requiredItem.DisplayName))
                return $"Nhấn E — Cần {requiredItem.DisplayName}";

            return fallback;
        }

        public string ResolveFailMessage(string fallback)
        {
            if (!string.IsNullOrEmpty(failMessage))
                return failMessage;

            if (requiredItem != null && !string.IsNullOrEmpty(requiredItem.DisplayName))
                return $"Cần {requiredItem.DisplayName}.";

            return fallback;
        }
    }
}
