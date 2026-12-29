using System;

public sealed class PlayerHealthService
{
    private readonly PlayerState _state;

    public int CurrentHealth => _state.CurrentHealth;
    public int MaximumHealth => _state.MaximumHealth;
    public bool IsAlive => _state.IsAlive;
    public PlayerConfiguration Configuration => _state.Configuration;

    public event Action<int, int>? HealthChanged;
    public event Action? Depleted;

    public PlayerHealthService(PlayerState state)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
    }

    public PlayerDamageResult ApplyDamage(int amount)
    {
        PlayerDamageResult result = _state.ApplyDamage(amount);
        if (!result.Changed)
        {
            return result;
        }

        HealthChanged?.Invoke(CurrentHealth, MaximumHealth);
        if (result.WasDepleted)
        {
            Depleted?.Invoke();
        }

        return result;
    }

    public void Restore()
    {
        int previousHealth = CurrentHealth;
        _state.Restore();
        if (previousHealth != CurrentHealth)
        {
            HealthChanged?.Invoke(CurrentHealth, MaximumHealth);
        }
    }

    public bool SetCurrentHealth(int currentHealth)
    {
        if (!_state.SetCurrentHealth(currentHealth))
        {
            return false;
        }

        HealthChanged?.Invoke(CurrentHealth, MaximumHealth);
        return true;
    }
}
