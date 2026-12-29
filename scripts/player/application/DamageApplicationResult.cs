public readonly struct DamageApplicationResult
{
    public int RequestedDamage { get; }
    public int AbsorbedDamage { get; }
    public int HealthDamageApplied { get; }
    public int PreviousHealth { get; }
    public int CurrentHealth { get; }
    public bool WasDepleted { get; }
    public bool WasApplied { get; }

    public DamageApplicationResult(
        int requestedDamage,
        int absorbedDamage,
        int healthDamageApplied,
        int previousHealth,
        int currentHealth,
        bool wasDepleted,
        bool wasApplied)
    {
        RequestedDamage = requestedDamage;
        AbsorbedDamage = absorbedDamage;
        HealthDamageApplied = healthDamageApplied;
        PreviousHealth = previousHealth;
        CurrentHealth = currentHealth;
        WasDepleted = wasDepleted;
        WasApplied = wasApplied;
    }

    public static DamageApplicationResult NotApplied(int requestedDamage, int currentHealth)
    {
        return new DamageApplicationResult(
            Math.Max(requestedDamage, 0), 0, 0, currentHealth, currentHealth, false, false);
    }
}
