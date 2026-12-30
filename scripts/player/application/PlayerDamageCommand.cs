public readonly struct PlayerDamageCommand
{
    public int Amount { get; }
    public float LocalIncomingX { get; }
    public float LocalIncomingY { get; }

    public PlayerDamageCommand(int amount, float localIncomingX, float localIncomingY)
    {
        Amount = amount;
        LocalIncomingX = localIncomingX;
        LocalIncomingY = localIncomingY;
    }
}
