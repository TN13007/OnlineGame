using System;

public sealed class CharacterState
{
    private readonly CharacterConfiguration _configuration;

    public CharacterConfiguration Configuration => _configuration;
    public int CurrentHealth { get; private set; }
    public int MaximumHealth => _configuration.MaximumHealth;
    public bool IsAlive => CurrentHealth > 0;

    public CharacterState(CharacterConfiguration configuration)
    {
        _configuration = configuration
            ?? throw new ArgumentNullException(nameof(configuration));
        CurrentHealth = _configuration.MaximumHealth;
    }

    public CharacterDamageResult ApplyDamage(int amount)
    {
        int previousHealth = CurrentHealth;
        if (amount <= 0 || !IsAlive)
        {
            return new CharacterDamageResult(previousHealth, previousHealth);
        }

        CurrentHealth = Math.Max(0, CurrentHealth - amount);
        return new CharacterDamageResult(previousHealth, CurrentHealth);
    }

    public void Restore()
    {
        CurrentHealth = MaximumHealth;
    }

    public bool SetCurrentHealth(int currentHealth)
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
