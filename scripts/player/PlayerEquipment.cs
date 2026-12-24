using Godot;

public partial class PlayerEquipment : Node2D
{
    public const int PrimarySlot = 1;
    public const int BombSlot = 2;
    private IUsableItem? _equippedItem;
    private int _selectedSlot = PrimarySlot;

    [Export]
    public int SelectedSlot
    {
        get => _selectedSlot;
        set
        {
            _selectedSlot = value == BombSlot ? BombSlot : PrimarySlot;
            UpdateEquipmentPresentation();
        }
    }

    public bool HasBomb { get; private set; }

    public void Initialize(CharacterBody2D owner)
    {
        Node2D? itemNode = GetNodeOrNull<Node2D>("EquippedItem");
        if (itemNode is not IUsableItem usableItem)
        {
            GD.PushError($"PlayerEquipment at {GetPath()} requires an EquippedItem implementing IUsableItem.");
            return;
        }

        _equippedItem = usableItem;
        _equippedItem.Initialize(owner);
        UpdateEquipmentPresentation();
    }

    public bool TrySelectSlot(int slot)
    {
        if (slot == PrimarySlot)
        {
            SelectedSlot = PrimarySlot;
            return true;
        }

        if (slot != BombSlot || !HasBomb)
        {
            return false;
        }

        SelectedSlot = BombSlot;
        return true;
    }

    public void SetBombAvailable(bool available)
    {
        HasBomb = available;
        if (!available && SelectedSlot == BombSlot)
        {
            SelectedSlot = PrimarySlot;
        }
    }

    public bool PredictShot(long shotId, Vector2 origin, Vector2 direction) =>
        SelectedSlot == PrimarySlot && (_equippedItem?.PredictShot(shotId, origin, direction) ?? false);

    public ShotResult ResolveAuthoritativeShot(Vector2 origin, Vector2 direction) =>
        SelectedSlot == PrimarySlot
            ? _equippedItem?.ResolveAuthoritativeShot(origin, direction) ?? ShotResult.NotFired
            : ShotResult.NotFired;

    public void ConfirmShot(long shotId, ShotResult result)
    {
        if (SelectedSlot == PrimarySlot) _equippedItem?.ConfirmShot(shotId, result);
    }

    public void ShowRemoteShot(Vector2 origin, ShotResult result)
    {
        if (SelectedSlot == PrimarySlot) _equippedItem?.ShowRemoteShot(origin, result);
    }

    public void RejectShot(long shotId) => _equippedItem?.RejectShot(shotId);

    private void UpdateEquipmentPresentation()
    {
        Node2D? itemNode = GetNodeOrNull<Node2D>("EquippedItem");
        if (itemNode is not null) itemNode.Visible = SelectedSlot == PrimarySlot;
    }
}
