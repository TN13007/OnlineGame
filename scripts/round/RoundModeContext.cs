using System;

/// <summary>Shared Round facts supplied once when a Mode begins its Round.</summary>
public readonly record struct RoundModeStartContext
{
    public int RoundIndex { get; }
    public int PlayedRoundsBeforeRound { get; }
    public double TimeLimitSeconds { get; }

    public RoundModeStartContext(
        int roundIndex,
        int playedRoundsBeforeRound,
        double timeLimitSeconds)
    {
        if (roundIndex < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(roundIndex));
        }

        if (playedRoundsBeforeRound < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(playedRoundsBeforeRound));
        }

        if (!double.IsFinite(timeLimitSeconds) || timeLimitSeconds <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(timeLimitSeconds));
        }

        RoundIndex = roundIndex;
        PlayedRoundsBeforeRound = playedRoundsBeforeRound;
        TimeLimitSeconds = timeLimitSeconds;
    }
}

/// <summary>
/// Shared per-step facts. A Mode may use team continuation for its own rules or ignore it
/// when its objectives are independent of player elimination.
/// </summary>
public readonly record struct RoundModeTickContext(
    double DeltaSeconds,
    bool TeamACanContinue,
    bool TeamBCanContinue);
