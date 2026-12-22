using System;

public sealed class PlayerState
{
    private readonly PlayerConfiguration _configuration;

    public PlayerConfiguration Configuration => _configuration;
    public int CurrentHealth { get; private set; }
    public int MaximumHealth => _configuration.MaximumHealth;
    public bool IsAlive => CurrentHealth > 0;

    public PlayerState(PlayerConfiguration configuration)
    {
        _configuration = configuration
            ?? throw new ArgumentNullException(nameof(configuration));
        CurrentHealth = _configuration.MaximumHealth;
    }

    public PlayerDamageResult ApplyDamage(int amount)
    {
        int previousHealth = CurrentHealth;
        if (amount <= 0 || !IsAlive)
        {
            return new PlayerDamageResult(previousHealth, previousHealth);
        }

        CurrentHealth = Math.Max(0, CurrentHealth - amount);
        return new PlayerDamageResult(previousHealth, CurrentHealth);
    }

    public void Restore()
    {
        CurrentHealth = MaximumHealth;
    }

    public bool SynchronizeHealth(int currentHealth)
    {
        int nextHealth = Math.Clamp(currentHealth, 0, MaximumHealth);
        if (CurrentHealth == nextHealth)
        {
            return false;
        }

        CurrentHealth = nextHealth;
        return true;
    }
}
