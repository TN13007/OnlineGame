public readonly struct CharacterDamageCommand
{
    public int Amount { get; }
    public float LocalIncomingX { get; }
    public float LocalIncomingY { get; }

    public CharacterDamageCommand(int amount, float localIncomingX, float localIncomingY)
    {
        Amount = amount;
        LocalIncomingX = localIncomingX;
        LocalIncomingY = localIncomingY;
    }
}
