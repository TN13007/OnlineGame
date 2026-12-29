using System;
using Godot;

/// <summary>
/// Projects only each MatchPlayer's own authoritative wallet balance to its current PeerId.
/// Wallet ownership and mutation remain in MatchController / MatchEconomyRuntime.
/// </summary>
public partial class MatchEconomyNetwork : Node
{
    private MatchController? _matchController;
    private bool _matchActive;
    private int _matchEpoch;
    private int _lastReceivedMatchEpoch;
    private long _localBalance;
    private bool _hasLocalBalance;

    public event Action? LocalBalanceChanged;

    public void Initialize(MatchController matchController)
    {
        _matchController = matchController ?? throw new ArgumentNullException(nameof(matchController));
    }

    public void SetMatchActive(bool active)
    {
        if (_matchActive == active)
        {
            return;
        }

        _matchActive = active;
        if (!active)
        {
            ClearLocalBalance();
            return;
        }

        if (IsServer())
        {
            _matchEpoch++;
            if (_matchEpoch <= 0)
            {
                _matchEpoch = 1;
            }

            // Send the epoch before private balances. Reliable ordering on this endpoint
            // prevents a delayed previous-Match balance from replacing a new one.
            Rpc(MethodName.ReceiveMatchEpoch, _matchEpoch);
        }
    }

    public void PublishAllBalances()
    {
        if (!_matchActive || !IsServer()
            || _matchController?.Roster is not MatchRoster roster
            || _matchController.Economy is not MatchEconomyRuntime economy)
        {
            return;
        }

        Rpc(MethodName.ReceiveMatchEpoch, _matchEpoch);
        foreach (MatchPlayer player in roster.Players)
        {
            PublishBalance(player.MatchPlayerId, economy);
        }
    }

    public void PublishBalanceForMatchPlayer(int matchPlayerId)
    {
        if (!_matchActive || !IsServer()
            || _matchController?.Roster is not MatchRoster roster
            || _matchController.Economy is not MatchEconomyRuntime economy
            || !roster.TryGetMatchPlayer(matchPlayerId, out _))
        {
            return;
        }

        PublishBalance(matchPlayerId, economy);
    }

    public bool TryGetLocalBalance(out long balance)
    {
        balance = 0;
        if (!_matchActive || !Multiplayer.HasMultiplayerPeer())
        {
            return false;
        }

        if (Multiplayer.IsServer())
        {
            return _matchController is not null
                && _matchController.Economy is MatchEconomyRuntime economy
                && _matchController.TryGetMatchPlayerId(Multiplayer.GetUniqueId(), out int matchPlayerId)
                && economy.TryGetBalance(matchPlayerId, out balance);
        }

        if (!_hasLocalBalance)
        {
            return false;
        }

        balance = _localBalance;
        return true;
    }

    public void ResetSession()
    {
        _matchActive = false;
        _matchEpoch = 0;
        _lastReceivedMatchEpoch = 0;
        ClearLocalBalance();
    }

    private void PublishBalance(int matchPlayerId, MatchEconomyRuntime economy)
    {
        if (_matchController is null
            || _matchController.IsForfeited(matchPlayerId)
            || !_matchController.TryGetPeerId(matchPlayerId, out int peerId)
            || !economy.TryGetBalance(matchPlayerId, out long balance))
        {
            return;
        }

        if (peerId == Multiplayer.GetUniqueId())
        {
            _localBalance = balance;
            _hasLocalBalance = true;
            LocalBalanceChanged?.Invoke();
            return;
        }

        if (Array.IndexOf(Multiplayer.GetPeers(), peerId) >= 0)
        {
            RpcId(peerId, MethodName.ReceivePrivateBalance, _matchEpoch, balance);
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = true,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveMatchEpoch(int matchEpoch)
    {
        if (matchEpoch <= 0 || matchEpoch < _lastReceivedMatchEpoch)
        {
            return;
        }

        if (matchEpoch > _lastReceivedMatchEpoch)
        {
            _lastReceivedMatchEpoch = matchEpoch;
            ClearLocalBalance();
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceivePrivateBalance(int matchEpoch, long balance)
    {
        if (matchEpoch <= 0 || balance < 0 || matchEpoch < _lastReceivedMatchEpoch)
        {
            return;
        }

        if (matchEpoch > _lastReceivedMatchEpoch)
        {
            _lastReceivedMatchEpoch = matchEpoch;
            ClearLocalBalance();
        }

        _localBalance = balance;
        _hasLocalBalance = true;
        LocalBalanceChanged?.Invoke();
    }

    private void ClearLocalBalance()
    {
        bool changed = _hasLocalBalance || _localBalance != 0;
        _localBalance = 0;
        _hasLocalBalance = false;
        if (changed)
        {
            LocalBalanceChanged?.Invoke();
        }
    }

    private bool IsServer()
    {
        return Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer();
    }
}
