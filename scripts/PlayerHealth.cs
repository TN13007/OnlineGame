using System;
using Godot;

/// <summary>
/// Owns player health state and emits changes for presentation and elimination.
/// </summary>
public partial class PlayerHealth : Node
{
    private const int StartingHealth = 3;

    [Signal]
    public delegate void HealthChangedEventHandler(int currentHealth, int maximumHealth);

    [Signal]
    public delegate void DepletedEventHandler();

    public event Action<DamageInfo>? DamageReceived;

    public int CurrentHealth { get; private set; } = StartingHealth;

    public int MaximumHealth => StartingHealth;

    public void TakeDamage(DamageInfo damageInfo)
    {
        if (damageInfo.Amount <= 0 || CurrentHealth <= 0)
        {
            return;
        }

        CurrentHealth = Mathf.Max(CurrentHealth - damageInfo.Amount, 0);
        DamageReceived?.Invoke(damageInfo);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaximumHealth);

        if (CurrentHealth == 0)
        {
            EmitSignal(SignalName.Depleted);
        }
    }
}
