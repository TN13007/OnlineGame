using System;

public sealed class PlayerConfiguration
{
    public const int DefaultMaximumHealth = 3;

    public int MaximumHealth { get; }

    public PlayerConfiguration(int maximumHealth = DefaultMaximumHealth)
    {
        if (maximumHealth <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maximumHealth),
                "Maximum health must be positive.");
        }

        MaximumHealth = maximumHealth;
    }
}
