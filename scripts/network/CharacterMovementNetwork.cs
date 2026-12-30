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
        CharacterController character,
        Vector2 localDirection,
        float targetRotation)
    {
        if (_resolveCharacter is null
            || !Multiplayer.HasMultiplayerPeer()
            || !character.ControlBinding.IsLocalOwner
            || !character.ControlBinding.IsOwnerConnected
            || !character.IsAlive)
        {
            return;
        }

        if (Multiplayer.IsServer())
        {
            character.ReceiveMovementCommand(localDirection, targetRotation);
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
        if (_resolveCharacter(senderPeerId) is not CharacterController character
            || character.ControlBinding.OwnerPeerId != senderPeerId
            || !character.ControlBinding.IsOwnerConnected
            || !character.IsAlive)
        {
            return;
        }

        character.ReceiveMovementCommand(localDirection, targetRotation);
    }
}
