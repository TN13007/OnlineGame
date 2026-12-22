using System;
using Godot;

/// <summary>
/// Sends local movement intent and validates the sender before queuing authoritative input.
/// </summary>
public partial class PlayerMovementNetwork : Node
{
    private Func<int, PlayerController?>? _resolvePlayer;

    public void Initialize(Func<int, PlayerController?> resolvePlayer)
    {
        _resolvePlayer = resolvePlayer ?? throw new ArgumentNullException(nameof(resolvePlayer));
    }

    public void SubmitInput(
        PlayerController player,
        Vector2 localDirection,
        float targetRotation)
    {
        if (_resolvePlayer is null
            || !Multiplayer.HasMultiplayerPeer()
            || !player.ControlBinding.IsLocalOwner
            || !player.ControlBinding.IsCommandBindingActive
            || !player.IsAlive)
        {
            return;
        }

        if (Multiplayer.IsServer())
        {
            player.ReceiveMovementCommand(localDirection, targetRotation);
            return;
        }

        RpcId(1, MethodName.SubmitPlayerInput, localDirection, targetRotation);
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void SubmitPlayerInput(Vector2 localDirection, float targetRotation)
    {
        if (_resolvePlayer is null
            || !Multiplayer.HasMultiplayerPeer()
            || !Multiplayer.IsServer())
        {
            return;
        }

        int senderPeerId = Multiplayer.GetRemoteSenderId();
        if (_resolvePlayer(senderPeerId) is not PlayerController player
            || player.ControlBinding.OwnerPeerId != senderPeerId
            || !player.ControlBinding.IsCommandBindingActive
            || !player.IsAlive)
        {
            return;
        }

        player.QueueAuthoritativeInput(localDirection, targetRotation);
    }
}
