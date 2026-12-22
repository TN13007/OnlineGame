using System;

/// <summary>
/// Immutable result of one completed Round. A Draw has no winning TeamId.
/// </summary>
public sealed class RoundResult
{
    public int RoundIndex { get; }
    public int? WinningTeamId { get; }
    public RoundOutcomeReason Reason { get; }
    public bool IsDraw => WinningTeamId is null;

    private RoundResult(int roundIndex, int? winningTeamId, RoundOutcomeReason reason)
    {
        if (roundIndex < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(roundIndex));
        }

        if (winningTeamId is not null && winningTeamId is not 0 and not 1)
        {
            throw new ArgumentOutOfRangeException(nameof(winningTeamId));
        }

        if (!Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(reason));
        }

        if (winningTeamId is null && reason != RoundOutcomeReason.BothTeamsCannotContinue)
        {
            throw new ArgumentException(
                "Only a mutual team-continuation failure can produce a Draw in the current outcome contract.",
                nameof(reason));
        }

        if (winningTeamId is not null && reason == RoundOutcomeReason.BothTeamsCannotContinue)
        {
            throw new ArgumentException(
                "A mutual team-continuation failure cannot produce a Team win.",
                nameof(reason));
        }

        RoundIndex = roundIndex;
        WinningTeamId = winningTeamId;
        Reason = reason;
    }

    public static RoundResult TeamWin(int roundIndex, int winningTeamId, RoundOutcomeReason reason)
    {
        return new RoundResult(roundIndex, winningTeamId, reason);
    }

    public static RoundResult Draw(int roundIndex, RoundOutcomeReason reason)
    {
        return new RoundResult(roundIndex, null, reason);
    }
}

public enum RoundOutcomeReason
{
    TeamCannotContinue = 0,
    BothTeamsCannotContinue = 1,
    RoundClockExpired = 2,
    BombDefused = 3,
    BombDetonated = 4,
    DefendersCannotContinueAfterPlant = 5
}

public enum RoundTerminalEvent
{
    None = 0,
    RoundClockExpired = 1,
    BombDefused = 2,
    BombDetonated = 3
}
