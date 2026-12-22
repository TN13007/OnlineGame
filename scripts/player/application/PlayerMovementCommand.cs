public readonly struct PlayerMovementCommand
{
    public float DirectionX { get; }
    public float DirectionY { get; }
    public float TargetRotation { get; }

    public PlayerMovementCommand(float directionX, float directionY, float targetRotation)
    {
        DirectionX = directionX;
        DirectionY = directionY;
        TargetRotation = targetRotation;
    }

    public bool IsFinite =>
        float.IsFinite(DirectionX)
        && float.IsFinite(DirectionY)
        && float.IsFinite(TargetRotation);

    public static PlayerMovementCommand Neutral(float rotation = 0.0f)
    {
        return new PlayerMovementCommand(0.0f, 0.0f, rotation);
    }
}
