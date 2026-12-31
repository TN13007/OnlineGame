using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Owns the ordered Match workflow after RoundController commits a RoundResult:
/// score commit, exactly-once settlement, balance publication, logging and Match end.
/// </summary>
public sealed class MatchRoundResultCoordinator : IDisposable
{
    private readonly RoundController _roundController;
    private readonly NetworkConnection _networkConnection;
    private readonly MatchController _matchController;
    private readonly RoomLobby _roomLobby;
    private readonly MatchEconomyNetwork _economyNetwork;
    private bool _attached;

    public MatchRoundResultCoordinator(
        RoundController roundController,
        NetworkConnection networkConnection,
        MatchController matchController,
        RoomLobby roomLobby,
        MatchEconomyNetwork economyNetwork)
    {
        _roundController = roundController ?? throw new ArgumentNullException(nameof(roundController));
        _networkConnection = networkConnection ?? throw new ArgumentNullException(nameof(networkConnection));
        _matchController = matchController ?? throw new ArgumentNullException(nameof(matchController));
        _roomLobby = roomLobby ?? throw new ArgumentNullException(nameof(roomLobby));
        _economyNetwork = economyNetwork ?? throw new ArgumentNullException(nameof(economyNetwork));
    }

    public void Attach()
    {
        if (_attached)
        {
            return;
        }

        _roundController.RoundResultCommitted += OnRoundResultCommitted;
        _attached = true;
    }

    public void Dispose()
    {
        if (!_attached)
        {
            return;
        }

        _roundController.RoundResultCommitted -= OnRoundResultCommitted;
        _attached = false;
    }

    private void OnRoundResultCommitted(RoundResult result)
    {
        if (!_networkConnection.IsServer)
        {
            return;
        }

        if (!_matchController.RecordRoundResult(result))
        {
            AbortActiveMatch(
                $"[Match][Host] MatchRuntime rejected RoundResult {result.RoundIndex}; aborting Match because the Round has already resolved.");
            return;
        }

        if (_matchController.Economy is not MatchEconomyRuntime economy
            || !economy.TrySettleRound(
                result,
                _roundController.GetPayoutEligibleMatchPlayerIds(),
                out MatchEconomySettlement? settlement)
            || settlement is null)
        {
            AbortActiveMatch(
                $"[Economy][Host] Accepted RoundResult {result.RoundIndex} could not be settled exactly once; aborting Match to prevent score/wallet divergence.");
            return;
        }

        _economyNetwork.PublishAllBalances();
        LogEconomySettlement(settlement);

        string winner = result.WinningTeamId is int winnerTeam
            ? $"Team {winnerTeam + 1}"
            : "Draw";
        GD.Print(
            $"[Match][Host] Team A {_matchController.TeamAScore} - " +
            $"{_matchController.TeamBScore} Team B. Round {result.RoundIndex}: {winner} ({result.Reason}).");

        if (_matchController.IsComplete)
        {
            _roomLobby.RequestMatchEnd();
        }
    }

    private void AbortActiveMatch(string reason)
    {
        GD.PushError(reason);
        if (_roomLobby.IsMatchActive)
        {
            _roomLobby.RequestMatchEnd();
        }
    }

    private static void LogEconomySettlement(MatchEconomySettlement settlement)
    {
        List<string> playerEntries = new();
        foreach (MatchEconomyPlayerSettlement playerSettlement in settlement.Players)
        {
            playerEntries.Add(
                $"P{playerSettlement.MatchPlayerId}/T{playerSettlement.TeamId}: ${playerSettlement.BalanceBefore} -> ${playerSettlement.BalanceAfter} " +
                $"(team +${playerSettlement.TeamPayout}, personal +${playerSettlement.PersonalReward})");
        }

        string winner = settlement.WinningTeamId is int winnerTeam
            ? $"Team {winnerTeam}"
            : "Draw";
        GD.Print(
            $"[Economy][Host] Settled Round {settlement.RoundIndex}; winner={winner}; " +
            $"loss streak A {settlement.TeamALossStreakBefore}->{settlement.TeamALossStreakAfter}, " +
            $"B {settlement.TeamBLossStreakBefore}->{settlement.TeamBLossStreakAfter}; " +
            $"players=[{string.Join("; ", playerEntries)}].");
    }
}