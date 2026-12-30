public readonly struct ArmorDamageResult
{
    public ArmorDirection Direction { get; }
    public int RequestedDamage { get; }
    public int AbsorbedDamage { get; }
    public int PreviousDurability { get; }
    public int CurrentDurability { get; }
    public bool WasBroken => PreviousDurability > 0 && CurrentDurability == 0;

    public ArmorDamageResult(
        ArmorDirection direction,
        int requestedDamage,
        int absorbedDamage,
        int previousDurability,
        int currentDurability)
    {
        Direction = direction;
        RequestedDamage = requestedDamage;
        AbsorbedDamage = absorbedDamage;
        PreviousDurability = previousDurability;
        CurrentDurability = currentDurability;
    }
}
