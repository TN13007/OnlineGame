using System;
using Godot;

/// <summary>
/// Sends local movement intent and validates the sender before queuing authoritative input.
/// </summary>
public partial class CharacterMovementNetwork : Node
{
    private Func<int, CharacterController?>? _resolveCharacter;

    public void Initialize(Func<int, CharacterController?> resolveCharacter)
    {
        _resolveCharacter = resolveCharacter ?? throw new ArgumentNullException(nameof(resolveCharacter));
    }

    public void SubmitInput(
        CharacterController player,
        Vector2 localDirection,
        float targetRotation)
    {
        if (_resolveCharacter is null
            || !Multiplayer.HasMultiplayerPeer()
            || !player.ControlBinding.IsLocalOwner
            || !player.ControlBinding.IsOwnerConnected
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
        if (_resolveCharacter is null
            || !Multiplayer.HasMultiplayerPeer()
            || !Multiplayer.IsServer())
        {
            return;
        }

        int senderPeerId = Multiplayer.GetRemoteSenderId();
        if (_resolveCharacter(senderPeerId) is not CharacterController player
            || player.ControlBinding.OwnerPeerId != senderPeerId
            || !player.ControlBinding.IsOwnerConnected
            || !player.IsAlive)
        {
            return;
        }

        player.ReceiveMovementCommand(localDirection, targetRotation);
    }
}
