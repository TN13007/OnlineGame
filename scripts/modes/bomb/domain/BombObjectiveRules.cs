using System;

/// <summary>
/// Tunable Bomb-objective durations. Spatial validity (site, pickup overlap and defuse range)
/// is supplied by the authoritative Arena adapter rather than encoded as world geometry here.
/// </summary>
public sealed class BombObjectiveRules
{
    public static BombObjectiveRules Default => new(
        plantDurationSeconds: 3,
        defuseDurationSeconds: 5,
        fuseDurationSeconds: 40);

    public double PlantDurationSeconds { get; }
    public double DefuseDurationSeconds { get; }
    public double FuseDurationSeconds { get; }

    public BombObjectiveRules(
        double plantDurationSeconds,
        double defuseDurationSeconds,
        double fuseDurationSeconds)
    {
        PlantDurationSeconds = RequirePositiveFinite(plantDurationSeconds, nameof(plantDurationSeconds));
        DefuseDurationSeconds = RequirePositiveFinite(defuseDurationSeconds, nameof(defuseDurationSeconds));
        FuseDurationSeconds = RequirePositiveFinite(fuseDurationSeconds, nameof(fuseDurationSeconds));
    }

    private static double RequirePositiveFinite(double value, string parameterName)
    {
        if (!double.IsFinite(value) || value <= 0.0)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Duration must be finite and greater than zero.");
        }

        return value;
    }
}
