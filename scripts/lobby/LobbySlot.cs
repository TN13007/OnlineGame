using System;
using Godot;

/// <summary>
/// One lobby slot that supports dragging an assigned Player to an empty slot.
/// </summary>
public partial class LobbySlot : Button
{
    private int _teamId;
    private int _slotIndex;
    private int _peerId;
    private bool _canDrag;
    private bool _canDrop;

    public event Action<int, int, int>? PlayerDropped;

    public void Initialize(int teamId, int slotIndex)
    {
        _teamId = teamId;
        _slotIndex = slotIndex;
        CustomMinimumSize = new Vector2(150, 36);
        FocusMode = Control.FocusModeEnum.None;
    }

    public void SetSlot(int peerId, string displayName, bool canDrag, bool canDrop)
    {
        _peerId = peerId;
        _canDrag = canDrag;
        _canDrop = canDrop;
        Text = peerId > 0 ? displayName : $"Empty · Slot {_slotIndex + 1}";
        TooltipText = peerId > 0
            ? $"Peer {peerId} · Team {(_teamId == 0 ? "A" : "B")} · Slot {_slotIndex + 1}"
            : $"Drop a Player here · Team {(_teamId == 0 ? "A" : "B")}";
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (!_canDrag || _peerId <= 0)
        {
            return default;
        }

        SetDragPreview(new Label { Text = Text });
        return _peerId;
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        return _canDrop
            && _peerId == 0
            && data.VariantType == Variant.Type.Int
            && data.AsInt32() > 0;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (_canDrop && data.VariantType == Variant.Type.Int)
        {
            PlayerDropped?.Invoke(data.AsInt32(), _teamId, _slotIndex);
        }
    }
}
