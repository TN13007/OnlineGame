using System;
using Godot;

/// <summary>
/// Godot/network adapter for the current peer-to-Player control binding.
/// This component owns connection-facing identity; Player gameplay state does not.
/// </summary>
public partial class PlayerControlBinding : Node
{
    private int _ownerPeerId;
    private bool _isCommandBindingActive = true;

    [Export]
    public int OwnerPeerId
    {
        get => _ownerPeerId;
        set
        {
            if (_ownerPeerId == value)
            {
                return;
            }

            _ownerPeerId = value;
            OwnerPeerIdChanged?.Invoke(this);
            BindingChanged?.Invoke(this);
        }
    }

    [Export]
    public bool IsCommandBindingActive
    {
        get => _isCommandBindingActive;
        set
        {
            if (_isCommandBindingActive == value)
            {
                return;
            }

            _isCommandBindingActive = value;
            BindingChanged?.Invoke(this);
        }
    }

    public bool IsLocalOwner =>
        IsInsideTree()
        && IsCommandBindingActive
        && OwnerPeerId > 0
        && Multiplayer.HasMultiplayerPeer()
        && OwnerPeerId == Multiplayer.GetUniqueId();

    public event Action<PlayerControlBinding>? OwnerPeerIdChanged;
    public event Action<PlayerControlBinding>? BindingChanged;
}
