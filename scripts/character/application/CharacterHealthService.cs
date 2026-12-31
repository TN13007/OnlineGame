using System;

public sealed class CharacterHealthService
{
    private readonly CharacterState _state;

    public int CurrentHealth => _state.CurrentHealth;
    public int MaximumHealth => _state.MaximumHealth;
    public bool IsAlive => _state.IsAlive;
    public CharacterConfiguration Configuration => _state.Configuration;

    public event Action<int, int>? HealthChanged;
    public event Action? Depleted;

    public CharacterHealthService(CharacterState state)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
    }

    public CharacterDamageResult ApplyDamage(int amount)
    {
        CharacterDamageResult result = _state.ApplyDamage(amount);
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
