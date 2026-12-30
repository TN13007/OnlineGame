using Godot;

/// <summary>
/// Owns Room RPC dispatch and snapshot serialization. The RPC endpoint methods remain
/// on RoomLobby so existing peer-visible node paths and method names stay stable.
/// </summary>
public sealed class RoomLobbyNetwork
{
    private Node _rpcNode;
    private readonly RoomReplication _replication = new();

    public RoomLobbyNetwork(Node rpcNode) => _rpcNode = rpcNode;
    
    public void Dispose()
    {
        _rpcNode = null!;
    }
    public bool HasMultiplayerPeer => _rpcNode.Multiplayer.HasMultiplayerPeer();
    public bool IsServer => _rpcNode.Multiplayer.IsServer();
    public int LocalPeerId => _rpcNode.Multiplayer.GetUniqueId();
    public int GetRemoteSenderPeerId() => _rpcNode.Multiplayer.GetRemoteSenderId();
    public string SerializeConfiguration(RoomConfigurationData configuration) => _replication.SerializeConfiguration(configuration);
    public bool TryDeserializeConfiguration(string payload, out RoomConfigurationData? configuration) =>
        _replication.TryDeserializeConfiguration(payload, out configuration);
    public bool TryDeserializeSnapshot(string payload, out RoomSnapshot? snapshot) =>
        _replication.TryDeserializeSnapshot(payload, out snapshot);

    public void SendJoinRequest(string role, string token) =>
        _rpcNode.RpcId(1, new StringName("RequestJoinRoom"), role, token);
    public void SendRoleChangeRequest(int peerId, string role) =>
        _rpcNode.RpcId(1, new StringName("RequestRoleChange"), peerId, role);
    public void SendMovePlayerRequest(int peerId, int team, int slot) =>
        _rpcNode.RpcId(1, new StringName("RequestMovePlayer"), peerId, team, slot);
    public void SendSetLineupLockedRequest(bool locked) =>
        _rpcNode.RpcId(1, new StringName("RequestSetLineupLocked"), locked);
    public void SendSetConfigLockedRequest(bool locked) =>
        _rpcNode.RpcId(1, new StringName("RequestSetConfigLocked"), locked);
    public void SendApplyConfigurationRequest(string payload) =>
        _rpcNode.RpcId(1, new StringName("RequestApplyConfiguration"), payload);
    public void SendStartMatchRequest() =>
        _rpcNode.RpcId(1, new StringName("RequestStartMatch"));
    public void BroadcastSnapshot(RoomSnapshot snapshot) =>
        _rpcNode.Rpc(new StringName("ReceiveRoomSnapshot"), _replication.SerializeSnapshot(snapshot));
    public void SendSnapshotToPeer(int peerId, RoomSnapshot snapshot) =>
        _rpcNode.RpcId(peerId, new StringName("ReceiveRoomSnapshot"), _replication.SerializeSnapshot(snapshot));
    public void SendMessageToPeer(int peerId, string message) =>
        _rpcNode.RpcId(peerId, new StringName("ReceiveRoomMessage"), message);
    public void SendResumeToken(int peerId, string token) =>
        _rpcNode.RpcId(peerId, new StringName("ReceiveResumeToken"), token);
}
