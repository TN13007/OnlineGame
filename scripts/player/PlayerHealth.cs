using System;
using Godot;

/// <summary>
/// Owns authoritative player health and emits changes for presentation and elimination.
/// </summary>
public partial class PlayerHealth : Node
{
    private const int StartingHealth = 3;
    private int _currentHealth = StartingHealth;

    [Signal]
    public delegate void HealthChangedEventHandler(int currentHealth, int maximumHealth);

    [Signal]
    public delegate void DepletedEventHandler();

    public event Action<DamageInfo>? DamageReceived;

    [Export]
    public int CurrentHealth
    {
        get => _currentHealth;
        set
        {
            int nextHealth = Mathf.Clamp(value, 0, MaximumHealth);
            if (_currentHealth == nextHealth)
            {
                return;
            }

            bool wasAlive = _currentHealth > 0;
            _currentHealth = nextHealth;
            EmitSignal(SignalName.HealthChanged, _currentHealth, MaximumHealth);

            if (wasAlive && _currentHealth == 0)
            {
                EmitSignal(SignalName.Depleted);
            }
        }
    }

    public int MaximumHealth => StartingHealth;

    public void Restore()
    {
        CurrentHealth = MaximumHealth;
    }

    public void TakeDamage(DamageInfo damageInfo)
    {
        if (!Multiplayer.IsServer()
            || damageInfo.Amount <= 0
            || CurrentHealth <= 0)
        {
            return;
        }

        DamageReceived?.Invoke(damageInfo);
        CurrentHealth -= damageInfo.Amount;
    }
}
