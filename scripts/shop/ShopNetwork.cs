using System;
using System.Collections.Generic;
using Godot;
using System.Text;

/// <summary>
/// Transports Shop purchase intent/results and recipient-authorized firearm loadout projections.
/// It derives Player identity from RPC context and never accepts client-authored price or ownership.
/// </summary>
public partial class ShopNetwork : Node
{
    private const int ServerPeerId = 1;
    private const int MaxRequestIdLength = 64;
    private const int MaxItemIdLength = 64;
    private const double RequestBurstCapacity = 10.0;
    private const double RequestRefillPerSecond = 5.0;

    private readonly record struct PurchaseRequestKey(int MatchEpoch, int MatchPlayerId, string RequestId);
    private readonly record struct LoadoutRecipientKey(int PeerId, int MatchPlayerId);

    private sealed class RequestQuota
    {
        public double Tokens { get; set; } = RequestBurstCapacity;
        public double LastRefillSeconds { get; set; }
    }

    private sealed record SentLoadoutState(bool Visible, string Fingerprint);
    private sealed record ReceivedLoadout(int OwnerPeerId, string[] ItemIds, string[] InstanceIds);

    private readonly Dictionary<PurchaseRequestKey, ShopPurchaseResult> _successfulRequests = new();
    private readonly Dictionary<int, RequestQuota> _requestQuotas = new();
    private readonly Dictionary<LoadoutRecipientKey, SentLoadoutState> _sentLoadouts = new();
    private readonly Dictionary<int, long> _nextLoadoutRevisionByMatchPlayerId = new();
    private readonly Dictionary<int, ReceivedLoadout> _receivedLoadoutsByMatchPlayerId = new();
    private readonly Dictionary<int, long> _receivedLoadoutRevisionsByMatchPlayerId = new();
    private readonly HashSet<int> _pendingLoadoutApplies = new();

    private ShopPurchaseCoordinator? _coordinator;
    private RoundController? _roundController;
    private NetworkConnection? _networkConnection;
    private MatchEconomyNetwork? _economyNetwork;
    private MatchCharacterManager? _characterManager;
    private bool _matchActive;
    private int _matchEpoch;
    private int _nextMatchEpoch;

    public event Action<ShopPurchaseResult>? PurchaseResultReceived;

    public bool IsReady => _matchActive
        && _matchEpoch > 0
        && _networkConnection?.IsConnectionEstablished == true;

    public int CurrentMatchEpoch => _matchActive ? _matchEpoch : 0;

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
        _characterManager.CharacterInventoryContentChanged += HandleCharacterInventoryContentChanged;
        _characterManager.CharacterReplicationVisibilityChanged += HandleCharacterReplicationVisibilityChanged;
        HandlePhaseChanged(_roundController.CurrentPhase);
    }

    public bool SubmitPurchase(string requestId, string itemId)
    {
        if (!_matchActive
            || _matchEpoch <= 0
            || _networkConnection?.IsConnectionEstablished != true
            || !_networkConnection.HasPeer
            || !Multiplayer.HasMultiplayerPeer()
            || string.IsNullOrWhiteSpace(requestId)
            || requestId.Length > MaxRequestIdLength
            || string.IsNullOrWhiteSpace(itemId)
            || itemId.Length > MaxItemIdLength)
        {
            return false;
        }

        if (Multiplayer.IsServer())
        {
            ProcessPurchase(Multiplayer.GetUniqueId(), _matchEpoch, requestId, itemId);
        }
        else
        {
            RpcId(ServerPeerId, MethodName.ReceivePurchaseIntent, _matchEpoch, requestId, itemId);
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
            _characterManager.CharacterInventoryContentChanged -= HandleCharacterInventoryContentChanged;
            _characterManager.CharacterReplicationVisibilityChanged -= HandleCharacterReplicationVisibilityChanged;
        }

        ClearMatchState();
        PurchaseResultReceived = null;
    }

    internal bool TryConsumeRequestQuota(int matchPlayerId, double nowSeconds)
    {
        if (matchPlayerId <= 0 || !double.IsFinite(nowSeconds))
        {
            return false;
        }

        if (!_requestQuotas.TryGetValue(matchPlayerId, out RequestQuota? quota))
        {
            quota = new RequestQuota { LastRefillSeconds = nowSeconds };
            _requestQuotas.Add(matchPlayerId, quota);
        }

        double elapsed = Math.Max(0.0, nowSeconds - quota.LastRefillSeconds);
        quota.Tokens = Math.Min(RequestBurstCapacity, quota.Tokens + elapsed * RequestRefillPerSecond);
        quota.LastRefillSeconds = nowSeconds;
        if (quota.Tokens < 1.0)
        {
            return false;
        }

        quota.Tokens -= 1.0;
        return true;
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceivePurchaseIntent(int matchEpoch, string requestId, string itemId)
    {
        if (_networkConnection?.IsServer != true || !_matchActive)
        {
            return;
        }

        ProcessPurchase((int)Multiplayer.GetRemoteSenderId(), matchEpoch, requestId, itemId);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveLoadout(
        int matchEpoch,
        int matchPlayerId,
        int ownerPeerId,
        long revision,
        string[] itemIds,
        string[] instanceIds)
    {
        if (!_matchActive
            || matchEpoch <= 0
            || matchEpoch != _matchEpoch
            || matchPlayerId <= 0
            || ownerPeerId <= 0
            || revision <= 0
            || itemIds is null
            || instanceIds is null
            || itemIds.Length != instanceIds.Length
            || itemIds.Length > CharacterInventory.SlotCapacity)
        {
            return;
        }

        HashSet<string> uniqueInstanceIds = new(StringComparer.Ordinal);
        for (int index = 0; index < itemIds.Length; index++)
        {
            if (string.IsNullOrWhiteSpace(itemIds[index])
                || itemIds[index].Length > MaxItemIdLength
                || string.IsNullOrWhiteSpace(instanceIds[index])
                || !uniqueInstanceIds.Add(instanceIds[index]))
            {
                return;
            }
        }

        if (!TryAcceptLoadoutRevision(matchPlayerId, revision))
        {
            return;
        }

        _receivedLoadoutsByMatchPlayerId[matchPlayerId] = new ReceivedLoadout(
            ownerPeerId,
            (string[])itemIds.Clone(),
            (string[])instanceIds.Clone());
        _pendingLoadoutApplies.Add(matchPlayerId);
        ApplyPendingLoadouts();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveLoadoutInvalidated(
        int matchEpoch,
        int matchPlayerId,
        int ownerPeerId,
        long revision)
    {
        if (!_matchActive
            || matchEpoch <= 0
            || matchEpoch != _matchEpoch
            || matchPlayerId <= 0
            || ownerPeerId <= 0
            || revision <= 0
            || !TryAcceptLoadoutRevision(matchPlayerId, revision))
        {
            return;
        }

        _receivedLoadoutsByMatchPlayerId.Remove(matchPlayerId);
        _pendingLoadoutApplies.Remove(matchPlayerId);
        _coordinator?.ApplyPurchaseInventorySnapshot(ownerPeerId, Array.Empty<ShopPurchasedItem>());
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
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
        if (!_matchActive
            || matchEpoch != _matchEpoch
            || matchEpoch <= 0
            || !Enum.IsDefined(typeof(ShopPurchaseFailure), failureValue))
        {
            return;
        }

        PurchaseResultReceived?.Invoke(new ShopPurchaseResult(
            requestId, matchPlayerId, success, (ShopPurchaseFailure)failureValue,
            itemId, displayName, price, instanceId, usedSlots));
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveMatchEpoch(int matchEpoch)
    {
        if (matchEpoch == 0)
        {
            _matchActive = false;
            _matchEpoch = 0;
            ClearMatchState();
            return;
        }

        if (matchEpoch < 0 || matchEpoch <= _matchEpoch)
        {
            return;
        }

        ClearMatchState();
        _matchActive = true;
        _matchEpoch = matchEpoch;
    }

    private void ProcessPurchase(int senderPeerId, int requestEpoch, string requestId, string itemId)
    {
        if (_coordinator is null
            || _roundController is null
            || _networkConnection?.IsServer != true
            || senderPeerId <= 0)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(requestId)
            || requestId.Length > MaxRequestIdLength
            || string.IsNullOrWhiteSpace(itemId)
            || itemId.Length > MaxItemIdLength)
        {
            SendResult(senderPeerId, requestEpoch, ShopPurchaseResult.Rejected(
                requestId ?? string.Empty, 0, ShopPurchaseFailure.RequestInvalid, itemId ?? string.Empty));
            return;
        }

        if (requestEpoch != _matchEpoch || requestEpoch <= 0 || !_matchActive)
        {
            SendResult(senderPeerId, requestEpoch, ShopPurchaseResult.Rejected(
                requestId, 0, ShopPurchaseFailure.MatchInactive, itemId));
            return;
        }

        if (!_coordinator.TryResolveMatchPlayerId(senderPeerId, out int matchPlayerId))
        {
            SendResult(senderPeerId, requestEpoch, ShopPurchaseResult.Rejected(
                requestId, 0, ShopPurchaseFailure.PlayerNotEligible, itemId));
            return;
        }

        // Successful idempotent replays are cheap and must remain retryable after reconnect.
        // New transaction attempts are rate-limited before catalog/Inventory validation.
        PurchaseRequestKey key = new(requestEpoch, matchPlayerId, requestId);
        if (_successfulRequests.TryGetValue(key, out ShopPurchaseResult cachedResult))
        {
            if (!string.Equals(cachedResult.ItemId, itemId, StringComparison.Ordinal))
            {
                SendResult(senderPeerId, requestEpoch, ShopPurchaseResult.Rejected(
                    requestId, matchPlayerId, ShopPurchaseFailure.RequestIdReused, itemId));
                return;
            }

            SendResult(senderPeerId, requestEpoch, cachedResult);
            return;
        }

        // Rejected attempts are not cached, so the same ID may succeed after conditions change.
        double nowSeconds = Time.GetTicksMsec() * 0.001;
        if (!TryConsumeRequestQuota(matchPlayerId, nowSeconds))
        {
            SendResult(senderPeerId, requestEpoch, ShopPurchaseResult.Rejected(
                requestId, matchPlayerId, ShopPurchaseFailure.RateLimited, itemId));
            return;
        }

        ShopPurchaseResult result = _coordinator.TryPurchase(senderPeerId, requestId, itemId);
        if (result.Success)
        {
            _successfulRequests.Add(key, result);
            _economyNetwork?.PublishBalanceForMatchPlayer(matchPlayerId);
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
            RpcId(senderPeerId, MethodName.ReceivePurchaseResult,
                matchEpoch, result.RequestId, result.MatchPlayerId, result.Success,
                (int)result.Failure, result.ItemId, result.DisplayName, result.Price,
                result.InstanceId, result.UsedSlots);
        }
    }

    private void HandlePhaseChanged(GameState.RoundPhase phase)
    {
        if (phase == GameState.RoundPhase.Inactive)
        {
            bool wasActive = _matchActive;
            _matchActive = false;
            _matchEpoch = 0;
            ClearMatchState();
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
            ClearMatchState();
            Rpc(MethodName.ReceiveMatchEpoch, _matchEpoch);
            CallDeferred(nameof(BroadcastVisibleLoadouts));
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
            int recipientPeerId = (int)peerId;
            RpcId(recipientPeerId, MethodName.ReceiveMatchEpoch, _matchEpoch);
            CallDeferred(nameof(SendInitialLoadoutsToPeer), recipientPeerId);
        }
    }

    private void HandleCharacterInventoryContentChanged(CharacterController character)
    {
        if (_networkConnection?.IsServer != true || !_matchActive)
        {
            return;
        }

        foreach (int peerId in Multiplayer.GetPeers())
        {
            SendLoadoutUpdateToPeer(character, peerId, force: false);
        }
    }

    private void HandleCharacterReplicationVisibilityChanged(
        CharacterController character,
        int peerId,
        bool visible)
    {
        if (_networkConnection?.IsServer == true && _matchActive)
        {
            SendLoadoutUpdateToPeer(character, peerId, force: true, visibilityOverride: visible);
        }
    }

    private void HandleCharactersChanged()
    {
        if (_networkConnection?.IsServer == true)
        {
            if (_matchActive)
            {
                CallDeferred(nameof(BroadcastVisibleLoadouts));
            }

            return;
        }

        ApplyPendingLoadouts();
    }

    private void ApplyPendingLoadouts()
    {
        if (_coordinator is null || _characterManager is null || _networkConnection?.IsServer == true)
        {
            return;
        }

        foreach (int matchPlayerId in new List<int>(_pendingLoadoutApplies))
        {
            if (!_receivedLoadoutsByMatchPlayerId.TryGetValue(matchPlayerId, out ReceivedLoadout? loadout))
            {
                _pendingLoadoutApplies.Remove(matchPlayerId);
                continue;
            }

            int localPeerId = Multiplayer.GetUniqueId();
            CharacterController? visibleCharacter = null;
            if (loadout.OwnerPeerId != localPeerId
                && !_characterManager.TryGetCharacterByPeerId(loadout.OwnerPeerId, out visibleCharacter))
            {
                // Keep the Host-authorized state pending until MultiplayerSynchronizer creates
                // the Character for this recipient. Never apply a remote loadout to an absent node.
                continue;
            }

            if (loadout.OwnerPeerId != localPeerId
                && (visibleCharacter is null
                    || !GodotObject.IsInstanceValid(visibleCharacter)
                    || !visibleCharacter.Visible))
            {
                continue;
            }

            List<ShopPurchasedItem> snapshot = new(loadout.ItemIds.Length);
            for (int index = 0; index < loadout.ItemIds.Length; index++)
            {
                snapshot.Add(new ShopPurchasedItem(
                    matchPlayerId, loadout.OwnerPeerId, loadout.ItemIds[index], loadout.InstanceIds[index]));
            }

            if (_coordinator.ApplyPurchaseInventorySnapshot(loadout.OwnerPeerId, snapshot))
            {
                _pendingLoadoutApplies.Remove(matchPlayerId);
            }
        }
    }

    private void BroadcastVisibleLoadouts()
    {
        if (_networkConnection?.IsServer != true
            || !_matchActive
            || _coordinator is null
            || _characterManager is null
            || !Multiplayer.HasMultiplayerPeer())
        {
            return;
        }

        foreach (int peerId in Multiplayer.GetPeers())
        {
            foreach (CharacterController character in _characterManager.Characters)
            {
                if (GodotObject.IsInstanceValid(character))
                {
                    SendLoadoutUpdateToPeer(character, peerId, force: true);
                }
            }
        }
    }

    private void SendInitialLoadoutsToPeer(int peerId)
    {
        if (_networkConnection?.IsServer != true
            || !_matchActive
            || _coordinator is null
            || _characterManager is null
            || peerId <= 0
            || Array.IndexOf(Multiplayer.GetPeers(), peerId) < 0)
        {
            return;
        }

        foreach (CharacterController character in _characterManager.Characters)
        {
            if (GodotObject.IsInstanceValid(character))
            {
                SendLoadoutUpdateToPeer(character, peerId, force: true);
            }
        }
    }

    private void SendLoadoutUpdateToPeer(
        CharacterController character,
        int recipientPeerId,
        bool force,
        bool? visibilityOverride = null)
    {
        if (_networkConnection?.IsServer != true
            || !_matchActive
            || _coordinator is null
            || _characterManager is null
            || recipientPeerId <= 0
            || Array.IndexOf(Multiplayer.GetPeers(), recipientPeerId) < 0
            || !_characterManager.TryGetMatchPlayerId(character, out int matchPlayerId)
            || !_coordinator.TryGetCurrentPeerId(matchPlayerId, out int ownerPeerId))
        {
            return;
        }

        LoadoutRecipientKey key = new(recipientPeerId, matchPlayerId);
        bool visible = visibilityOverride
            ?? (ownerPeerId == recipientPeerId || character.IsReplicationVisibleTo(recipientPeerId));

        _sentLoadouts.TryGetValue(key, out SentLoadoutState? previous);
        if (!visible)
        {
            if (previous is null || !previous.Visible)
            {
                return;
            }

            // No purchased firearms were ever disclosed, so there is nothing to invalidate.
            _sentLoadouts[key] = new SentLoadoutState(false, string.Empty);
            if (string.IsNullOrEmpty(previous.Fingerprint))
            {
                return;
            }

            RpcId(
                recipientPeerId,
                MethodName.ReceiveLoadoutInvalidated,
                _matchEpoch,
                matchPlayerId,
                ownerPeerId,
                NextLoadoutRevision(matchPlayerId));
            return;
        }

        IReadOnlyList<ShopPurchasedItem> items =
            _coordinator.BuildPurchaseInventorySnapshot(matchPlayerId, ownerPeerId);
        string fingerprint = BuildFingerprint(items);

        if (!force
            && previous is not null
            && previous.Visible
            && string.Equals(previous.Fingerprint, fingerprint, StringComparison.Ordinal))
        {
            return;
        }

        // Empty inventories are the normal case in spectating/visibility tests. Do not emit
        // reliable RPCs for them unless they clear a previously disclosed firearm list.
        if (items.Count == 0 && (previous is null || !previous.Visible || string.IsNullOrEmpty(previous.Fingerprint)))
        {
            _sentLoadouts[key] = new SentLoadoutState(true, string.Empty);
            return;
        }

        _sentLoadouts[key] = new SentLoadoutState(true, fingerprint);
        string[] itemIds = new string[items.Count];
        string[] instanceIds = new string[items.Count];
        for (int index = 0; index < items.Count; index++)
        {
            itemIds[index] = items[index].ItemId;
            instanceIds[index] = items[index].InstanceId;
        }

        RpcId(
            recipientPeerId,
            MethodName.ReceiveLoadout,
            _matchEpoch,
            matchPlayerId,
            ownerPeerId,
            NextLoadoutRevision(matchPlayerId),
            itemIds,
            instanceIds);
    }

    private long NextLoadoutRevision(int matchPlayerId)
    {
        _nextLoadoutRevisionByMatchPlayerId.TryGetValue(matchPlayerId, out long current);
        if (current == long.MaxValue)
        {
            throw new InvalidOperationException(
                $"Shop loadout revision exhausted for MatchPlayerId {matchPlayerId}.");
        }

        long next = current + 1;
        _nextLoadoutRevisionByMatchPlayerId[matchPlayerId] = next;
        return next;
    }

    private bool TryAcceptLoadoutRevision(int matchPlayerId, long revision)
    {
        if (_receivedLoadoutRevisionsByMatchPlayerId.TryGetValue(matchPlayerId, out long current)
            && revision <= current)
        {
            return false;
        }

        _receivedLoadoutRevisionsByMatchPlayerId[matchPlayerId] = revision;
        return true;
    }

    private static string BuildFingerprint(IReadOnlyList<ShopPurchasedItem> items)
    {
        StringBuilder builder = new();
        foreach (ShopPurchasedItem item in items)
        {
            builder.Append(item.ItemId).Append('\0').Append(item.InstanceId).Append('\n');
        }

        return builder.ToString();
    }

    internal bool HasReceivedLoadoutForPeer(int ownerPeerId, string instanceId)
    {
        foreach (ReceivedLoadout loadout in _receivedLoadoutsByMatchPlayerId.Values)
        {
            if (loadout.OwnerPeerId == ownerPeerId
                && Array.IndexOf(loadout.InstanceIds, instanceId) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private void ClearMatchState()
    {
        _successfulRequests.Clear();
        _requestQuotas.Clear();
        _sentLoadouts.Clear();
        _nextLoadoutRevisionByMatchPlayerId.Clear();
        _receivedLoadoutsByMatchPlayerId.Clear();
        _receivedLoadoutRevisionsByMatchPlayerId.Clear();
        _pendingLoadoutApplies.Clear();
    }
}
