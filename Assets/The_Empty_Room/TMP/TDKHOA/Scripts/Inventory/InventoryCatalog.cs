using System.Collections.Generic;
using TER.TDKHOA.Items;
using UnityEngine;
using ItemDefinition = TER.Items.ItemDefinition;

[RequireComponent(typeof(Inventory))]
public class InventoryCatalog : MonoBehaviour
{
    [SerializeField]
    private List<ItemDefinition> itemDefinitions =
            new List<ItemDefinition>();

    public ItemDefinition Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;

        for (int i = 0; i < itemDefinitions.Count; i++)
        {
            ItemDefinition definition = itemDefinitions[i];

            if (definition != null &&
                definition.Id == id)
            {
                return definition;
            }
        }

        Debug.LogWarning(
            $"Item ID '{id}' is not in the TDKHOA catalog.",
            this);

        return null;
    }

    public bool TryFind(
        string id,
        out ItemDefinition definition)
    {
        definition = Find(id);
        return definition != null;
    }
}
