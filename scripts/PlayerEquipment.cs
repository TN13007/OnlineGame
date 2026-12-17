using Godot;

/// <summary>
/// Owns the currently equipped item and forwards use requests to it.
/// </summary>
public partial class PlayerEquipment : Node2D
{
    private IUsableItem? _equippedItem;

    public override void _Ready()
    {
        CharacterBody2D? owner = GetParent() as CharacterBody2D;
        Node2D? itemNode = GetNodeOrNull<Node2D>("EquippedItem");

        if (owner is null || itemNode is null || itemNode is not IUsableItem usableItem)
        {
            GD.PushError($"[PlayerEquipment] Invalid setup at {GetPath()}: owner={owner?.GetPath().ToString() ?? "null"}, item={itemNode?.GetPath().ToString() ?? "null"}, implements_usable_item={itemNode is IUsableItem}.");
            return;
        }

        _equippedItem = usableItem;
        _equippedItem.Initialize(owner);
        GD.Print($"[PlayerEquipment] Equipped {itemNode.GetClass()} at {itemNode.GetPath()} for owner {owner.GetPath()}.");
    }

    public void UseEquippedItem(Vector2 origin, Vector2 direction)
    {
        if (_equippedItem is null)
        {
            GD.PushWarning($"[PlayerEquipment] Use requested but no usable item is initialized at {GetPath()}.");
            return;
        }

        GD.Print($"[PlayerEquipment] Use requested: origin={origin}, direction={direction}.");
        _equippedItem.Use(origin, direction);
    }
}
