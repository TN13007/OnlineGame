using System;

public sealed class ArmorService
{
    private readonly int[] _durability = new int[4];

    // Zero means no Armor is equipped. A positive value initializes all four
    // independent directional pools; the Player loadout decides when to equip them.
    public ArmorService(int initialDurabilityPerDirection = 0)
    {
        if (initialDurabilityPerDirection < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(initialDurabilityPerDirection));
        }

        Array.Fill(_durability, initialDurabilityPerDirection);
    }

    public int GetDurability(ArmorDirection direction)
    {
        int index = GetIndex(direction);
        return index < 0 ? 0 : _durability[index];
    }

    public void SetDurability(ArmorDirection direction, int durability)
    {
        int index = GetIndex(direction);
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(direction));
        }

        if (durability < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(durability));
        }

        _durability[index] = durability;
    }

    public ArmorDamageResult ApplyDamage(int amount, ArmorDirection direction)
    {
        int index = GetIndex(direction);
        if (amount <= 0 || index < 0)
        {
            return new ArmorDamageResult(direction, Math.Max(amount, 0), 0, GetDurability(direction), GetDurability(direction));
        }

        int previousDurability = _durability[index];
        // Test baseline: round the Armor share down; all remaining damage reaches Health.
        int requestedAbsorption = amount / 2;
        int absorbed = Math.Min(requestedAbsorption, previousDurability);
        int currentDurability = previousDurability - absorbed;
        _durability[index] = currentDurability;

        return new ArmorDamageResult(direction, amount, absorbed, previousDurability, currentDurability);
    }

    // Temporary test baseline: four equal 90-degree sectors. Exact diagonal ties
    // resolve to Front/Back so the classification is deterministic.
    public static ArmorDirection ResolveDirection(float localIncomingX, float localIncomingY)
    {
        if (!float.IsFinite(localIncomingX)
            || !float.IsFinite(localIncomingY)
            || (localIncomingX == 0.0f && localIncomingY == 0.0f))
        {
            return ArmorDirection.None;
        }

        float absX = MathF.Abs(localIncomingX);
        float absY = MathF.Abs(localIncomingY);
        if (absX > absY)
        {
            return localIncomingX < 0.0f ? ArmorDirection.Left : ArmorDirection.Right;
        }

        return localIncomingY < 0.0f ? ArmorDirection.Front : ArmorDirection.Back;
    }

    private static int GetIndex(ArmorDirection direction)
    {
        return direction switch
        {
            ArmorDirection.Front => 0,
            ArmorDirection.Back => 1,
            ArmorDirection.Left => 2,
            ArmorDirection.Right => 3,
            _ => -1
        };
    }
}
