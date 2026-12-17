using Godot;

/// <summary>
/// Owns the equipped item and exposes its prediction and authoritative-use boundaries.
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

    public bool PredictShot(long shotId, Vector2 origin, Vector2 direction)
    {
        return _equippedItem?.PredictShot(shotId, origin, direction) ?? false;
    }

    public ShotResult ResolveAuthoritativeShot(Vector2 origin, Vector2 direction)
    {
        return _equippedItem?.ResolveAuthoritativeShot(origin, direction) ?? ShotResult.NotFired;
    }

    public void ConfirmShot(long shotId, ShotResult result)
    {
        _equippedItem?.ConfirmShot(shotId, result);
    }

    public void ShowRemoteShot(Vector2 origin, ShotResult result)
    {
        _equippedItem?.ShowRemoteShot(origin, result);
    }

    public void RejectShot(long shotId)
    {
        _equippedItem?.RejectShot(shotId);
    }
}
