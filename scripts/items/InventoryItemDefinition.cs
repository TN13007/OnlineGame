using System;
using Godot;

/// <summary>
/// Authored identity and stack rules shared by every carried item type.
/// Mutable quantity and ownership belong to CharacterInventory entries, not this Resource.
/// </summary>
[GlobalClass]
public partial class InventoryItemDefinition : Resource
{
    [Export]
    public string ItemId { get; set; } = string.Empty;

    [Export]
    public string DisplayName { get; set; } = string.Empty;

    [Export(PropertyHint.Range, "1, 99, 1, or_greater")]
    public int MaxStack { get; set; } = 1;

    /// <summary>
    /// Authoritative Match purchase price. Zero means this definition is not sold by Shop.
    /// </summary>
    [Export(PropertyHint.Range, "0, 100000, 1, or_greater")]
    public long ShopPrice { get; set; }

    /// <summary>
    /// Validates authored identity and stack configuration.
    /// </summary>
    public virtual bool TryValidate(out string error)
    {
        if (string.IsNullOrWhiteSpace(ItemId))
        {
            error = "ItemId must not be empty.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(DisplayName))
        {
            error = "DisplayName must not be empty.";
            return false;
        }

        if (ShopPrice < 0)
        {
            error = "ShopPrice must not be negative.";
            return false;
        }

        if (MaxStack < 1)
        {
            error = "MaxStack must be at least 1.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
