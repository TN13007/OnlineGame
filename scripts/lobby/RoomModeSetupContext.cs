using System;

/// <summary>
/// Common setup facts supplied by Room. Mode-specific rules and role assignment stay
/// inside the selected Mode integration, not in the Room workflow.
/// </summary>
public sealed class RoomModeSetupContext
{
    public string MapId { get; }
    public int RoundTimeSeconds { get; }
    public double PrepareDurationSeconds { get; }
    public double ResultDurationSeconds { get; }

    public RoomModeSetupContext(
        string mapId,
        int roundTimeSeconds,
        double prepareDurationSeconds,
        double resultDurationSeconds)
    {
        if (string.IsNullOrWhiteSpace(mapId))
        {
            throw new ArgumentException("MapId is required.", nameof(mapId));
        }

        if (roundTimeSeconds < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(roundTimeSeconds));
        }

        if (!double.IsFinite(prepareDurationSeconds) || prepareDurationSeconds <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(prepareDurationSeconds));
        }

        if (!double.IsFinite(resultDurationSeconds) || resultDurationSeconds <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(resultDurationSeconds));
        }

        MapId = mapId;
        RoundTimeSeconds = roundTimeSeconds;
        PrepareDurationSeconds = prepareDurationSeconds;
        ResultDurationSeconds = resultDurationSeconds;
    }
}
