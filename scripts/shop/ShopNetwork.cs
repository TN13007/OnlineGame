using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Transports Shop purchase intent, Host results and Host-authored Shop firearm snapshots.
/// It derives Player identity from the RPC sender and never accepts client-authored price or ownership.
/// </summary>
public partial class ShopNetwork : Node
{
    private const int ServerPeerId = 1;

    private readonly record struct PurchaseRequestKey(
        int MatchEpoch,
        int MatchPlayerId,
        string RequestId);

    private readonly Dictionary<PurchaseRequestKey, ShopPurchaseResult> _completedRequests = new();
    private readonly Dictionary<int, Dictionary<string, ShopPurchasedItem>> _receivedItemsByPeerId = new();
    private readonly HashSet<int> _pendingSnapshotOwnerPeerIds = new();
    private ShopPurchaseCoordinator? _coordinator;
    private RoundController? _roundController;
    private NetworkConnection? _networkConnection;
    private MatchEconomyNetwork? _economyNetwork;
    private MatchCharacterManager? _characterManager;
    private int _receivedSnapshotId;
    private int _nextSnapshotId;
    private bool _matchActive;
    private int _matchEpoch;
    private int _nextMatchEpoch;

    public event Action<ShopPurchaseResult>? PurchaseResultReceived;

    public bool IsReady => _matchActive
        && _matchEpoch > 0
        && _networkConnection?.IsConnectionEstablished == true;

    public void Initialize(
        ShopPurchaseCoordinator coordinator,
        RoundController roundController,
        NetworkConnection networkConnection,
        MatchEconomyNetwork economyNetwork,
        MatchCharacterManager characterManager)
    {
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        _roundController = roundController ?? throw new ArgumentNullException(nameof(roundController));
        _networkConnection = networkConnection ?? throw new ArgumentNullException(nameof(networkConnection));
        _economyNetwork = economyNetwork ?? throw new ArgumentNullException(nameof(economyNetwork));
        _characterManager = characterManager ?? throw new ArgumentNullException(nameof(characterManager));

        _roundController.PhaseChanged += HandlePhaseChanged;
        _networkConnection.PeerConnected += HandlePeerConnected;
        _characterManager.CharacterChanged += HandleCharactersChanged;
        _characterManager.CharacterInventoryChanged += HandleCharacterInventoryChanged;
        HandlePhaseChanged(_roundController.CurrentPhase);
    }

    /// <summary>
    /// Submits the same request path for the Host's local Player and remote Clients.
    /// </summary>
    public bool SubmitPurchase(string requestId, string itemId)
    {
        if (!_matchActive
            || _matchEpoch <= 0
            || _networkConnection?.IsConnectionEstablished != true
            || !_networkConnection.HasPeer
            || !Multiplayer.HasMultiplayerPeer()
            || string.IsNullOrWhiteSpace(requestId)
            || requestId.Length > 64
            || string.IsNullOrWhiteSpace(itemId))
        {
            return false;
        }

        if (Multiplayer.IsServer())
        {
            ProcessPurchase(Multiplayer.GetUniqueId(), _matchEpoch, requestId, itemId);
        }
        else
        {
            RpcId(
                ServerPeerId,
                MethodName.ReceivePurchaseIntent,
                _matchEpoch,
                requestId,
                itemId);
        }

        return true;
    }

    public void Unsubscribe()
    {
        if (_roundController is not null)
        {
            _roundController.PhaseChanged -= HandlePhaseChanged;
        }

        if (_networkConnection is not null)
        {
            _networkConnection.PeerConnected -= HandlePeerConnected;
        }

        if (_characterManager is not null)
        {
            _characterManager.CharacterChanged -= HandleCharactersChanged;
            _characterManager.CharacterInventoryChanged -= HandleCharacterInventoryChanged;
        }

        _completedRequests.Clear();
        _receivedItemsByPeerId.Clear();
        _pendingSnapshotOwnerPeerIds.Clear();
        PurchaseResultReceived = null;
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceivePurchaseIntent(int matchEpoch, string requestId, string itemId)
    {
        if (_networkConnection?.IsServer != true || !_matchActive)
        {
            return;
        }

        ProcessPurchase((int)Multiplayer.GetRemoteSenderId(), matchEpoch, requestId, itemId);
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveInventorySnapshotStarted(int matchEpoch, int snapshotId)
    {
        if (!_matchActive || matchEpoch <= 0 || matchEpoch != _matchEpoch || snapshotId <= _receivedSnapshotId)
        {
            return;
        }

        _receivedSnapshotId = snapshotId;
        _pendingSnapshotOwnerPeerIds.UnionWith(_receivedItemsByPeerId.Keys);
        _receivedItemsByPeerId.Clear();
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceivePurchasedItem(int matchEpoch, int snapshotId, int matchPlayerId, int ownerPeerId, string itemId, string instanceId)
    {
        if (!_matchActive || matchEpoch <= 0 || matchEpoch != _matchEpoch
            || snapshotId <= 0 || snapshotId != _receivedSnapshotId
            || matchPlayerId <= 0 || ownerPeerId <= 0
            || string.IsNullOrWhiteSpace(itemId) || string.IsNullOrWhiteSpace(instanceId))
        {
            return;
        }

        if (!_receivedItemsByPeerId.TryGetValue(ownerPeerId, out Dictionary<string, ShopPurchasedItem>? items))
        {
            items = new Dictionary<string, ShopPurchasedItem>(StringComparer.Ordinal);
            _receivedItemsByPeerId.Add(ownerPeerId, items);
        }

        items[instanceId] = new ShopPurchasedItem(matchPlayerId, ownerPeerId, itemId, instanceId);
        _pendingSnapshotOwnerPeerIds.Add(ownerPeerId);
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceivePurchaseInventorySnapshotCompleted(int matchEpoch, int snapshotId)
    {
        if (!_matchActive || matchEpoch <= 0 || matchEpoch != _matchEpoch
            || snapshotId <= 0 || snapshotId != _receivedSnapshotId)
        {
            return;
        }

        _pendingSnapshotOwnerPeerIds.UnionWith(_receivedItemsByPeerId.Keys);
        ApplyPendingPurchases();
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceivePurchaseResult(
        int matchEpoch,
        string requestId,
        int matchPlayerId,
        bool success,
        int failureValue,
        string itemId,
        string displayName,
        long price,
        string instanceId,
        int usedSlots)
    {
        if (!_matchActive || matchEpoch != _matchEpoch || matchEpoch <= 0
            || !Enum.IsDefined(typeof(ShopPurchaseFailure), failureValue))
        {
            return;
        }

        PurchaseResultReceived?.Invoke(new ShopPurchaseResult(
            requestId,
            matchPlayerId,
            success,
            (ShopPurchaseFailure)failureValue,
            itemId,
            displayName,
            price,
            instanceId,
            usedSlots));
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveMatchEpoch(int matchEpoch)
    {
        if (matchEpoch == 0)
        {
            _matchActive = false;
            _matchEpoch = 0;
            _completedRequests.Clear();
            _receivedItemsByPeerId.Clear();
            _pendingSnapshotOwnerPeerIds.Clear();
            _receivedSnapshotId = 0;
            return;
        }

        if (matchEpoch < 0 || matchEpoch <= _matchEpoch)
        {
            return;
        }

        _matchActive = true;
        _matchEpoch = matchEpoch;
        _completedRequests.Clear();
        _receivedItemsByPeerId.Clear();
        _pendingSnapshotOwnerPeerIds.Clear();
        _receivedSnapshotId = 0;
    }

    private void ProcessPurchase(int senderPeerId, int requestEpoch, string requestId, string itemId)
    {
        if (_coordinator is null
            || _roundController is null
            || _networkConnection?.IsServer != true
            || senderPeerId <= 0
            || string.IsNullOrWhiteSpace(requestId)
            || requestId.Length > 64
            || string.IsNullOrWhiteSpace(itemId))
        {
            return;
        }

        if (requestEpoch != _matchEpoch || requestEpoch <= 0 || !_matchActive)
        {
            SendResult(senderPeerId, requestEpoch, ShopPurchaseResult.Rejected(
                requestId,
                0,
                ShopPurchaseFailure.MatchInactive,
                itemId));
            return;
        }

        if (!_coordinator.TryResolveMatchPlayerId(senderPeerId, out int matchPlayerId))
        {
            SendResult(senderPeerId, requestEpoch, ShopPurchaseResult.Rejected(
                requestId,
                0,
                ShopPurchaseFailure.PlayerNotEligible,
                itemId));
            return;
        }


        PurchaseRequestKey key = new(requestEpoch, matchPlayerId, requestId);
        if (_completedRequests.TryGetValue(key, out ShopPurchaseResult cachedResult))
        {
            SendResult(senderPeerId, requestEpoch, cachedResult);
            return;
        }

        if (_completedRequests.Count >= 1024)
        {
            SendResult(senderPeerId, requestEpoch, ShopPurchaseResult.Rejected(
                requestId,
                matchPlayerId,
                ShopPurchaseFailure.RequestInvalid,
                itemId));
            return;
        }

        ShopPurchaseResult result = _coordinator.TryPurchase(senderPeerId, requestId, itemId);
        _completedRequests.Add(key, result);

        if (result.Success)
        {
            _economyNetwork?.PublishBalanceForMatchPlayer(matchPlayerId);
            // CharacterInventoryChanged emits the complete Host snapshot after the transaction commits.
        }

        SendResult(senderPeerId, requestEpoch, result);
    }

    private void SendResult(int senderPeerId, int matchEpoch, ShopPurchaseResult result)
    {
        if (!Multiplayer.HasMultiplayerPeer())
        {
            return;
        }

        if (senderPeerId == Multiplayer.GetUniqueId())
        {
            PurchaseResultReceived?.Invoke(result);
            return;
        }

        if (Array.IndexOf(Multiplayer.GetPeers(), senderPeerId) >= 0)
        {
            RpcId(
                senderPeerId,
                MethodName.ReceivePurchaseResult,
                matchEpoch,
                result.RequestId,
                result.MatchPlayerId,
                result.Success,
                (int)result.Failure,
                result.ItemId,
                result.DisplayName,
                result.Price,
                result.InstanceId,
                result.UsedSlots);
        }
    }


    private void HandlePhaseChanged(GameState.RoundPhase phase)
    {
        if (phase == GameState.RoundPhase.Inactive)
        {
            bool wasActive = _matchActive;
            _matchActive = false;
            _matchEpoch = 0;
            _completedRequests.Clear();
            _receivedItemsByPeerId.Clear();
            _pendingSnapshotOwnerPeerIds.Clear();
            _receivedSnapshotId = 0;
            if (wasActive && _networkConnection?.IsServer == true)
            {
                Rpc(MethodName.ReceiveMatchEpoch, 0);
            }

            return;
        }

        if (_matchActive)
        {
            return;
        }

        _matchActive = true;
        if (_networkConnection?.IsServer == true)
        {
            _nextMatchEpoch++;
            if (_nextMatchEpoch <= 0)
            {
                _nextMatchEpoch = 1;
            }

            _matchEpoch = _nextMatchEpoch;
            _completedRequests.Clear();
            Rpc(MethodName.ReceiveMatchEpoch, _matchEpoch);
            BroadcastPurchaseInventorySnapshot();
        }
    }

    private void HandlePeerConnected(long peerId)
    {
        if (_networkConnection?.IsServer == true
            && _matchActive
            && _matchEpoch > 0
            && peerId > 0
            && peerId <= int.MaxValue)
        {
            RpcId((int)peerId, MethodName.ReceiveMatchEpoch, _matchEpoch);
            CallDeferred(nameof(SendPurchaseInventorySnapshotToPeer), (int)peerId);
        }
    }

    private void HandleCharacterInventoryChanged(CharacterController character)
    {
        if (_networkConnection?.IsServer == true && _matchActive)
        {
            BroadcastPurchaseInventorySnapshot();
        }
    }

    private void HandleCharactersChanged()
    {
        if (_networkConnection?.IsServer == true)
        {
            if (_matchActive)
            {
                BroadcastPurchaseInventorySnapshot();
            }

            return;
        }

        ApplyPendingPurchases();
    }

    private void ApplyPendingPurchases()
    {
        if (_coordinator is null || _characterManager is null || _networkConnection?.IsServer == true)
        {
            return;
        }

        foreach (int ownerPeerId in _pendingSnapshotOwnerPeerIds.ToArray())
        {
            IReadOnlyCollection<ShopPurchasedItem> snapshot =
                _receivedItemsByPeerId.TryGetValue(ownerPeerId, out Dictionary<string, ShopPurchasedItem>? items)
                    ? items.Values.ToArray()
                    : Array.Empty<ShopPurchasedItem>();

            if (_coordinator.ApplyPurchaseInventorySnapshot(ownerPeerId, snapshot))
            {
                _pendingSnapshotOwnerPeerIds.Remove(ownerPeerId);
            }
        }
    }

    private void BroadcastPurchaseInventorySnapshot()
    {
        if (_networkConnection?.IsServer != true || !_matchActive || _coordinator is null
            || !Multiplayer.HasMultiplayerPeer())
        {
            return;
        }

        foreach (int peerId in Multiplayer.GetPeers())
        {
            SendPurchaseInventorySnapshotToPeer(peerId);
        }
    }

    private void SendPurchaseInventorySnapshotToPeer(int peerId)
    {
        if (_networkConnection?.IsServer != true || !_matchActive || _coordinator is null
            || peerId <= 0 || Array.IndexOf(Multiplayer.GetPeers(), peerId) < 0)
        {
            return;
        }

        _nextSnapshotId++;
        if (_nextSnapshotId <= 0)
        {
            _nextSnapshotId = 1;
        }

        RpcId(peerId, MethodName.ReceiveInventorySnapshotStarted, _matchEpoch, _nextSnapshotId);
        IReadOnlyList<ShopPurchasedItem> snapshot = _coordinator.BuildPurchaseInventorySnapshot();
        foreach (ShopPurchasedItem item in snapshot)
        {
            RpcId(
                peerId,
                MethodName.ReceivePurchasedItem,
                _matchEpoch,
                _nextSnapshotId,
                item.MatchPlayerId,
                item.OwnerPeerId,
                item.ItemId,
                item.InstanceId);
        }

        RpcId(peerId, MethodName.ReceivePurchaseInventorySnapshotCompleted, _matchEpoch, _nextSnapshotId);
    }
}
