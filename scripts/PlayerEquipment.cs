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
            GD.PushError("PlayerEquipment requires a CharacterBody2D owner and an EquippedItem implementing IUsableItem.");
            return;
        }

        _equippedItem = usableItem;
        _equippedItem.Initialize(owner);
    }

    public void UseEquippedItem(Vector2 origin, Vector2 direction)
    {
        _equippedItem?.Use(origin, direction);
    }
}
