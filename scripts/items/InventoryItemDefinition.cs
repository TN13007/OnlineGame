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

        if (MaxStack < 1)
        {
            error = "MaxStack must be at least 1.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
