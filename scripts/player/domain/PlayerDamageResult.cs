public readonly struct PlayerDamageResult
{
    public int PreviousHealth { get; }
    public int CurrentHealth { get; }
    public int DamageApplied { get; }
    public bool WasDepleted { get; }
    public bool Changed => PreviousHealth != CurrentHealth;

    public PlayerDamageResult(int previousHealth, int currentHealth)
    {
        PreviousHealth = previousHealth;
        CurrentHealth = currentHealth;
        DamageApplied = previousHealth - currentHealth;
        WasDepleted = previousHealth > 0 && currentHealth == 0;
    }
}
