using Godot;

/// <summary>
/// Host-authoritative inventory selection. The selected item itself is replicated
/// through CharacterInventory.SelectedItemInstanceId; clients send only an instance-selection intent.
/// </summary>
public partial class CharacterInventoryNetwork : Node
{
    private const int ServerPeerId = 1;

    private MatchCharacterManager? _characterManager;
    private bool _matchActive;
    private int _matchEpoch;

    public void Initialize(MatchCharacterManager characterManager)
    {
        _characterManager = characterManager;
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

    public void SubmitSelection(CharacterController player, string instanceId)
    {
        if (!_matchActive
            || _characterManager is null
            || !Multiplayer.HasMultiplayerPeer()
            || player is null
            || !GodotObject.IsInstanceValid(player)
            || !player.ControlBinding.IsLocalOwner
            || !player.ControlBinding.IsOwnerConnected
            || !player.IsAlive
            || string.IsNullOrWhiteSpace(instanceId))
        {
            return;
        }

        int peerId = player.ControlBinding.OwnerPeerId;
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
            || _characterManager?.ResolveCharacter(senderPeerId) is not CharacterController player
            || player.ControlBinding.OwnerPeerId != senderPeerId
            || !player.ControlBinding.IsOwnerConnected
            || !player.IsAlive)
        {
            return;
        }

        // Inventory validates membership. A forged or stale InstanceId cannot select
        // an item that the authoritative Player does not currently carry.
        player.Inventory.TrySelectItem(instanceId);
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
