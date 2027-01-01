using System;
using System.Collections.Generic;

public readonly record struct MatchEconomyPlayerSettlement(
    int MatchPlayerId,
    int TeamId,
    long BalanceBefore,
    long TeamPayout,
    long PersonalReward,
    long BalanceAfter);

public sealed record MatchEconomySettlement(
    int RoundIndex,
    int? WinningTeamId,
    IReadOnlyList<MatchEconomyPlayerSettlement> Players,
    int TeamALossStreakBefore,
    int TeamALossStreakAfter,
    int TeamBLossStreakBefore,
    int TeamBLossStreakAfter);

/// <summary>
/// Match-scoped authoritative wallets and exactly-once personal/Team Round rewards.
/// The roster supplies stable Match identity and permanent Forfeit eligibility.
/// </summary>
public sealed class MatchEconomyRuntime
{
    private readonly MatchRoster _roster;
    private readonly Dictionary<int, long> _balances = new();
    private readonly int[] _teamLossStreaks = new int[2];
    private readonly Dictionary<int, long> _pendingPersonalRewards = new();
    private readonly HashSet<RewardEventKey> _recordedRewardEvents = new();
    private readonly HashSet<int> _settledRoundIndices = new();
    private int? _activeRoundIndex;

    private readonly record struct RewardEventKey(
        int RoundIndex,
        RewardEventType EventType,
        int SubjectMatchPlayerId);

    private enum RewardEventType
    {
        Kill = 0,
        BombPlant = 1,
        BombDefuse = 2
    }

    public MatchEconomyRuntime(MatchRoster roster)
    {
        _roster = roster ?? throw new ArgumentNullException(nameof(roster));
        if (roster.Count == 0)
        {
            throw new ArgumentException("Match economy requires a non-empty committed roster.", nameof(roster));
        }

        foreach (MatchPlayer player in roster.Players)
        {
            if (player.MatchPlayerId <= 0 || player.Team is < 0 or > 1
                || !_balances.TryAdd(player.MatchPlayerId, MatchEconomyRules.StartingBalance))
            {
                throw new ArgumentException("Match roster contains an invalid or duplicate MatchPlayer identity.", nameof(roster));
            }
        }
    }

    public int? ActiveRoundIndex => _activeRoundIndex;

    public bool TryGetBalance(int matchPlayerId, out long balance)
    {
        return _balances.TryGetValue(matchPlayerId, out balance);
    }

    /// <summary>
    /// Debits one MatchPlayer wallet without publishing a projection. The caller publishes only
    /// after the corresponding gameplay mutation has committed.
    /// </summary>
    public bool TrySpend(int matchPlayerId, long amount)
    {
        if (amount <= 0
            || _roster.IsForfeited(matchPlayerId)
            || !_balances.TryGetValue(matchPlayerId, out long balance)
            || balance < amount)
        {
            return false;
        }

        _balances[matchPlayerId] = balance - amount;
        return true;
    }

    public int GetTeamLossStreak(int teamId)
    {
        ValidateTeamId(teamId);
        return _teamLossStreaks[teamId];
    }

    public bool BeginRound(int roundIndex)
    {
        if (roundIndex <= 0
            || _activeRoundIndex is not null
            || roundIndex != _settledRoundIndices.Count + 1
            || _settledRoundIndices.Contains(roundIndex))
        {
            return false;
        }

        _activeRoundIndex = roundIndex;
        _pendingPersonalRewards.Clear();
        _recordedRewardEvents.Clear();
        return true;
    }

    public bool TryRecordKillReward(
        int roundIndex,
        int killerMatchPlayerId,
        int victimMatchPlayerId,
        string weaponItemId)
    {
        if (!CanRecordFor(roundIndex, killerMatchPlayerId)
            || victimMatchPlayerId <= 0
            || victimMatchPlayerId == killerMatchPlayerId
            || !_roster.TryGetMatchPlayer(killerMatchPlayerId, out MatchPlayer? killer)
            || !_roster.TryGetMatchPlayer(victimMatchPlayerId, out MatchPlayer? victim)
            || killer is null
            || victim is null
            || killer.Team == victim.Team
            || _roster.IsForfeited(victimMatchPlayerId)
            || !MatchEconomyRules.TryGetKillReward(weaponItemId, out long reward))
        {
            return false;
        }

        // A MatchPlayer can be eliminated only once in a Round. Using the victim identity
        // prevents duplicate lethal callbacks from paying the same kill more than once.
        return TryRecordPersonalReward(
            new RewardEventKey(roundIndex, RewardEventType.Kill, victimMatchPlayerId),
            killerMatchPlayerId,
            reward);
    }

    public bool TryRecordBombReward(
        int roundIndex,
        int actorMatchPlayerId,
        MatchEconomyAction action)
    {
        if (!CanRecordFor(roundIndex, actorMatchPlayerId))
        {
            return false;
        }

        RewardEventType eventType;
        switch (action)
        {
            case MatchEconomyAction.BombPlant:
                eventType = RewardEventType.BombPlant;
                break;
            case MatchEconomyAction.BombDefuse:
                eventType = RewardEventType.BombDefuse;
                break;
            default:
                return false;
        }

        // One objective Bomb can be successfully planted and defused at most once per Round.
        return TryRecordPersonalReward(
            new RewardEventKey(roundIndex, eventType, 0),
            actorMatchPlayerId,
            MatchEconomyRules.GetBombActionReward(action));
    }

    public bool TrySettleRound(
        RoundResult result,
        IReadOnlyCollection<int> participatingMatchPlayerIds)
    {
        return TrySettleRound(result, participatingMatchPlayerIds, out _);
    }

    public bool TrySettleRound(
        RoundResult result,
        IReadOnlyCollection<int> participatingMatchPlayerIds,
        out MatchEconomySettlement? settlement)
    {
        settlement = null;
        if (result is null
            || participatingMatchPlayerIds is null
            || _activeRoundIndex != result.RoundIndex
            || _settledRoundIndices.Contains(result.RoundIndex))
        {
            return false;
        }

        HashSet<int> participantIds = new();
        foreach (int matchPlayerId in participatingMatchPlayerIds)
        {
            if (!participantIds.Add(matchPlayerId)
                || !_roster.TryGetMatchPlayer(matchPlayerId, out MatchPlayer? participant)
                || participant is null
                || _roster.IsForfeited(matchPlayerId))
            {
                return false;
            }
        }

        int[] previousLossStreaks = { _teamLossStreaks[0], _teamLossStreaks[1] };
        long[] teamPayouts = new long[2];
        int[] nextLossStreaks = new int[2];
        Dictionary<int, long> credits = new();

        for (int teamId = 0; teamId < 2; teamId++)
        {
            teamPayouts[teamId] = MatchEconomyRules.GetTeamRoundPayout(
                teamId,
                result.WinningTeamId,
                _teamLossStreaks[teamId],
                out nextLossStreaks[teamId]);
        }

        Dictionary<int, long> nextBalances = new();
        List<MatchEconomyPlayerSettlement> playerSettlements = new();
        try
        {
            foreach (int matchPlayerId in participantIds)
            {
                _roster.TryGetMatchPlayer(matchPlayerId, out MatchPlayer? participant);
                AddCredit(credits, matchPlayerId, teamPayouts[participant!.Team]);
            }

            foreach (KeyValuePair<int, long> personalReward in _pendingPersonalRewards)
            {
                AddCredit(credits, personalReward.Key, personalReward.Value);
            }

            foreach (KeyValuePair<int, long> credit in credits)
            {
                if (!_roster.TryGetMatchPlayer(credit.Key, out MatchPlayer? creditedPlayer)
                    || creditedPlayer is null)
                {
                    return false;
                }

                long balanceBefore = _balances[credit.Key];
                long balanceAfter = checked(balanceBefore + credit.Value);
                long teamPayout = participantIds.Contains(credit.Key)
                    ? teamPayouts[creditedPlayer.Team]
                    : 0;
                long personalReward = _pendingPersonalRewards.TryGetValue(credit.Key, out long reward)
                    ? reward
                    : 0;

                nextBalances.Add(credit.Key, balanceAfter);
                playerSettlements.Add(new MatchEconomyPlayerSettlement(
                    credit.Key,
                    creditedPlayer.Team,
                    balanceBefore,
                    teamPayout,
                    personalReward,
                    balanceAfter));
            }
        }
        catch (OverflowException)
        {
            // Do not partially apply a settlement if the long balance representation overflows.
            return false;
        }

        foreach (KeyValuePair<int, long> nextBalance in nextBalances)
        {
            _balances[nextBalance.Key] = nextBalance.Value;
        }

        _teamLossStreaks[0] = nextLossStreaks[0];
        _teamLossStreaks[1] = nextLossStreaks[1];
        _settledRoundIndices.Add(result.RoundIndex);
        _activeRoundIndex = null;
        _pendingPersonalRewards.Clear();
        _recordedRewardEvents.Clear();
        settlement = new MatchEconomySettlement(
            result.RoundIndex,
            result.WinningTeamId,
            Array.AsReadOnly(playerSettlements.ToArray()),
            previousLossStreaks[0],
            nextLossStreaks[0],
            previousLossStreaks[1],
            nextLossStreaks[1]);
        return true;
    }

    private bool CanRecordFor(int roundIndex, int actorMatchPlayerId)
    {
        return _activeRoundIndex == roundIndex
            && actorMatchPlayerId > 0
            && _balances.ContainsKey(actorMatchPlayerId)
            && !_roster.IsForfeited(actorMatchPlayerId);
    }

    private bool TryRecordPersonalReward(
        RewardEventKey eventKey,
        int matchPlayerId,
        long reward)
    {
        if (reward <= 0 || !_recordedRewardEvents.Add(eventKey))
        {
            return false;
        }

        try
        {
            long previous = _pendingPersonalRewards.TryGetValue(matchPlayerId, out long value)
                ? value
                : 0;
            _pendingPersonalRewards[matchPlayerId] = checked(previous + reward);
            return true;
        }
        catch (OverflowException)
        {
            _recordedRewardEvents.Remove(eventKey);
            return false;
        }
    }

    private static void AddCredit(Dictionary<int, long> credits, int matchPlayerId, long amount)
    {
        if (amount <= 0)
        {
            return;
        }

        long previous = credits.TryGetValue(matchPlayerId, out long value) ? value : 0;
        credits[matchPlayerId] = checked(previous + amount);
    }

    private static void ValidateTeamId(int teamId)
    {
        if (teamId is not 0 and not 1)
        {
            throw new ArgumentOutOfRangeException(nameof(teamId));
        }
    }
}
