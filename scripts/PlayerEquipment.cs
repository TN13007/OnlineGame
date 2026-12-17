using Godot;

/// <summary>
/// Owns the equipped item and forwards use requests to it.
/// </summary>
public partial class PlayerEquipment : Node2D
{
    private IUsableItem? _equippedItem;

    public void Initialize(CharacterBody2D owner)
    {
        Node2D? itemNode = GetNodeOrNull<Node2D>("EquippedItem");

        if (itemNode is not IUsableItem usableItem)
        {
            GD.PushError(
                $"PlayerEquipment at {GetPath()} requires an EquippedItem implementing IUsableItem.");
            return;
        }

        _equippedItem = usableItem;
        _equippedItem.Initialize(owner);
    }

    public ShotResult UseEquippedItem(Vector2 origin, Vector2 direction)
    {
        if (_equippedItem is null)
        {
            GD.PushWarning($"No usable item is initialized at {GetPath()}.");
            return ShotResult.NotFired;
        }

        return _equippedItem.Use(origin, direction);
    }
}
