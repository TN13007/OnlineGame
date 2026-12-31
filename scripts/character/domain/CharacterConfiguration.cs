using System;

public sealed class CharacterConfiguration
{
    public const int DefaultMaximumHealth = 100;
    public const float DefaultMoveSpeed = 240.0f;

    public int MaximumHealth { get; }
    public float MoveSpeed { get; }

    public CharacterConfiguration(
        int maximumHealth = DefaultMaximumHealth,
        float moveSpeed = DefaultMoveSpeed)
    {
        if (maximumHealth <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maximumHealth),
                "Maximum health must be positive.");
        }

        if (!float.IsFinite(moveSpeed) || moveSpeed <= 0.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(moveSpeed),
                "Move speed must be finite and positive.");
        }

        MaximumHealth = maximumHealth;
        MoveSpeed = moveSpeed;
    }
}
