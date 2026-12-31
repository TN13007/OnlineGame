using System;

/// <summary>Immutable timing policy consumed only by a Bomb entity.</summary>
public sealed class BombEntityRules
{
    public static BombEntityRules Default => new(3.0, 5.0, 40.0);

    public double PlantDurationSeconds { get; }
    public double DefuseDurationSeconds { get; }
    public double FuseDurationSeconds { get; }

    public BombEntityRules(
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
