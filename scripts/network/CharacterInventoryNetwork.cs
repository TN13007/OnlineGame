using System;
using Godot;

/// <summary>
/// Host-authoritative inventory selection. The selected item itself is replicated
/// through CharacterInventory.SelectedItemInstanceId; clients send only an instance-selection intent.
/// </summary>
public partial class CharacterInventoryNetwork : Node, ISessionResettable
{
    private const int ServerPeerId = 1;

    private NetworkConnection? _networkConnection;
    private MatchCharacterManager? _characterManager;
    private bool _matchActive;
    private int _matchEpoch;

    public void Initialize(NetworkConnection networkConnection, MatchCharacterManager characterManager)
    {
        _networkConnection = networkConnection ?? throw new ArgumentNullException(nameof(networkConnection));
        _characterManager = characterManager ?? throw new ArgumentNullException(nameof(characterManager));
    }

    public void SetMatchActive(bool active)
    {
        _matchActive = active;
        if (!active || !IsServer())
        {
            return;
        }

        _matchEpoch++;
        if (_matchEpoch <= 0)
        {
            _matchEpoch = 1;
        }

        Rpc(MethodName.ReceiveMatchEpoch, _matchEpoch);
    }

    public void BroadcastCurrentMatchEpoch()
    {
        if (_matchActive && IsServer() && _matchEpoch > 0)
        {
            Rpc(MethodName.ReceiveMatchEpoch, _matchEpoch);
        }
    }

    public void SubmitSelection(CharacterController character, string instanceId)
    {
        if (!_matchActive
            || _networkConnection?.IsConnectionEstablished != true
            || !_networkConnection.HasPeer
            || _characterManager is null
            || !Multiplayer.HasMultiplayerPeer()
            || character is null
            || !GodotObject.IsInstanceValid(character)
            || !character.ControlBinding.IsLocalOwner
            || !character.ControlBinding.IsOwnerConnected
            || !character.IsAlive
            || string.IsNullOrWhiteSpace(instanceId))
        {
            return;
        }

        int peerId = character.ControlBinding.OwnerPeerId;
        if (Multiplayer.IsServer())
        {
            ProcessSelection(peerId, _matchEpoch, instanceId);
            return;
        }

        if (_matchEpoch > 0)
        {
            RpcId(ServerPeerId, MethodName.ReceiveSelectionRequest, _matchEpoch, instanceId);
        }
    }

    public void ResetSession()
    {
        _matchActive = false;
        _matchEpoch = 0;
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveSelectionRequest(int matchEpoch, string instanceId)
    {
        if (!_matchActive || !IsServer())
        {
            return;
        }

        ProcessSelection((int)Multiplayer.GetRemoteSenderId(), matchEpoch, instanceId);
    }

    private void ProcessSelection(int senderPeerId, int matchEpoch, string instanceId)
    {
        if (!_matchActive
            || !IsServer()
            || senderPeerId <= 0
            || matchEpoch <= 0
            || matchEpoch != _matchEpoch
            || _characterManager?.ResolveCharacter(senderPeerId) is not CharacterController character
            || character.ControlBinding.OwnerPeerId != senderPeerId
            || !character.ControlBinding.IsOwnerConnected
            || !character.IsAlive)
        {
            return;
        }

        // Inventory validates membership. A forged or stale InstanceId cannot select
        // an item that the authoritative Character does not currently carry.
        character.Inventory.TrySelectItem(instanceId);
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = true,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveMatchEpoch(int matchEpoch)
    {
        if (matchEpoch <= _matchEpoch || matchEpoch <= 0)
        {
            return;
        }

        _matchEpoch = matchEpoch;
    }

    private bool IsServer()
    {
        return Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer();
    }
}
